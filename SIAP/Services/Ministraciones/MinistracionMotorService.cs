using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using Dapper;
using SIAP.Models;
using SIAP.Repositories;

namespace SIAP.Services.Ministraciones
{
    /// <summary>
    /// Ministraciones capturadas desde el volante:
    ///   1. Encabezado (folio, mes, tipo, importe) y renglones de enlace (TR FTE SFTE RM PF DM PROY + importe).
    ///   2. Se elige el oficio o los oficios (presupuesto inicial y/o oficios de autorización de adecuaciones).
    ///      Un volante puede juntar varios oficios: cada clave guarda el oficio con el que recibe.
    ///   3. "Buscar claves": todas las claves del enlace con lo por ministrar del mes de esos oficios (MinistracionCalculo).
    ///   4. Si no cuadra, el diagnóstico dice por qué (adecuaciones sin registrar, ya ministrado, otro oficio...).
    ///   5. Solo se registra cuando cada renglón y el total cuadran al centavo.
    /// </summary>
    public class MinistracionMotorService
    {
        private readonly EstructuraClaveRepository _estructuraRepo = new EstructuraClaveRepository();

        private static readonly string[] Col =
            { "PorLiberar", "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre" };

        // ------------------------------------------------------------------ Fuentes (oficios)

        /// <summary>Oficios del ejercicio con los que se puede ministrar: el del presupuesto inicial y los de autorización de adecuaciones.</summary>
        public List<FuenteMinistracion> Fuentes(int ejercicio)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                return FuentesEn(db, null, ejercicio);
            }
        }

        private static List<FuenteMinistracion> FuentesEn(SqlConnection db, SqlTransaction tx, int ejercicio)
        {
            var res = db.Query<FuenteMinistracion>(@"
                SELECT N'INICIAL' AS Tipo, h.id AS CargaId, CAST(NULL AS INT) AS OficioId, h.oficionumeroinicial AS NumOficio, CAST(h.fechacarga AS DATE) AS FechaOficio
                FROM dbo.tblp_pre_historialcargamasiva h
                WHERE h.anio = @ejercicio AND EXISTS (SELECT 1 FROM dbo.presupuestocalendarizado p WHERE p.CargaId = h.id)
                ORDER BY h.id", new { ejercicio }, tx).ToList();
            // Si las claves no tienen CargaId (cargas anteriores al script 04), el presupuesto inicial es uno solo.
            if (res.Count == 0)
                res.Add(new FuenteMinistracion { Tipo = FuenteMinistracion.Inicial, CargaId = null, NumOficio = "Presupuesto inicial " + ejercicio });
            res.AddRange(db.Query<FuenteMinistracion>(@"
                SELECT N'ADECUACION' AS Tipo, CAST(NULL AS INT) AS CargaId, o.Id AS OficioId, o.NumOficio, o.Fecha AS FechaOficio
                FROM dbo.oficios_adecuacion o
                WHERE o.Ejercicio = @ejercicio
                ORDER BY o.Fecha, o.NumOficio", new { ejercicio }, tx));
            return res;
        }

        private static FuenteMinistracion FuenteDe(List<FuenteMinistracion> fuentes, string tipo, int? cargaId, int? oficioId)
        {
            if (tipo == FuenteMinistracion.Inicial)
                return fuentes.FirstOrDefault(f => f.Tipo == tipo && (f.CargaId == cargaId || cargaId == null || f.CargaId == null));
            if (tipo == FuenteMinistracion.Adecuacion)
                return fuentes.FirstOrDefault(f => f.Tipo == tipo && f.OficioId == oficioId);
            return null;
        }

        // ------------------------------------------------------------------ Saldos

        private class Contexto
        {
            public Dictionary<string, Tuple<int, int>> Pos;
            public List<FuenteMinistracion> Fuentes;
            public List<ClaveSaldoMinistracion> Claves;
        }

        /// <summary>
        /// Lee las claves del ejercicio que coinciden con alguno de los enlaces, con lo aplicado por adecuaciones
        /// (agrupado por oficio) y lo ministrado (sin contar la ministración <paramref name="excluirId"/>).
        /// Con <paramref name="bloquear"/> las claves quedan bloqueadas hasta el fin de la transacción.
        /// </summary>
        private Contexto Cargar(SqlConnection db, SqlTransaction tx, int ejercicio, IEnumerable<EnlaceMinistracion> enlaces, int? excluirId, bool bloquear)
        {
            var ctx = new Contexto
            {
                Pos = MinistracionCalculo.PosicionesEnlace(_estructuraRepo.ObtenerEstructura(ejercicio)),
                Fuentes = FuentesEn(db, tx, ejercicio)
            };
            // enlaces = null: todas las claves del ejercicio (reportes)
            var llaves = enlaces == null ? null : new HashSet<string>(enlaces.Select(e => MinistracionCalculo.Normalizar(e).Llave));
            int? cargaUnica = ctx.Fuentes.Where(f => f.Tipo == FuenteMinistracion.Inicial).Select(f => f.CargaId).FirstOrDefault();

            var filas = db.Query("SELECT Id, ClavePresupuestal, CargaId, ISNULL(Aprobado, 0) AS Aprobado, " +
                                 string.Join(", ", Col.Select(c => "ISNULL(" + c + ", 0) AS " + c)) +
                                 " FROM dbo.presupuestocalendarizado WHERE Ejercicio = @ejercicio", new { ejercicio }, tx);
            ctx.Claves = new List<ClaveSaldoMinistracion>();
            foreach (IDictionary<string, object> f in filas)
            {
                string clave = (string)f["ClavePresupuestal"];
                if (llaves != null && !llaves.Contains(MinistracionCalculo.EnlaceDe(clave, ctx.Pos).Llave)) continue;
                var c = new ClaveSaldoMinistracion { Id = (int)f["Id"], Clave = clave, CargaId = f["CargaId"] as int? };
                // Claves cargadas antes de que existiera CargaId: si tienen aprobado, son del presupuesto inicial.
                if (c.CargaId == null && Convert.ToDecimal(f["Aprobado"]) != 0) c.CargaId = cargaUnica;
                for (int i = 0; i < 13; i++) c.Meses[i] = Convert.ToDecimal(f[Col[i]]);
                ctx.Claves.Add(c);
            }
            if (ctx.Claves.Count == 0) return ctx;
            var ids = ctx.Claves.Select(c => c.Id).ToList();
            var porId = ctx.Claves.ToDictionary(c => c.Id);

            if (bloquear)
                db.Execute("SELECT Id FROM dbo.presupuestocalendarizado WITH (UPDLOCK, HOLDLOCK) WHERE Id IN @ids", new { ids }, tx);

            // Lo que las adecuaciones ya aplicaron en cada mes, por oficio
            foreach (IDictionary<string, object> a in db.Query(@"
                SELECT f.PresupuestoCalendarizadoId AS Id, a.OficioId, " + string.Join(", ", Col.Select(c => "SUM(f." + c + ") AS " + c)) + @"
                FROM dbo.presupuesto_afectaciones f
                JOIN dbo.adecuaciones a ON a.Id = f.AdecuacionId
                WHERE f.Estado = N'APLICADO' AND f.PresupuestoCalendarizadoId IN @ids
                GROUP BY f.PresupuestoCalendarizadoId, a.OficioId", new { ids }, tx))
            {
                var c = porId[(int)a["Id"]];
                string llave = a["OficioId"] == null ? "S:" : "O:" + a["OficioId"];
                decimal[] v;
                if (!c.AplicadoPorFuente.TryGetValue(llave, out v)) c.AplicadoPorFuente[llave] = v = new decimal[13];
                for (int i = 0; i < 13; i++) v[i] += a[Col[i]] == null ? 0 : Convert.ToDecimal(a[Col[i]]);
            }

            // Lo ministrado (registrado) por mes, total y por fuente
            foreach (var m in db.Query(@"
                SELECT c.PresupuestoCalendarizadoId AS Id, CAST(c.Mes AS INT) AS Mes, c.FuenteTipo, c.CargaId, c.OficioId, SUM(c.Importe - c.Cancelado) AS Importe
                FROM dbo.ministracion_clave c JOIN dbo.ministracion m ON m.Id = c.MinistracionId
                WHERE m.EstatusId = 2 AND m.Ejercicio = @ejercicio AND c.PresupuestoCalendarizadoId IN @ids AND (@excluir IS NULL OR m.Id <> @excluir)
                GROUP BY c.PresupuestoCalendarizadoId, c.Mes, c.FuenteTipo, c.CargaId, c.OficioId", new { ids, ejercicio, excluir = excluirId }, tx))
            {
                var c = porId[(int)m.Id];
                int mes = (int)m.Mes;
                decimal imp = (decimal)m.Importe;
                c.Ministrado[mes] += imp;
                var f = new FuenteMinistracion { Tipo = (string)m.FuenteTipo ?? "", CargaId = (int?)m.CargaId, OficioId = (int?)m.OficioId };
                // Las claves sin CargaId se ministran con la carga única: se registra con la llave de esa fuente
                string llave = f.Tipo == FuenteMinistracion.Inicial ? "I:" + (f.CargaId ?? cargaUnica ?? 0) : f.Llave;
                decimal[] v;
                if (!c.MinistradoPorFuente.TryGetValue(llave, out v)) c.MinistradoPorFuente[llave] = v = new decimal[13];
                v[mes] += imp;
            }
            return ctx;
        }

        // ------------------------------------------------------------------ Buscar claves

        /// <summary>
        /// Llena los renglones con las claves del enlace y lo por ministrar del mes de los oficios de cada renglón:
        /// los marcados en el renglón, el oficio del encabezado, el acumulado de todos, o (automático) el oficio o la
        /// combinación de oficios que cuadra exacto con el renglón. Devuelve avisos y diagnóstico de lo que no cuadra.
        /// </summary>
        public MinistracionDto Buscar(MinistracionDto dto)
        {
            Preparar(dto, false);
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                var ctx = Cargar(db, null, dto.Ejercicio, dto.Renglones.Select(r => r.Enlace), dto.Id, false);
                Proponer(db, null, dto, ctx, true);
            }
            return dto;
        }

        private void Proponer(SqlConnection db, SqlTransaction tx, MinistracionDto dto, Contexto ctx, bool conDiagnostico)
        {
            var delEncabezado = FuenteDe(ctx.Fuentes, dto.FuenteTipo, dto.CargaId, dto.OficioId);
            foreach (var r in dto.Renglones)
            {
                // Oficios con recurso para el renglón (para elegir)
                r.Fuentes = MinistracionCalculo.FuentesDeRenglon(ctx.Claves, r.Enlace, dto.Mes, ctx.Fuentes, ctx.Pos)
                    .Where(f => f.Fuente.Llave != "S:").ToList();
                foreach (var f in r.Fuentes) f.Coincide = f.Importe == r.Importe;

                var elegidas = ElegirFuentes(dto, r, ctx, delEncabezado);
                r.FuentesElegidas = elegidas.Select(f => f.Llave).ToList();
                if (elegidas.Count == 0)
                {
                    r.Claves = new List<ClavePropuestaMinistracion>();
                    continue;
                }
                r.Claves = MinistracionCalculo.ClavesDeRenglon(ctx.Claves, r.Enlace, dto.Mes, elegidas, ctx.Pos).Where(c => c.Propuesto > 0).ToList();
                if (r.Claves.Count == 0)
                    r.Avisos.Add("Ninguna clave del enlace " + r.Enlace.Texto + " tiene recurso en " + MinistracionCalculo.NombreMes[dto.Mes] +
                                 (elegidas.Count == 1 ? " con este oficio." : " con estos oficios."));
                if (conDiagnostico && r.Diferencia != 0) Diagnosticar(db, tx, dto, r, ctx, elegidas);
            }
            EncabezadoDeFuentes(dto, ctx, dto.Renglones.SelectMany(r => r.FuentesElegidas));
            if (dto.Renglones.Any(r => r.FuentesElegidas.Count == 0))
                dto.Errores.Add("Elija el oficio o los oficios con los que se ministra (abajo de cada renglón están los oficios que tienen recurso en el mes).");
            dto.Errores.AddRange(MinistracionCalculo.Cuadre(dto.Importe, dto.Renglones));
            dto.Cuadra = dto.Errores.Count == 0;
        }

        /// <summary>
        /// Los oficios con los que recibe un renglón, en el orden de los oficios del ejercicio:
        ///   1. los marcados en el renglón;  2. el oficio elegido arriba para todo el volante;
        ///   3. el acumulado (todos los que tienen recurso en el mes);
        ///   4. automático: el oficio o la combinación de oficios que cuadra exacto con el renglón;
        ///      si ninguna cuadra, el acumulado (y el diagnóstico dice qué falta).
        /// </summary>
        private static List<FuenteMinistracion> ElegirFuentes(MinistracionDto dto, RenglonMinistracionDto r, Contexto ctx, FuenteMinistracion delEncabezado)
        {
            Func<IEnumerable<string>, List<FuenteMinistracion>> enOrden = llaves =>
            {
                var set = new HashSet<string>(llaves);
                return ctx.Fuentes.Where(f => f.Llave != "S:" && set.Contains(f.Llave)).ToList();
            };
            var marcadas = (r.FuentesElegidas ?? new List<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            if (marcadas.Count > 0) return enOrden(marcadas);
            if (delEncabezado != null) return new List<FuenteMinistracion> { delEncabezado };
            var conRecurso = r.Fuentes.Select(f => f.Fuente.Llave).ToList();
            if (dto.Acumulado)
            {
                if (r.Fuentes.Count > 1)
                    r.Avisos.Add(string.Format(MinistracionCalculo.Mx, "Acumulado de {0} oficios con recurso en {1}: {2:C2}.",
                        r.Fuentes.Count, MinistracionCalculo.NombreMes[dto.Mes], r.Fuentes.Sum(f => f.Importe)));
                return enOrden(conRecurso);
            }
            var comb = MinistracionCalculo.CombinacionesQueCuadran(r.Fuentes, r.Importe);
            if (comb.Count == 1)
            {
                if (comb[0].Count > 1)
                    r.Avisos.Add("Este renglón junta " + comb[0].Count + " oficios: " +
                                 string.Join(" + ", comb[0].Select(f => f.Fuente.NumOficio ?? f.Fuente.Descripcion)) + ". Juntos cuadran con el volante.");
                return enOrden(comb[0].Select(f => f.Fuente.Llave));
            }
            if (comb.Count > 1)
            {
                r.Avisos.Add("Hay " + comb.Count + " combinaciones de oficios que cuadran con este renglón (" +
                             string.Join("; ", comb.Select(c => string.Join(" + ", c.Select(f => f.Fuente.NumOficio ?? f.Fuente.Descripcion)))) +
                             "). Marque los oficios correctos.");
                return new List<FuenteMinistracion>();
            }
            if (r.Fuentes.Count > 1)
                r.Avisos.Add("Ningún oficio ni combinación de oficios cuadra exacto con este renglón: se trae el acumulado de los " + r.Fuentes.Count +
                             " oficios con recurso. Desmarque los que no van o revise el diagnóstico.");
            return enOrden(conRecurso);
        }

        /// <summary>El encabezado guarda el oficio si es uno solo, o VARIOS con la lista de oficios.</summary>
        private static void EncabezadoDeFuentes(MinistracionDto dto, Contexto ctx, IEnumerable<string> llaves)
        {
            var set = new HashSet<string>(llaves);
            var usadas = ctx.Fuentes.Where(f => set.Contains(f.Llave)).ToList();
            if (usadas.Count == 1)
            {
                var f = usadas[0];
                dto.FuenteTipo = f.Tipo; dto.CargaId = f.CargaId; dto.OficioId = f.OficioId; dto.NumOficio = f.NumOficio;
            }
            else
            {
                dto.FuenteTipo = usadas.Count == 0 ? null : FuenteMinistracion.Varios;
                dto.CargaId = null; dto.OficioId = null;
                dto.NumOficio = usadas.Count == 0 ? null : Recortar(string.Join(", ", usadas.Select(f => f.NumOficio ?? f.Descripcion)), 500);
            }
        }

        /// <summary>Por qué no cuadra un renglón: adecuaciones sin registrar, lo ya ministrado y lo que hay con otros oficios.</summary>
        /// <summary>
        /// Rastreo del mes para encontrar faltantes y sobrantes:
        ///   por clave del enlace: inicial + movimientos de adecuaciones = calendarizado; − ya ministrado = por ministrar.
        /// Y por cada adecuación que movió recurso del enlace en el mes, qué significa para el volante:
        ///   MOVIMIENTO: pasó recurso entre claves del mismo enlace con otro oficio (marque ese oficio también).
        ///   SALE:  sacó recurso del enlace hacia otras claves (faltante si Finanzas ministró con lo original).
        ///   ENTRA: metió recurso al enlace desde otras claves (sobrante si el volante no lo trae).
        /// </summary>
        private void Rastrear(SqlConnection db, SqlTransaction tx, MinistracionDto dto, RenglonMinistracionDto r, Contexto ctx,
                              List<FuenteMinistracion> elegidas, List<ClaveSaldoMinistracion> delEnlace)
        {
            if (delEnlace.Count == 0) return;
            int mes = dto.Mes;
            string nomMes = MinistracionCalculo.NombreMes[mes], col = Col[mes];
            var ids = delEnlace.Select(c => c.Id).ToList();
            var marcados = new HashSet<int>(elegidas.Where(f => f.OficioId.HasValue).Select(f => f.OficioId.Value));

            // Movimientos aplicados del mes en claves del enlace y, de esas adecuaciones, en sus otras claves
            var movs = db.Query(@"
                SELECT a.Id AS AdecuacionId, a.NumSolicitud, t.Clave AS TipoClave, o.NumOficio, a.OficioId, a.FechaSolicitud AS Fecha,
                       f.PresupuestoCalendarizadoId AS Pid, p.ClavePresupuestal, SUM(f." + col + @") AS Importe
                FROM dbo.presupuesto_afectaciones f
                JOIN dbo.adecuaciones a ON a.Id = f.AdecuacionId
                LEFT JOIN dbo.cat_adecuacion_tipo t ON t.Id = a.TipoId
                LEFT JOIN dbo.oficios_adecuacion o ON o.Id = a.OficioId
                JOIN dbo.presupuestocalendarizado p ON p.Id = f.PresupuestoCalendarizadoId
                WHERE f.Estado = N'APLICADO' AND f." + col + @" <> 0
                  AND f.AdecuacionId IN (SELECT x.AdecuacionId FROM dbo.presupuesto_afectaciones x
                                         WHERE x.Estado = N'APLICADO' AND x.PresupuestoCalendarizadoId IN @ids AND x." + col + @" <> 0)
                GROUP BY a.Id, a.NumSolicitud, t.Clave, o.NumOficio, a.OficioId, a.FechaSolicitud, f.PresupuestoCalendarizadoId, p.ClavePresupuestal
                ORDER BY a.FechaSolicitud, a.Id", new { ids }, tx).ToList();
            var enEnlace = new HashSet<int>(ids);

            // Folios ya ministrados en el mes
            var folios = db.Query(@"
                SELECT c.PresupuestoCalendarizadoId AS Pid, m.Folio, SUM(c.Importe - c.Cancelado) AS Importe
                FROM dbo.ministracion_clave c JOIN dbo.ministracion m ON m.Id = c.MinistracionId
                WHERE m.EstatusId = 2 AND c.Mes = @mes AND c.PresupuestoCalendarizadoId IN @ids AND (@excluir IS NULL OR m.Id <> @excluir)
                GROUP BY c.PresupuestoCalendarizadoId, m.Folio", new { mes, ids, excluir = dto.Id }, tx).ToList();

            Func<int, int, string> otras = (adec, pid) => string.Join("; ", movs
                .Where(x => (int)x.AdecuacionId == adec && (int)x.Pid != pid)
                .Select(x => string.Format(MinistracionCalculo.Mx, "{0} {1:+#,##0.00;-#,##0.00}{2}", (string)x.ClavePresupuestal, (decimal)x.Importe,
                                           enEnlace.Contains((int)x.Pid) ? "" : " (otro enlace)")));

            foreach (var c in delEnlace.OrderBy(c => c.Clave, StringComparer.Ordinal))
            {
                decimal aplicado = c.AplicadoPorFuente.Values.Sum(v => v[mes]);
                var rc = new RastreoClaveDto
                {
                    PresupuestoCalendarizadoId = c.Id, Clave = c.Clave, Calendarizado = c.Meses[mes], Inicial = c.Meses[mes] - aplicado,
                    YaMinistrado = c.Ministrado[mes], PorMinistrar = c.Meses[mes] - c.Ministrado[mes],
                    Recibe = r.Claves.Where(k => k.PresupuestoCalendarizadoId == c.Id).Sum(k => k.Importe)
                };
                foreach (var x in movs.Where(x => (int)x.Pid == c.Id))
                    rc.Movimientos.Add(new RastreoMovimientoDto
                    {
                        AdecuacionId = (int)x.AdecuacionId, NumSolicitud = (string)x.NumSolicitud, TipoClave = (string)x.TipoClave,
                        NumOficio = (string)x.NumOficio ?? "(sin oficio)", Fecha = (DateTime?)x.Fecha, Importe = (decimal)x.Importe,
                        OficioMarcado = x.OficioId != null && marcados.Contains((int)x.OficioId),
                        Contraparte = otras((int)x.AdecuacionId, c.Id)
                    });
                rc.Folios = folios.Where(f => (int)f.Pid == c.Id).Select(f => string.Format(MinistracionCalculo.Mx, "{0} {1:C2}", (string)f.Folio, (decimal)f.Importe)).ToList();
                if (rc.Inicial != 0 || rc.Movimientos.Count > 0 || rc.YaMinistrado != 0) r.Rastreo.Add(rc);
            }

            // Qué significa cada adecuación que movió recurso del enlace en el mes
            foreach (var g in movs.GroupBy(x => (int)x.AdecuacionId))
            {
                var dentro = g.Where(x => enEnlace.Contains((int)x.Pid)).ToList();
                var fuera = g.Where(x => !enEnlace.Contains((int)x.Pid)).ToList();
                var a = g.First();
                decimal neto = dentro.Sum(x => (decimal)x.Importe);
                bool marcado = a.OficioId != null && marcados.Contains((int)a.OficioId);
                string adec = (string)a.NumSolicitud + ((string)a.NumOficio != null ? " (oficio " + a.NumOficio + ")" : " (sin oficio)");
                string quita = string.Join(", ", dentro.Where(x => (decimal)x.Importe < 0).Select(x => (string)x.ClavePresupuestal));
                string pone = string.Join(", ", dentro.Where(x => (decimal)x.Importe > 0).Select(x => (string)x.ClavePresupuestal));
                if (neto == 0 && quita != "" && pone != "")
                {
                    if (marcado) continue;   // ya está marcado: su parte se suma
                    decimal monto = dentro.Where(x => (decimal)x.Importe > 0).Sum(x => (decimal)x.Importe);
                    r.Diagnostico.Add(new DiagnosticoMinistracion
                    {
                        Tipo = "MOVIMIENTO", AdecuacionId = (int)a.AdecuacionId, NumSolicitud = (string)a.NumSolicitud, Importe = monto,
                        Mensaje = string.Format(MinistracionCalculo.Mx,
                            "La adecuación {0} pasó {1:C2} en {2} de {3} a {4} (mismo enlace). Lo que otro oficio liberó en la primera clave ya no está completo ahí: " +
                            "si Finanzas ministró con el oficio original, marque también el oficio de esta adecuación para que la otra clave reciba esa parte.",
                            adec, monto, nomMes, quita, pone)
                    });
                }
                else if (neto < 0)
                {
                    r.Diagnostico.Add(new DiagnosticoMinistracion
                    {
                        Tipo = "SALE", AdecuacionId = (int)a.AdecuacionId, NumSolicitud = (string)a.NumSolicitud, Importe = neto,
                        Mensaje = string.Format(MinistracionCalculo.Mx,
                            "La adecuación {0} sacó {1:C2} de este enlace en {2} (de {3}){4}. Si el volante viene con el importe original, ese es un faltante: " +
                            "ese recurso ahora está en otras claves y se ministra con su propio enlace.",
                            adec, -neto, nomMes, quita, fuera.Count > 0 ? " hacia " + string.Join(", ", fuera.Select(x => (string)x.ClavePresupuestal)) : "")
                    });
                }
                else if (neto > 0 && (fuera.Count > 0 || !marcado))
                {
                    r.Diagnostico.Add(new DiagnosticoMinistracion
                    {
                        Tipo = "ENTRA", AdecuacionId = (int)a.AdecuacionId, NumSolicitud = (string)a.NumSolicitud, Importe = neto,
                        Mensaje = string.Format(MinistracionCalculo.Mx,
                            "La adecuación {0} metió {1:C2} a este enlace en {2} (a {3}){4}.{5}",
                            adec, neto, nomMes, pone, fuera.Count > 0 ? " desde " + string.Join(", ", fuera.Select(x => (string)x.ClavePresupuestal)) : "",
                            marcado ? "" : " Si el volante no lo trae, es un sobrante: deje sin marcar ese oficio.")
                    });
                }
            }
        }

        private void Diagnosticar(SqlConnection db, SqlTransaction tx, MinistracionDto dto, RenglonMinistracionDto r, Contexto ctx, List<FuenteMinistracion> elegidas)
        {
            var delEnlace = ctx.Claves.Where(c => MinistracionCalculo.Coincide(MinistracionCalculo.EnlaceDe(c.Clave, ctx.Pos), r.Enlace)).ToList();
            string mes = MinistracionCalculo.NombreMes[dto.Mes], col = Col[dto.Mes];
            decimal dif = r.Diferencia;
            r.Diagnostico.Add(new DiagnosticoMinistracion
            {
                Tipo = "DIFERENCIA", Importe = dif,
                Mensaje = dif > 0
                    ? string.Format(MinistracionCalculo.Mx, "Al sistema le faltan {0:C2} para llegar al volante en este renglón: puede faltar registrar una adecuación que dé recurso a este enlace en {1}.", dif, mes)
                    : string.Format(MinistracionCalculo.Mx, "El sistema tiene {0:C2} más que el volante en este renglón: puede faltar una reducción o un traspaso que quite recurso a este enlace en {1}, o hay que dejar fuera alguna clave.", -dif, mes)
            });

            // Adecuaciones en trámite: lo que tienen por recibir (todavía no se puede ministrar)
            if (delEnlace.Count > 0)
            {
                var ids = delEnlace.Select(c => c.Id).ToList();
                foreach (var a in db.Query(@"
                    SELECT a.Id, a.NumSolicitud, o.NumOficio, COUNT(DISTINCT f.PresupuestoCalendarizadoId) AS Claves, SUM(f." + col + @") AS Importe
                    FROM dbo.presupuesto_afectaciones f
                    JOIN dbo.adecuaciones a ON a.Id = f.AdecuacionId
                    LEFT JOIN dbo.oficios_adecuacion o ON o.Id = a.OficioId
                    WHERE f.Estado = N'PENDIENTE' AND f.PresupuestoCalendarizadoId IN @ids AND f." + col + @" <> 0
                    GROUP BY a.Id, a.NumSolicitud, o.NumOficio", new { ids }, tx))
                {
                    r.Diagnostico.Add(new DiagnosticoMinistracion
                    {
                        Tipo = "TRAMITE", AdecuacionId = (int)a.Id, NumSolicitud = (string)a.NumSolicitud, Importe = (decimal)a.Importe,
                        Mensaje = string.Format(MinistracionCalculo.Mx, "La adecuación {0} está EN TRÁMITE{1} y trae {2:C2} por recibir en {3} para {4} clave(s) de este enlace. Regístrela para poder ministrarlo.",
                            a.NumSolicitud, a.NumOficio == null ? "" : " (oficio " + a.NumOficio + ")", (decimal)a.Importe, mes, (int)a.Claves)
                    });
                }
            }

            // Adecuaciones en formulación con movimientos de claves del enlace en el mes (aún no afectan el presupuesto)
            var claveTexto = new HashSet<string>(delEnlace.Select(c => c.Clave), StringComparer.OrdinalIgnoreCase);
            foreach (var a in db.Query(@"
                SELECT a.Id, a.NumSolicitud, m.ClavePresupuestal, SUM(c.ImporteMes) AS Importe
                FROM dbo.adecuaciones a
                JOIN dbo.adecuacionmovimientos m ON m.AdecuacionId = a.Id
                JOIN dbo.adecuacion_calendario c ON c.MovimientoId = m.Id
                WHERE a.EstatusId = 1 AND ISNULL(a.Ejercicio, YEAR(a.FechaSolicitud)) = @ejercicio AND @mes BETWEEN c.MesDe AND c.MesAl
                GROUP BY a.Id, a.NumSolicitud, m.ClavePresupuestal", new { ejercicio = dto.Ejercicio, mes = dto.Mes }, tx)
                .Where(x => claveTexto.Contains((string)x.ClavePresupuestal) ||
                            MinistracionCalculo.Coincide(MinistracionCalculo.EnlaceDe((string)x.ClavePresupuestal, ctx.Pos), r.Enlace))
                .GroupBy(x => new { Id = (int)x.Id, Sol = (string)x.NumSolicitud }))
            {
                r.Diagnostico.Add(new DiagnosticoMinistracion
                {
                    Tipo = "FORMULACION", AdecuacionId = a.Key.Id, NumSolicitud = a.Key.Sol, Importe = a.Sum(x => (decimal)x.Importe),
                    Mensaje = string.Format(MinistracionCalculo.Mx, "La adecuación {0} está EN FORMULACIÓN con movimientos en {1} para {2} clave(s) de este enlace. Mientras no se registre no cuenta.",
                        a.Key.Sol, mes, a.Count())
                });
            }

            // Lo que ya se ministró en el mes a claves del enlace
            if (delEnlace.Any(c => c.Ministrado[dto.Mes] != 0))
            {
                var ids = delEnlace.Where(c => c.Ministrado[dto.Mes] != 0).Select(c => c.Id).ToList();
                foreach (var m in db.Query(@"
                    SELECT m.Id, m.Folio, COUNT(*) AS Claves, SUM(c.Importe - c.Cancelado) AS Importe
                    FROM dbo.ministracion_clave c JOIN dbo.ministracion m ON m.Id = c.MinistracionId
                    WHERE m.EstatusId = 2 AND c.Mes = @mes AND c.PresupuestoCalendarizadoId IN @ids AND (@excluir IS NULL OR m.Id <> @excluir)
                    GROUP BY m.Id, m.Folio", new { mes = dto.Mes, ids, excluir = dto.Id }, tx))
                {
                    r.Diagnostico.Add(new DiagnosticoMinistracion
                    {
                        Tipo = "MINISTRADO", MinistracionId = (int)m.Id, Folio = (string)m.Folio, Importe = (decimal)m.Importe,
                        Mensaje = string.Format(MinistracionCalculo.Mx, "Ya se ministraron {0:C2} de {1} a {2} clave(s) de este enlace con el folio {3}; eso ya no se vuelve a proponer.",
                            (decimal)m.Importe, mes, (int)m.Claves, m.Folio)
                    });
                }
            }

            // Rastreo: de dónde sale lo que tiene cada clave en el mes y qué adecuaciones lo movieron
            Rastrear(db, tx, dto, r, ctx, elegidas, delEnlace);

            // Recurso del mes con otros oficios (los que no están marcados)
            var usadas = new HashSet<string>(elegidas.Select(f => f.Llave));
            foreach (var f in r.Fuentes.Where(x => !usadas.Contains(x.Fuente.Llave)))
            {
                r.Diagnostico.Add(new DiagnosticoMinistracion
                {
                    Tipo = "OTRA_FUENTE", Importe = f.Importe,
                    Mensaje = string.Format(MinistracionCalculo.Mx, "Con {0} hay {1:C2} en {2} para {3} clave(s) de este enlace{4}.",
                        f.Fuente.Descripcion, f.Importe, mes, f.Claves,
                        f.Coincide ? " (cuadra exacto con el renglón: ¿es el oficio correcto?)"
                                   : f.Importe == dif ? " (es justo lo que falta: márquelo para sumarlo)" : "")
                });
            }
            // Si otra combinación de oficios cuadra, se dice cuál
            var comb = MinistracionCalculo.CombinacionesQueCuadran(r.Fuentes, r.Importe);
            if (comb.Count == 1 && !(comb[0].Count == usadas.Count && comb[0].All(f => usadas.Contains(f.Fuente.Llave))))
            {
                r.Diagnostico.Add(new DiagnosticoMinistracion
                {
                    Tipo = "COMBINACION", Importe = r.Importe,
                    Mensaje = "Cuadra exacto con " + (comb[0].Count == 1 ? "el oficio " : "los oficios ") +
                              string.Join(" + ", comb[0].Select(f => f.Fuente.NumOficio ?? f.Fuente.Descripcion)) + ": márquelos y desmarque los demás."
                });
            }
        }

        // ------------------------------------------------------------------ Validaciones de captura

        /// <summary>Normaliza y revisa el encabezado y los renglones. Lanza ArgumentException con el primer problema.</summary>
        private static void Preparar(MinistracionDto dto, bool paraGuardar)
        {
            if (dto == null) throw new ArgumentException("No se recibió la ministración.");
            dto.Errores = new List<string>(); dto.Avisos = new List<string>();
            if (dto.Ejercicio <= 0) throw new ArgumentException("Indique el ejercicio.");
            var folio = MinistracionCalculo.LeerFolio(dto.Folio);
            if (folio == null) throw new ArgumentException("El folio debe tener la forma del volante: AAAAMM-TT00000 (p. ej. 202601-MM00047).");
            if (folio.Anio != dto.Ejercicio) throw new ArgumentException("El folio " + folio.Folio + " es del año " + folio.Anio + " y el ejercicio es " + dto.Ejercicio + ".");
            dto.Folio = folio.Folio;
            dto.TipoFolio = folio.Tipo;
            if (dto.Mes <= 0) dto.Mes = folio.Mes;
            if (dto.Mes < 1 || dto.Mes > 12) throw new ArgumentException("Indique el mes de la ministración.");
            if (dto.Mes != folio.Mes)
                dto.Avisos.Add("El folio es de " + MinistracionCalculo.NombreMes[folio.Mes] + " y la ministración se registra en " + MinistracionCalculo.NombreMes[dto.Mes] + ".");
            if (dto.Importe <= 0) throw new ArgumentException("Capture el importe del volante.");
            dto.Importe = Math.Round(dto.Importe, 2);
            if (dto.Renglones == null || dto.Renglones.Count == 0) throw new ArgumentException("Capture al menos un renglón del volante (TR FTE SFTE RM PF DM PROY e importe).");
            int n = 0;
            var vistos = new HashSet<string>();
            foreach (var r in dto.Renglones)
            {
                r.Renglon = ++n;
                r.Avisos = new List<string>(); r.Diagnostico = new List<DiagnosticoMinistracion>();
                r.Enlace = MinistracionCalculo.Normalizar(r.Enlace ?? new EnlaceMinistracion());
                var e = r.Enlace;
                if (new[] { e.TR, e.FF, e.SFF, e.RA, e.PF, e.DM, e.GA }.Any(string.IsNullOrEmpty))
                    throw new ArgumentException("Renglón " + n + ": capture todos los segmentos del enlace (TR, FTE, SFTE, RM, PF, DM y PROY).");
                if (r.Importe <= 0) throw new ArgumentException("Renglón " + n + ": capture el importe.");
                r.Importe = Math.Round(r.Importe, 2);
                if (!vistos.Add(e.Llave)) throw new ArgumentException("El enlace " + e.Texto + " está repetido en el volante.");
                string errDm = MinistracionCalculo.ValidarDigito(dto.TipoFolio, e.DM);
                if (errDm != null) throw new ArgumentException("Renglón " + n + " (" + e.Texto + "): " + errDm);
            }
        }

        // ------------------------------------------------------------------ Guardar / registrar

        /// <summary>
        /// Guarda la ministración. Como borrador no necesita cuadrar; para registrar, cada clave se vuelve a calcular
        /// dentro de la transacción (con las claves bloqueadas) y todo debe cuadrar al centavo.
        /// </summary>
        public MinistracionDto Guardar(MinistracionDto dto, bool registrar, int? usuarioId)
        {
            Preparar(dto, true);
            return EnTransaccion((db, tx) =>
            {
                if (dto.Id.HasValue)
                {
                    int? est = db.ExecuteScalar<int?>("SELECT EstatusId FROM dbo.ministracion WITH (UPDLOCK) WHERE Id = @id", new { id = dto.Id }, tx);
                    if (!est.HasValue) throw new ArgumentException("La ministración no existe.");
                    if (est.Value != EstatusMinistracion.Borrador) throw new ArgumentException("Solo una ministración en borrador se puede modificar. Una registrada se cancela.");
                }
                int repetido = db.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.ministracion WHERE Ejercicio = @Ejercicio AND Folio = @Folio AND Id <> ISNULL(@Id, 0)", new { dto.Ejercicio, dto.Folio, dto.Id }, tx);
                if (repetido > 0) throw new ArgumentException("El folio " + dto.Folio + " ya está capturado en el ejercicio " + dto.Ejercicio + ".");

                var ctx = Cargar(db, tx, dto.Ejercicio, dto.Renglones.Select(r => r.Enlace), dto.Id, registrar);
                var delEncabezado = FuenteDe(ctx.Fuentes, dto.FuenteTipo, dto.CargaId, dto.OficioId);

                // Lo capturado por el usuario se respeta, pero cada clave se compara contra lo propuesto recalculado
                // con los mismos oficios (cada clave trae el oficio con el que recibe).
                foreach (var r in dto.Renglones)
                {
                    var capturadas = (r.Claves ?? new List<ClavePropuestaMinistracion>()).Where(c => c.Importe != 0).ToList();
                    foreach (var c in capturadas.Where(c => string.IsNullOrEmpty(c.FuenteLlave) && delEncabezado != null))
                    {
                        c.FuenteTipo = delEncabezado.Tipo; c.CargaId = delEncabezado.CargaId; c.OficioId = delEncabezado.OficioId;
                    }
                    var llaves = new HashSet<string>(capturadas.Select(c => c.FuenteLlave).Concat(r.FuentesElegidas ?? new List<string>()).Where(x => !string.IsNullOrEmpty(x)));
                    if (llaves.Count == 0 && delEncabezado != null) llaves.Add(delEncabezado.Llave);
                    var elegidas = ctx.Fuentes.Where(f => f.Llave != "S:" && llaves.Contains(f.Llave)).ToList();
                    var sinOficio = llaves.FirstOrDefault(k => elegidas.All(f => f.Llave != k));
                    if (sinOficio != null) throw new ArgumentException("Uno de los oficios elegidos no existe en el ejercicio " + dto.Ejercicio + ".");
                    r.FuentesElegidas = elegidas.Select(f => f.Llave).ToList();

                    var calc = MinistracionCalculo.ClavesDeRenglon(ctx.Claves, r.Enlace, dto.Mes, elegidas, ctx.Pos)
                                                  .ToDictionary(c => c.PresupuestoCalendarizadoId + "|" + c.FuenteLlave);
                    var nuevas = new List<ClavePropuestaMinistracion>();
                    foreach (var c in capturadas)
                    {
                        ClavePropuestaMinistracion k;
                        if (!calc.TryGetValue(c.PresupuestoCalendarizadoId + "|" + c.FuenteLlave, out k))
                            throw new ArgumentException("La clave " + c.Clave + " no pertenece al enlace " + r.Enlace.Texto + " o no tiene recurso en el mes con el oficio " +
                                                        (c.NumOficio ?? "elegido") + ".");
                        k.Importe = Math.Round(c.Importe, 2);
                        nuevas.Add(k);
                    }
                    r.Claves = nuevas;
                }
                EncabezadoDeFuentes(dto, ctx, dto.Renglones.SelectMany(r => r.Claves).Select(c => c.FuenteLlave)
                                                 .Concat(dto.Renglones.SelectMany(r => r.FuentesElegidas)));
                dto.Errores.AddRange(MinistracionCalculo.Cuadre(dto.Importe, dto.Renglones));
                dto.Cuadra = dto.Errores.Count == 0;
                if (registrar && !dto.Cuadra)
                    throw new MinistracionInvalidaException("No se puede registrar: la ministración no cuadra.", dto);
                if (dto.Renglones.Any(r => r.Claves.Any(c => c.Importe > c.Propuesto)))
                    throw new MinistracionInvalidaException("Hay claves con más de lo disponible.", dto);

                var p = new
                {
                    dto.Id, dto.Ejercicio, dto.Folio, dto.TipoFolio, dto.Mes, TipoClave = Limpio(dto.TipoClave), TipoDescripcion = Limpio(dto.TipoDescripcion),
                    dto.FechaVolante, dto.Importe, Concepto = Limpio(dto.Concepto), dto.FuenteTipo, dto.CargaId, dto.OficioId, dto.NumOficio,
                    Estatus = registrar ? EstatusMinistracion.Registrada : EstatusMinistracion.Borrador, usuarioId
                };
                if (dto.Id.HasValue)
                {
                    db.Execute(@"
                        UPDATE dbo.ministracion SET Folio = @Folio, TipoFolio = @TipoFolio, Mes = @Mes, TipoClave = @TipoClave, TipoDescripcion = @TipoDescripcion,
                               FechaVolante = @FechaVolante, Importe = @Importe, Concepto = @Concepto, FuenteTipo = @FuenteTipo, CargaId = @CargaId,
                               OficioId = @OficioId, NumOficio = @NumOficio, EstatusId = @Estatus, FechaModificacion = SYSDATETIME(),
                               FechaRegistro = CASE WHEN @Estatus = 2 THEN SYSDATETIME() END
                        WHERE Id = @Id;
                        DELETE FROM dbo.ministracion_clave WHERE MinistracionId = @Id;
                        DELETE FROM dbo.ministracion_enlace WHERE MinistracionId = @Id;", p, tx);
                }
                else
                {
                    dto.Id = db.ExecuteScalar<int>(@"
                        INSERT INTO dbo.ministracion (Ejercicio, Folio, TipoFolio, Mes, TipoClave, TipoDescripcion, FechaVolante, Importe, Concepto,
                                                      FuenteTipo, CargaId, OficioId, NumOficio, EstatusId, UsuarioId, FechaRegistro)
                        VALUES (@Ejercicio, @Folio, @TipoFolio, @Mes, @TipoClave, @TipoDescripcion, @FechaVolante, @Importe, @Concepto,
                                @FuenteTipo, @CargaId, @OficioId, @NumOficio, @Estatus, @usuarioId, CASE WHEN @Estatus = 2 THEN SYSDATETIME() END);
                        SELECT CAST(SCOPE_IDENTITY() AS INT);", p, tx);
                }
                foreach (var r in dto.Renglones)
                {
                    var e = r.Enlace;
                    r.Id = db.ExecuteScalar<int>(@"
                        INSERT INTO dbo.ministracion_enlace (MinistracionId, Renglon, TR, FF, SFF, RA, PF, DM, GA, Importe, Descripcion)
                        VALUES (@mid, @Renglon, @TR, @FF, @SFF, @RA, @PF, @DM, @GA, @Importe, @Descripcion);
                        SELECT CAST(SCOPE_IDENTITY() AS INT);",
                        new { mid = dto.Id, r.Renglon, e.TR, e.FF, e.SFF, e.RA, e.PF, e.DM, e.GA, r.Importe, Descripcion = Limpio(e.Descripcion) }, tx);
                    foreach (var c in r.Claves)
                        db.Execute(@"INSERT INTO dbo.ministracion_clave (MinistracionId, EnlaceId, PresupuestoCalendarizadoId, ClavePresupuestal, Mes, Importe,
                                                                         FuenteTipo, CargaId, OficioId, NumOficio)
                                     VALUES (@mid, @eid, @pid, @clave, @mes, @imp, @FuenteTipo, @CargaId, @OficioId, @NumOficio)",
                                   new { mid = dto.Id, eid = r.Id, pid = c.PresupuestoCalendarizadoId, clave = c.Clave, mes = dto.Mes, imp = c.Importe,
                                         c.FuenteTipo, c.CargaId, c.OficioId, NumOficio = Recortar(c.NumOficio, 100) }, tx);
                }
                dto.EstatusId = p.Estatus;
                if (registrar) SincronizarMinistrado(db, tx, dto.Renglones.SelectMany(r => r.Claves).Select(c => c.PresupuestoCalendarizadoId));
                return dto;
            });
        }

        /// <summary>
        /// Deja la columna presupuestocalendarizado.Ministrado igual a lo ministrado registrado (vista vw_ministrado_clave_mes),
        /// para que cualquier consulta o reporte que lea la tabla vea lo mismo. No toca el aprobado ni el calendario.
        /// </summary>
        internal static void SincronizarMinistrado(SqlConnection db, SqlTransaction tx, IEnumerable<int> ids)
        {
            var lista = ids.Distinct().ToList();
            if (lista.Count == 0) return;
            db.Execute(@"UPDATE p SET Ministrado = ISNULL((SELECT SUM(v.Ministrado) FROM dbo.vw_ministrado_clave_mes v WHERE v.PresupuestoCalendarizadoId = p.Id), 0)
                         FROM dbo.presupuestocalendarizado p WHERE p.Id IN @lista", new { lista }, tx);
        }

        /// <summary>Registra un borrador ya guardado (se vuelve a calcular y debe cuadrar).</summary>
        public MinistracionDto Registrar(int id, int? usuarioId)
        {
            var dto = Obtener(id, false);
            if (dto == null) throw new ArgumentException("La ministración no existe.");
            if (dto.EstatusId != EstatusMinistracion.Borrador) throw new ArgumentException("Solo una ministración en borrador se puede registrar.");
            return Guardar(dto, true, usuarioId);
        }

        public void EliminarBorrador(int id)
        {
            EnTransaccion((db, tx) =>
            {
                int? est = db.ExecuteScalar<int?>("SELECT EstatusId FROM dbo.ministracion WITH (UPDLOCK) WHERE Id = @id", new { id }, tx);
                if (!est.HasValue) throw new ArgumentException("La ministración no existe.");
                if (est.Value != EstatusMinistracion.Borrador) throw new ArgumentException("Solo se puede eliminar un borrador. Una ministración registrada se cancela.");
                db.Execute(@"DELETE FROM dbo.ministracion_clave WHERE MinistracionId = @id;
                             DELETE FROM dbo.ministracion_enlace WHERE MinistracionId = @id;
                             DELETE FROM dbo.ministracion_cancelacion WHERE MinistracionId = @id;
                             DELETE FROM dbo.ministracion WHERE Id = @id;", new { id }, tx);
                return 0;
            });
        }

        // ------------------------------------------------------------------ Corregir folio

        /// <summary>
        /// Corrige el número de ministración (folio) mal capturado, sin tocar nada más: importes, mes, claves,
        /// oficios, cancelaciones y gastos siguen igual (están ligados por Id; solo se actualiza el folio que muestran).
        /// El folio nuevo debe ser del mismo ejercicio y no existir. Si cambia el tipo (MM, MD, MV...) se revisa el dígito
        /// de ministración de cada renglón. Si el mes del folio no es el de la ministración, solo se avisa.
        /// </summary>
        public CorregirFolioResultado CorregirFolio(int id, CorregirFolioRequest req)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.Motivo)) throw new ArgumentException("Capture el motivo de la corrección.");
            var folio = MinistracionCalculo.LeerFolio(req.Folio);
            if (folio == null) throw new ArgumentException("El folio debe tener la forma del volante: AAAAMM-TT00000 (p. ej. 202603-MM00859).");
            return EnTransaccion((db, tx) =>
            {
                var m = db.QuerySingleOrDefault("SELECT Id, Ejercicio, Folio, TipoFolio, CAST(Mes AS INT) AS Mes, CAST(EstatusId AS INT) AS EstatusId FROM dbo.ministracion WITH (UPDLOCK) WHERE Id = @id", new { id }, tx);
                if (m == null) throw new ArgumentException("La ministración no existe.");
                if ((int)m.EstatusId == EstatusMinistracion.Cancelada) throw new ArgumentException("La ministración está cancelada: no se corrige su folio.");
                string anterior = (string)m.Folio;
                if (folio.Folio == anterior) throw new ArgumentException("El folio nuevo es igual al actual.");
                if (folio.Anio != (int)m.Ejercicio) throw new ArgumentException("El folio " + folio.Folio + " es del año " + folio.Anio + " y la ministración es del ejercicio " + m.Ejercicio + ".");
                var otra = db.QuerySingleOrDefault<string>("SELECT TOP 1 CAST(Id AS NVARCHAR(12)) FROM dbo.ministracion WHERE Ejercicio = @ej AND Folio = @f AND Id <> @id",
                    new { ej = (int)m.Ejercicio, f = folio.Folio, id }, tx);
                if (otra != null) throw new ArgumentException("Ya existe otra ministración con el folio " + folio.Folio + " (Id " + otra + ").");
                var r = new CorregirFolioResultado { Id = id, Anterior = anterior, Folio = folio.Folio };
                if (folio.Tipo != (string)m.TipoFolio)
                {
                    foreach (var dm in db.Query<string>("SELECT DISTINCT DM FROM dbo.ministracion_enlace WHERE MinistracionId = @id", new { id }, tx))
                    {
                        string err = MinistracionCalculo.ValidarDigito(folio.Tipo, dm);
                        if (err != null) throw new ArgumentException("El tipo cambia de " + m.TipoFolio + " a " + folio.Tipo + " y no cuadra con un renglón (DM " + dm + "): " + err);
                    }
                    r.Avisos.Add("El tipo de ministración cambió de " + m.TipoFolio + " a " + folio.Tipo + ".");
                }
                if (folio.Mes != (int)m.Mes)
                    r.Avisos.Add("El folio es de " + MinistracionCalculo.NombreMes[folio.Mes] + " y la ministración sigue registrada en " +
                                 MinistracionCalculo.NombreMes[(int)m.Mes] + " (el mes no se cambia).");
                db.Execute("UPDATE dbo.ministracion SET Folio = @f, TipoFolio = @t, FechaModificacion = SYSDATETIME() WHERE Id = @id",
                    new { f = folio.Folio, t = folio.Tipo, id }, tx);
                // Todo lo que depende de la ministración (claves, cancelaciones, gastos...) está ligado por MinistracionId, así que no cambia.
                // Solo se actualiza el folio que guardan como texto para mostrarlo: toda tabla con columnas MinistracionId y Folio
                // (hoy cancelacion_ministracion_det; cuando exista, la de gastos).
                var tablas = db.Query<string>(@"
                    SELECT QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name)
                    FROM sys.tables t
                    WHERE t.name <> N'ministracion'
                      AND EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = N'MinistracionId')
                      AND EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = N'Folio')", null, tx).ToList();
                foreach (var t in tablas)
                {
                    int k = db.Execute("UPDATE " + t + " SET Folio = @f WHERE MinistracionId = @id AND Folio = @anterior", new { f = folio.Folio, id, anterior }, tx);
                    r.CancelacionesActualizadas += k;
                    if (k > 0) r.Avisos.Add(k + " registro(s) de " + t.Replace("[dbo].", "").Trim('[', ']') + " ahora muestran el folio nuevo (siguen ligados igual).");
                }
                return r;
            });
        }

        // ------------------------------------------------------------------ Cancelar

        /// <summary>
        /// Cancelación total (sin claves) o parcial (importe por clave). Lo cancelado vuelve a estar disponible en el mes de la clave.
        /// </summary>
        public MinistracionDto Cancelar(int id, CancelarMinistracionRequest req, int? usuarioId)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.Motivo)) throw new ArgumentException("Escriba el motivo de la cancelación.");
            string motivo = req.Motivo.Trim();
            EnTransaccion((db, tx) =>
            {
                int? est = db.ExecuteScalar<int?>("SELECT EstatusId FROM dbo.ministracion WITH (UPDLOCK) WHERE Id = @id", new { id }, tx);
                if (!est.HasValue) throw new ArgumentException("La ministración no existe.");
                if (est.Value != EstatusMinistracion.Registrada) throw new ArgumentException("Solo una ministración registrada se puede cancelar. Un borrador se elimina.");
                var claves = db.Query("SELECT Id, PresupuestoCalendarizadoId, ClavePresupuestal, Importe, Cancelado FROM dbo.ministracion_clave WHERE MinistracionId = @id", new { id }, tx)
                               .ToDictionary(c => (int)c.Id);
                var items = (req.Claves ?? new List<CancelarClaveItem>()).Where(c => c.Importe != 0).ToList();
                if (items.Count == 0)
                {
                    decimal total = claves.Values.Sum(c => (decimal)c.Importe - (decimal)c.Cancelado);
                    db.Execute(@"UPDATE dbo.ministracion_clave SET Cancelado = Importe WHERE MinistracionId = @id;
                                 UPDATE dbo.ministracion SET EstatusId = 3, FechaCancelacion = SYSDATETIME(), MotivoCancelacion = @motivo, FechaModificacion = SYSDATETIME() WHERE Id = @id;
                                 INSERT INTO dbo.ministracion_cancelacion (MinistracionId, ClaveId, Importe, Motivo, UsuarioId) VALUES (@id, NULL, @total, @motivo, @usuarioId);",
                               new { id, motivo, total, usuarioId }, tx);
                    SincronizarMinistrado(db, tx, claves.Values.Select(c => (int)c.PresupuestoCalendarizadoId));
                    return 0;
                }
                foreach (var it in items)
                {
                    dynamic c;
                    if (!claves.TryGetValue(it.ClaveId, out c)) throw new ArgumentException("La clave a cancelar no pertenece a esta ministración.");
                    decimal imp = Math.Round(it.Importe, 2), queda = (decimal)c.Importe - (decimal)c.Cancelado;
                    if (imp < 0) throw new ArgumentException("El importe a cancelar no puede ser negativo.");
                    if (imp > queda)
                        throw new ArgumentException(string.Format(MinistracionCalculo.Mx, "A la clave {0} solo le quedan {1:C2} por cancelar.", (string)c.ClavePresupuestal, queda));
                    db.Execute(@"UPDATE dbo.ministracion_clave SET Cancelado = Cancelado + @imp WHERE Id = @cid;
                                 INSERT INTO dbo.ministracion_cancelacion (MinistracionId, ClaveId, Importe, Motivo, UsuarioId) VALUES (@id, @cid, @imp, @motivo, @usuarioId);",
                               new { id, cid = it.ClaveId, imp, motivo, usuarioId }, tx);
                }
                SincronizarMinistrado(db, tx, db.Query<int>("SELECT PresupuestoCalendarizadoId FROM dbo.ministracion_clave WHERE MinistracionId = @id", new { id }, tx));
                // Si ya no queda nada, la ministración queda cancelada
                decimal resto = db.ExecuteScalar<decimal>("SELECT ISNULL(SUM(Importe - Cancelado), 0) FROM dbo.ministracion_clave WHERE MinistracionId = @id", new { id }, tx);
                db.Execute(@"UPDATE dbo.ministracion SET FechaModificacion = SYSDATETIME(),
                                    EstatusId = CASE WHEN @resto = 0 THEN 3 ELSE EstatusId END,
                                    FechaCancelacion = CASE WHEN @resto = 0 THEN SYSDATETIME() ELSE FechaCancelacion END,
                                    MotivoCancelacion = CASE WHEN @resto = 0 THEN @motivo ELSE MotivoCancelacion END
                             WHERE Id = @id", new { id, resto, motivo }, tx);
                return 0;
            });
            return Obtener(id, false);
        }

        // ------------------------------------------------------------------ Consultas

        public MinistracionDto Obtener(int id, bool recalcular)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                var dto = db.QuerySingleOrDefault<MinistracionDto>(@"
                    SELECT Id, Ejercicio, Folio, TipoFolio, CAST(Mes AS INT) AS Mes, TipoClave, TipoDescripcion, FechaVolante, Importe, Concepto,
                           FuenteTipo, CargaId, OficioId, NumOficio, CAST(EstatusId AS INT) AS EstatusId, FechaRegistro, FechaCancelacion, MotivoCancelacion,
                           CAST(CASE WHEN ArchivoVolante IS NULL THEN 0 ELSE 1 END AS BIT) AS TieneVolante
                    FROM dbo.ministracion WHERE Id = @id", new { id });
                if (dto == null) return null;
                var enlaces = db.Query(@"SELECT Id, Renglon, TR, FF, SFF, RA, PF, DM, GA, Importe, Descripcion FROM dbo.ministracion_enlace
                                         WHERE MinistracionId = @id ORDER BY Renglon", new { id }).ToList();
                var claves = db.Query<ClavePropuestaMinistracion>(@"
                    SELECT c.Id, c.PresupuestoCalendarizadoId, c.ClavePresupuestal AS Clave, CAST(c.Mes AS INT) AS Mes, c.Importe, c.Cancelado,
                           c.FuenteTipo, c.CargaId, c.OficioId, c.NumOficio
                    FROM dbo.ministracion_clave c WHERE c.MinistracionId = @id ORDER BY c.ClavePresupuestal, c.Id", new { id }).ToList();
                var porEnlace = db.Query("SELECT Id, EnlaceId FROM dbo.ministracion_clave WHERE MinistracionId = @id", new { id })
                                  .ToDictionary(x => (int)x.Id, x => (int)x.EnlaceId);
                foreach (var e in enlaces)
                {
                    var r = new RenglonMinistracionDto
                    {
                        Id = (int)e.Id, Renglon = (int)e.Renglon, Importe = (decimal)e.Importe,
                        Enlace = new EnlaceMinistracion { TR = e.TR, FF = e.FF, SFF = e.SFF, RA = e.RA, PF = e.PF, DM = e.DM, GA = e.GA, Importe = (decimal)e.Importe, Descripcion = e.Descripcion }
                    };
                    r.Claves = claves.Where(c => porEnlace[c.Id.Value] == r.Id).ToList();
                    foreach (var c in r.Claves) c.Propuesto = c.Importe;
                    r.FuentesElegidas = r.Claves.Select(c => c.FuenteLlave).Where(x => x != "").Distinct().ToList();
                    dto.Renglones.Add(r);
                }
                if (recalcular && dto.EstatusId == EstatusMinistracion.Borrador)
                {
                    // Para seguir editando: lo propuesto se recalcula y se respeta lo capturado
                    var ctx = Cargar(db, null, dto.Ejercicio, dto.Renglones.Select(r => r.Enlace), dto.Id, false);
                    var delEncabezado = FuenteDe(ctx.Fuentes, dto.FuenteTipo, dto.CargaId, dto.OficioId);
                    foreach (var r in dto.Renglones)
                    {
                        r.Fuentes = MinistracionCalculo.FuentesDeRenglon(ctx.Claves, r.Enlace, dto.Mes, ctx.Fuentes, ctx.Pos).Where(f => f.Fuente.Llave != "S:").ToList();
                        foreach (var f in r.Fuentes) f.Coincide = f.Importe == r.Importe;
                        var llaves = new HashSet<string>(r.FuentesElegidas);
                        if (llaves.Count == 0 && delEncabezado != null) llaves.Add(delEncabezado.Llave);
                        var elegidas = ctx.Fuentes.Where(f => f.Llave != "S:" && llaves.Contains(f.Llave)).ToList();
                        r.FuentesElegidas = elegidas.Select(f => f.Llave).ToList();
                        if (elegidas.Count == 0) continue;
                        var capt = r.Claves.ToDictionary(c => c.PresupuestoCalendarizadoId + "|" + c.FuenteLlave, c => c.Importe);
                        r.Claves = MinistracionCalculo.ClavesDeRenglon(ctx.Claves, r.Enlace, dto.Mes, elegidas, ctx.Pos)
                            .Where(c => c.Propuesto > 0 || capt.ContainsKey(c.PresupuestoCalendarizadoId + "|" + c.FuenteLlave)).ToList();
                        foreach (var c in r.Claves) { decimal v; c.Importe = capt.TryGetValue(c.PresupuestoCalendarizadoId + "|" + c.FuenteLlave, out v) ? v : 0; }
                        if (r.Diferencia != 0) Diagnosticar(db, null, dto, r, ctx, elegidas);
                    }
                    dto.Errores = MinistracionCalculo.Cuadre(dto.Importe, dto.Renglones);
                }
                else dto.Errores = MinistracionCalculo.Cuadre(dto.Importe, dto.Renglones).Where(e => !e.Contains("solo tiene")).ToList();
                dto.Cuadra = dto.Errores.Count == 0;
                return dto;
            }
        }

        public List<MinistracionResumenDto> Listar(int ejercicio, int? mes, int? estatus, string tipoFolio, string texto)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                return db.Query<MinistracionResumenDto>(@"
                    SELECT m.Id, m.Ejercicio, m.Folio, m.TipoFolio, CAST(m.Mes AS INT) AS Mes, m.TipoClave, m.TipoDescripcion, m.Importe,
                           ISNULL((SELECT SUM(c.Cancelado) FROM dbo.ministracion_clave c WHERE c.MinistracionId = m.Id), 0) AS Cancelado,
                           m.FuenteTipo, m.NumOficio, CAST(m.EstatusId AS INT) AS EstatusId, m.FechaCreacion,
                           (SELECT COUNT(*) FROM dbo.ministracion_enlace e WHERE e.MinistracionId = m.Id) AS Renglones,
                           (SELECT COUNT(*) FROM dbo.ministracion_clave c WHERE c.MinistracionId = m.Id) AS Claves,
                           STUFF((SELECT N' · ' + e.TR + N' ' + e.FF + N' ' + e.SFF + N' ' + e.RA + N' ' + e.PF + N' ' + e.DM + N' ' + e.GA
                                  FROM dbo.ministracion_enlace e WHERE e.MinistracionId = m.Id ORDER BY e.Renglon
                                  FOR XML PATH(''), TYPE).value('.', 'NVARCHAR(MAX)'), 1, 3, N'') AS Enlaces,
                           CAST(CASE WHEN m.ArchivoVolante IS NULL THEN 0 ELSE 1 END AS BIT) AS TieneVolante
                    FROM dbo.ministracion m
                    WHERE m.Ejercicio = @ejercicio
                      AND (@mes IS NULL OR m.Mes = @mes)
                      AND (@estatus IS NULL OR m.EstatusId = @estatus)
                      AND (@tipoFolio IS NULL OR m.TipoFolio = @tipoFolio)
                      AND (@texto IS NULL OR m.Folio LIKE @like OR m.TipoDescripcion LIKE @like OR m.NumOficio LIKE @like OR m.Concepto LIKE @like
                           OR EXISTS (SELECT 1 FROM dbo.ministracion_clave c WHERE c.MinistracionId = m.Id AND (c.ClavePresupuestal LIKE @like OR c.NumOficio LIKE @like)))
                    ORDER BY m.Mes, m.Folio",
                    new
                    {
                        ejercicio, mes, estatus,
                        tipoFolio = string.IsNullOrWhiteSpace(tipoFolio) ? null : tipoFolio.Trim().ToUpperInvariant(),
                        texto = string.IsNullOrWhiteSpace(texto) ? null : texto.Trim(),
                        like = "%" + (texto ?? "").Trim() + "%"
                    }).ToList();
        }

        /// <summary>
        /// Resumen del mes por enlace: lo calendarizado, lo ministrado y lo que falta por ministrar.
        /// Sirve para ver qué volantes faltan de capturar.
        /// </summary>
        public List<ResumenEnlaceMesDto> ResumenMes(int ejercicio, int mes)
        {
            if (mes < 1 || mes > 12) throw new ArgumentException("Indique el mes.");
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                var pos = MinistracionCalculo.PosicionesEnlace(_estructuraRepo.ObtenerEstructura(ejercicio));
                string col = Col[mes];
                var claves = db.Query("SELECT Id, ClavePresupuestal, ISNULL(" + col + ", 0) AS Mes FROM dbo.presupuestocalendarizado WHERE Ejercicio = @ejercicio",
                                      new { ejercicio }).ToList();
                var ministrado = db.Query("SELECT PresupuestoCalendarizadoId AS Id, Ministrado FROM dbo.vw_ministrado_clave_mes WHERE Ejercicio = @ejercicio AND Mes = @mes",
                                          new { ejercicio, mes }).ToDictionary(x => (int)x.Id, x => (decimal)x.Ministrado);
                var pendientes = db.Query("SELECT f.PresupuestoCalendarizadoId AS Id, SUM(f." + col + ") AS Importe FROM dbo.presupuesto_afectaciones f " +
                                          "WHERE f.Estado = N'PENDIENTE' GROUP BY f.PresupuestoCalendarizadoId HAVING SUM(f." + col + ") <> 0")
                                   .ToDictionary(x => (int)x.Id, x => (decimal)x.Importe);
                return claves
                    .Select(c => new { E = MinistracionCalculo.EnlaceDe((string)c.ClavePresupuestal, pos), Id = (int)c.Id, Mes = (decimal)c.Mes })
                    .GroupBy(x => x.E.Llave)
                    .Select(g =>
                    {
                        decimal min = g.Sum(x => { decimal v; return ministrado.TryGetValue(x.Id, out v) ? v : 0; });
                        decimal pr = g.Sum(x => { decimal v; return pendientes.TryGetValue(x.Id, out v) ? v : 0; });
                        var e = g.First().E;
                        return new ResumenEnlaceMesDto
                        {
                            Enlace = e, Claves = g.Count(x => x.Mes != 0), Calendarizado = g.Sum(x => x.Mes), Ministrado = min,
                            PorMinistrar = g.Sum(x => x.Mes) - min, PorRecibir = pr,
                            Ministrable = MinistracionCalculo.ValidarDigito(e.DM == "9" ? "MV" : "MM", e.DM) == null
                        };
                    })
                    .Where(r => r.Calendarizado != 0 || r.Ministrado != 0 || r.PorRecibir != 0)
                    .OrderByDescending(r => r.PorMinistrar).ThenBy(r => r.Enlace.Texto).ToList();
            }
        }

        // ------------------------------------------------------------------ Volante (PDF)

        public void GuardarVolante(int id, string rutaRelativa)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                int n = db.Execute("UPDATE dbo.ministracion SET ArchivoVolante = @ruta, FechaModificacion = SYSDATETIME() WHERE Id = @id", new { id, ruta = rutaRelativa });
                if (n == 0) throw new ArgumentException("La ministración no existe.");
            }
        }

        public Tuple<string, int, string> DatosVolante(int id)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                var r = db.QuerySingleOrDefault("SELECT ArchivoVolante, Ejercicio, Folio FROM dbo.ministracion WHERE Id = @id", new { id });
                if (r == null) throw new ArgumentException("La ministración no existe.");
                return Tuple.Create((string)r.ArchivoVolante, (int)r.Ejercicio, (string)r.Folio);
            }
        }

        /// <summary>
        /// Analítico de ministraciones y claves (reporte): por clave, mes, oficio y adecuación, lo ministrado con cada orden de
        /// ministración (registradas, sin lo cancelado) y lo que falta ministrar (orden en blanco).
        /// Lo ministrado con un oficio se reparte entre sus adecuaciones en orden (fecha de solicitud): primero se cubre la
        /// primera adecuación, luego la siguiente. Ministrado + por ministrar de todos los oficios = calendarizado del mes.
        /// </summary>
        public List<AnaliticoMinistracionFila> Analitico(int ejercicio)
        {
            const string Inicial = "(presupuesto inicial)", SinIdentificar = "(sin adecuación identificada)";
            var res = new List<AnaliticoMinistracionFila>();
            var fondos = new Dictionary<string, string>();
            foreach (var f in Fondos(ejercicio)) if (f.ClaveCompuesta != null && !fondos.ContainsKey(f.ClaveCompuesta)) fondos[f.ClaveCompuesta] = f.Descripcion;
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                var ctx = Cargar(db, null, ejercicio, null, null, false);
                int? cargaUnica = ctx.Fuentes.Where(f => f.Tipo == FuenteMinistracion.Inicial).Select(f => f.CargaId).FirstOrDefault();
                var ids = new HashSet<int>(ctx.Claves.Select(c => c.Id));
                Func<string, int, AnaliticoMinistracionFila> nueva = (clave, mes) =>
                {
                    var e = MinistracionCalculo.EnlaceDe(clave, ctx.Pos);
                    string fondo;
                    fondos.TryGetValue((e.TR ?? "") + (e.FF ?? "") + (e.RA ?? "") + (e.PF ?? ""), out fondo);
                    return new AnaliticoMinistracionFila
                    {
                        Clave = clave, Mes = mes, MesNombre = MinistracionCalculo.NombreMes[mes],
                        Enlace = string.Join("-", new[] { e.TR, e.FF, e.SFF, e.RA, e.PF, e.DM, e.GA }),
                        Fondo = string.IsNullOrWhiteSpace(fondo) ? "(sin fondo en catálogo) " + e.PF : fondo
                    };
                };

                // Lo ministrado por clave, mes y oficio, con su orden de ministración
                var ministrado = new Dictionary<string, List<Tuple<string, string, decimal>>>();   // clave|mes|llave → (folio, tipo, importe)
                foreach (var m in db.Query(@"
                    SELECT c.PresupuestoCalendarizadoId AS Id, CAST(c.Mes AS INT) AS Mes, c.FuenteTipo, c.CargaId, c.OficioId,
                           m.Folio, m.TipoFolio, SUM(c.Importe - c.Cancelado) AS Importe
                    FROM dbo.ministracion_clave c JOIN dbo.ministracion m ON m.Id = c.MinistracionId
                    WHERE m.EstatusId = 2 AND m.Ejercicio = @ejercicio
                    GROUP BY c.PresupuestoCalendarizadoId, c.Mes, c.FuenteTipo, c.CargaId, c.OficioId, m.Folio, m.TipoFolio
                    HAVING SUM(c.Importe - c.Cancelado) <> 0", new { ejercicio }))
                {
                    if (!ids.Contains((int)m.Id)) continue;
                    string llave = (string)m.FuenteTipo == FuenteMinistracion.Inicial ? "I:" + ((int?)m.CargaId ?? cargaUnica ?? 0) : "O:" + (int?)m.OficioId;
                    string k = m.Id + "|" + m.Mes + "|" + llave;
                    List<Tuple<string, string, decimal>> l;
                    if (!ministrado.TryGetValue(k, out l)) ministrado[k] = l = new List<Tuple<string, string, decimal>>();
                    l.Add(Tuple.Create((string)m.Folio, (string)m.TipoFolio, (decimal)m.Importe));
                }

                // Lo cancelado con documento (cancelaciones de ministración): ya salió del calendario del mes
                var canceladoDoc = new Dictionary<string, decimal>();
                if (db.ExecuteScalar<int>("SELECT CASE WHEN OBJECT_ID(N'dbo.vw_cancelado_documento', N'V') IS NULL THEN 0 ELSE 1 END") == 1)
                    foreach (var m in db.Query(@"
                        SELECT c.PresupuestoCalendarizadoId AS Id, CAST(c.Mes AS INT) AS Mes, c.FuenteTipo, c.CargaId, c.OficioId, SUM(d.Cancelado) AS Importe
                        FROM dbo.ministracion_clave c JOIN dbo.ministracion m ON m.Id = c.MinistracionId
                        JOIN dbo.vw_cancelado_documento d ON d.MinistracionClaveId = c.Id
                        WHERE m.Ejercicio = @ejercicio
                        GROUP BY c.PresupuestoCalendarizadoId, c.Mes, c.FuenteTipo, c.CargaId, c.OficioId", new { ejercicio }))
                    {
                        string llave = (string)m.FuenteTipo == FuenteMinistracion.Inicial ? "I:" + ((int?)m.CargaId ?? cargaUnica ?? 0) : "O:" + (int?)m.OficioId;
                        string k = m.Id + "|" + m.Mes + "|" + llave;
                        decimal v; canceladoDoc.TryGetValue(k, out v);
                        canceladoDoc[k] = v + (decimal)m.Importe;
                    }

                // Lo que cada adecuación aplicada puso en cada mes de la clave (por oficio, en orden de solicitud)
                var adecs = new Dictionary<string, List<Tuple<string, decimal[]>>>();               // clave|llave → (número, meses)
                foreach (IDictionary<string, object> a in db.Query(@"
                    SELECT f.PresupuestoCalendarizadoId AS Id, a.OficioId, a.NumSolicitud, " + string.Join(", ", Col.Select(c => "SUM(f." + c + ") AS " + c)) + @"
                    FROM dbo.presupuesto_afectaciones f
                    JOIN dbo.adecuaciones a ON a.Id = f.AdecuacionId
                    JOIN dbo.presupuestocalendarizado p ON p.Id = f.PresupuestoCalendarizadoId
                    WHERE f.Estado = N'APLICADO' AND p.Ejercicio = @ejercicio
                    GROUP BY f.PresupuestoCalendarizadoId, a.OficioId, a.NumSolicitud, a.FechaSolicitud, a.Id
                    ORDER BY a.FechaSolicitud, a.Id", new { ejercicio }))
                {
                    string k = a["Id"] + "|" + (a["OficioId"] == null ? "S:" : "O:" + a["OficioId"]);
                    var v = new decimal[13];
                    for (int i = 0; i < 13; i++) v[i] = a[Col[i]] == null ? 0 : Convert.ToDecimal(a[Col[i]]);
                    List<Tuple<string, decimal[]>> l;
                    if (!adecs.TryGetValue(k, out l)) adecs[k] = l = new List<Tuple<string, decimal[]>>();
                    l.Add(Tuple.Create(string.IsNullOrWhiteSpace(a["NumSolicitud"] as string) ? "(sin número)" : (string)a["NumSolicitud"], v));
                }

                foreach (var c in ctx.Claves)
                    for (int mes = 1; mes <= 12; mes++)
                    {
                        foreach (var f in ctx.Fuentes)
                        {
                            decimal asignado, minF, disp;
                            MinistracionCalculo.Propuesto(c, mes, f, out asignado, out minF, out disp);
                            List<Tuple<string, string, decimal>> mins;
                            ministrado.TryGetValue(c.Id + "|" + mes + "|" + f.Llave, out mins);
                            mins = mins ?? new List<Tuple<string, string, decimal>>();
                            decimal cancDoc; canceladoDoc.TryGetValue(c.Id + "|" + mes + "|" + f.Llave, out cancDoc);
                            if (Math.Round(asignado, 2) == 0 && mins.Count == 0 && cancDoc == 0) continue;

                            // Partes del recurso del oficio en el mes: el presupuesto inicial o cada adecuación
                            var partes = new List<Tuple<string, decimal>>();
                            if (f.Tipo == FuenteMinistracion.Inicial) partes.Add(Tuple.Create(Inicial, Math.Round(asignado, 2)));
                            else
                            {
                                List<Tuple<string, decimal[]>> l;
                                if (adecs.TryGetValue(c.Id + "|" + f.Llave, out l))
                                    foreach (var x in l) if (Math.Round(x.Item2[mes], 2) != 0) partes.Add(Tuple.Create(x.Item1, Math.Round(x.Item2[mes], 2)));
                            }
                            string oficio = f.NumOficio ?? f.Descripcion, origen = f.Tipo == FuenteMinistracion.Inicial ? "Presupuesto inicial" : "Adecuación";
                            Action<string, string, string, decimal, decimal> fila = (adec, folio, tipo, min, por) =>
                            {
                                if (min == 0 && por == 0) return;
                                var r = nueva(c.Clave, mes);
                                r.Oficio = oficio; r.FuenteTipo = origen; r.Adecuacion = adec; r.Orden = folio; r.Tipo = tipo;
                                r.Ministrado = min; r.PorMinistrar = por;
                                res.Add(r);
                            };

                            // Lo ministrado cubre las partes positivas en orden; lo que no alcanza queda por ministrar
                            var pos = partes.Where(x => x.Item2 > 0).Select(x => new[] { x.Item2 }).ToList();
                            var nomPos = partes.Where(x => x.Item2 > 0).Select(x => x.Item1).ToList();
                            int i = 0;
                            decimal deMas = 0;   // ministrado de más sobre lo que puso el oficio
                            string ultima = nomPos.Count > 0 ? nomPos[nomPos.Count - 1] : f.Tipo == FuenteMinistracion.Inicial ? Inicial : SinIdentificar;
                            foreach (var m in mins.OrderBy(x => x.Item1, StringComparer.Ordinal))
                            {
                                decimal resto = m.Item3;
                                while (resto > 0 && i < pos.Count)
                                {
                                    decimal toma = Math.Min(resto, pos[i][0]);
                                    fila(nomPos[i], m.Item1, m.Item2, toma, 0);
                                    pos[i][0] -= toma; resto -= toma;
                                    if (pos[i][0] <= 0) i++;
                                }
                                if (resto != 0) { fila(ultima, m.Item1, m.Item2, resto, 0); deMas += resto; }
                            }
                            if (deMas != 0) fila(ultima, null, null, 0, -deMas);   // así ministrado + por ministrar = lo que puso el oficio
                            // Lo cancelado con documento ya no está en el mes: no queda por ministrar
                            while (cancDoc > 0 && i < pos.Count)
                            {
                                decimal toma = Math.Min(cancDoc, pos[i][0]);
                                pos[i][0] -= toma; cancDoc -= toma;
                                if (pos[i][0] <= 0) i++;
                            }
                            if (cancDoc > 0) fila(ultima, null, null, 0, -cancDoc);
                            for (int j = 0; j < pos.Count; j++) if (pos[j][0] != 0) fila(nomPos[j], null, null, 0, pos[j][0]);
                            foreach (var x in partes.Where(x => x.Item2 < 0)) fila(x.Item1, null, null, 0, x.Item2);
                            // Si las adecuaciones no explican todo lo asignado (redondeos o datos antiguos), la diferencia queda sin identificar
                            decimal explicado = partes.Sum(x => x.Item2);
                            if (f.Tipo != FuenteMinistracion.Inicial && Math.Round(asignado - explicado, 2) != 0)
                                fila(SinIdentificar, null, null, 0, Math.Round(asignado - explicado, 2));
                        }
                        // Adecuaciones aplicadas sin oficio de autorización
                        List<Tuple<string, decimal[]>> sin;
                        if (adecs.TryGetValue(c.Id + "|S:", out sin))
                            foreach (var x in sin.Where(x => Math.Round(x.Item2[mes], 2) != 0))
                            {
                                var r = nueva(c.Clave, mes);
                                r.Oficio = "(sin oficio)"; r.FuenteTipo = "Adecuación"; r.Adecuacion = x.Item1; r.PorMinistrar = Math.Round(x.Item2[mes], 2);
                                res.Add(r);
                            }
                    }
            }
            foreach (var r in res) r.Calendarizado = r.Ministrado + r.PorMinistrar;
            return res.OrderBy(r => r.Enlace, StringComparer.Ordinal).ThenBy(r => r.Mes).ThenBy(r => r.Oficio, StringComparer.Ordinal)
                      .ThenBy(r => r.Orden ?? "\uffff", StringComparer.Ordinal).ThenBy(r => r.Adecuacion, StringComparer.Ordinal)
                      .ThenBy(r => r.Clave, StringComparer.Ordinal).ToList();
        }

        /// <summary>
        /// Catálogo de Programa Fondo del año (script 08): ClaveCompuesta = TR + FF + RA + PF (p. ej. 1528C001-00).
        /// La captura lo usa para poner la descripción del fondo de cada renglón del volante.
        /// </summary>
        public List<FondoMinistracionDto> Fondos(int ejercicio)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                return db.Query<FondoMinistracionDto>(@"
                    SELECT ClaveCompuesta, Clave, Descripcion FROM dbo.cat_programafondo
                    WHERE Anio = @ejercicio AND ISNULL(Activo, 1) = 1 AND ClaveCompuesta IS NOT NULL
                    ORDER BY ClaveCompuesta", new { ejercicio }).ToList();
        }

        /// <summary>Tipos de ministración ya usados (para sugerirlos al capturar).</summary>
        public List<TipoMinistracionUsadoDto> TiposUsados(int ejercicio)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                return db.Query<TipoMinistracionUsadoDto>(@"
                    SELECT TipoClave AS Clave, MAX(TipoDescripcion) AS Descripcion, COUNT(*) AS Veces
                    FROM dbo.ministracion WHERE TipoClave IS NOT NULL AND Ejercicio IN (@ejercicio, @ejercicio - 1)
                    GROUP BY TipoClave ORDER BY TipoClave", new { ejercicio }).ToList();
        }

        // ------------------------------------------------------------------ utilidades

        private static string Limpio(string s) { return string.IsNullOrWhiteSpace(s) ? null : s.Trim(); }
        private static string Recortar(string s, int max) { return s == null || s.Length <= max ? s : s.Substring(0, max); }

        private static T EnTransaccion<T>(Func<SqlConnection, SqlTransaction, T> accion)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                using (var tx = db.BeginTransaction())
                {
                    try { var r = accion(db, tx); tx.Commit(); return r; }
                    catch { tx.Rollback(); throw; }
                }
            }
        }
    }

    /// <summary>La ministración no cuadra o pasa de lo disponible: se devuelve con sus errores.</summary>
    public class MinistracionInvalidaException : ArgumentException
    {
        public MinistracionDto Ministracion { get; private set; }
        public MinistracionInvalidaException(string mensaje, MinistracionDto dto) : base(mensaje) { Ministracion = dto; }
    }
}
