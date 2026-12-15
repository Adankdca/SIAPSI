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
    ///   2. Se elige el oficio (presupuesto inicial o un oficio de autorización de adecuaciones).
    ///   3. "Buscar claves": todas las claves del enlace con lo disponible del mes de ese oficio (MinistracionCalculo).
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
            var llaves = new HashSet<string>(enlaces.Select(e => MinistracionCalculo.Normalizar(e).Llave));
            int? cargaUnica = ctx.Fuentes.Where(f => f.Tipo == FuenteMinistracion.Inicial).Select(f => f.CargaId).FirstOrDefault();

            var filas = db.Query("SELECT Id, ClavePresupuestal, CargaId, ISNULL(Aprobado, 0) AS Aprobado, " +
                                 string.Join(", ", Col.Select(c => "ISNULL(" + c + ", 0) AS " + c)) +
                                 " FROM dbo.presupuestocalendarizado WHERE Ejercicio = @ejercicio", new { ejercicio }, tx);
            ctx.Claves = new List<ClaveSaldoMinistracion>();
            foreach (IDictionary<string, object> f in filas)
            {
                string clave = (string)f["ClavePresupuestal"];
                if (!llaves.Contains(MinistracionCalculo.EnlaceDe(clave, ctx.Pos).Llave)) continue;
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
                SELECT c.PresupuestoCalendarizadoId AS Id, CAST(c.Mes AS INT) AS Mes, m.FuenteTipo, m.CargaId, m.OficioId, SUM(c.Importe - c.Cancelado) AS Importe
                FROM dbo.ministracion_clave c JOIN dbo.ministracion m ON m.Id = c.MinistracionId
                WHERE m.EstatusId = 2 AND m.Ejercicio = @ejercicio AND c.PresupuestoCalendarizadoId IN @ids AND (@excluir IS NULL OR m.Id <> @excluir)
                GROUP BY c.PresupuestoCalendarizadoId, c.Mes, m.FuenteTipo, m.CargaId, m.OficioId", new { ids, ejercicio, excluir = excluirId }, tx))
            {
                var c = porId[(int)m.Id];
                int mes = (int)m.Mes;
                decimal imp = (decimal)m.Importe;
                c.Ministrado[mes] += imp;
                var f = new FuenteMinistracion { Tipo = (string)m.FuenteTipo, CargaId = (int?)m.CargaId, OficioId = (int?)m.OficioId };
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
        /// Llena los renglones con las claves del enlace y lo disponible del mes del oficio elegido; si no se eligió
        /// oficio y uno solo cubre exactamente el volante, lo elige. Devuelve avisos y diagnóstico de lo que no cuadra.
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
            // Oficios con recurso para cada renglón (para elegir)
            foreach (var r in dto.Renglones)
            {
                r.Fuentes = MinistracionCalculo.FuentesDeRenglon(ctx.Claves, r.Enlace, dto.Mes, ctx.Fuentes, ctx.Pos)
                    .Where(f => f.Fuente.Llave != "S:").ToList();
                foreach (var f in r.Fuentes) f.Coincide = f.Importe == r.Importe;
            }
            var fuente = FuenteDe(ctx.Fuentes, dto.FuenteTipo, dto.CargaId, dto.OficioId);
            if (fuente == null)
            {
                // Se elige solo si un único oficio cuadra con TODOS los renglones
                var candidatos = ctx.Fuentes.Where(f => f.Llave != "S:" && dto.Renglones.All(r => r.Fuentes.Any(x => x.Fuente.Llave == f.Llave && x.Coincide))).ToList();
                if (candidatos.Count == 1)
                {
                    fuente = candidatos[0];
                    dto.Avisos.Add("Se eligió el oficio " + fuente.Descripcion + ": es el único con el que cuadra todo el volante.");
                }
            }
            if (fuente == null)
            {
                dto.FuenteTipo = null;
                foreach (var r in dto.Renglones) r.Claves = new List<ClavePropuestaMinistracion>();
                dto.Errores.Add("Elija el oficio con el que se ministra (abajo de cada renglón están los oficios que tienen recurso en el mes).");
                dto.Cuadra = false;
                return;
            }
            dto.FuenteTipo = fuente.Tipo; dto.CargaId = fuente.CargaId; dto.OficioId = fuente.OficioId; dto.NumOficio = fuente.NumOficio;

            foreach (var r in dto.Renglones)
            {
                r.Claves = MinistracionCalculo.ClavesDeRenglon(ctx.Claves, r.Enlace, dto.Mes, fuente, ctx.Pos).Where(c => c.Propuesto > 0).ToList();
                if (r.Claves.Count == 0)
                    r.Avisos.Add("Ninguna clave del enlace " + r.Enlace.Texto + " tiene recurso en " + MinistracionCalculo.NombreMes[dto.Mes] + " con este oficio.");
                if (conDiagnostico && r.Diferencia != 0) Diagnosticar(db, tx, dto, r, ctx, fuente);
            }
            dto.Errores.AddRange(MinistracionCalculo.Cuadre(dto.Importe, dto.Renglones));
            dto.Cuadra = dto.Errores.Count == 0;
        }

        /// <summary>Por qué no cuadra un renglón: adecuaciones sin registrar, lo ya ministrado y lo que hay con otros oficios.</summary>
        private void Diagnosticar(SqlConnection db, SqlTransaction tx, MinistracionDto dto, RenglonMinistracionDto r, Contexto ctx, FuenteMinistracion fuente)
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

            // Recurso del mes con otros oficios
            foreach (var f in r.Fuentes.Where(x => x.Fuente.Llave != fuente.Llave))
            {
                r.Diagnostico.Add(new DiagnosticoMinistracion
                {
                    Tipo = "OTRA_FUENTE", Importe = f.Importe,
                    Mensaje = string.Format(MinistracionCalculo.Mx, "Con {0} hay {1:C2} en {2} para {3} clave(s) de este enlace{4}.",
                        f.Fuente.Descripcion, f.Importe, mes, f.Claves, f.Coincide ? " (cuadra exacto con el renglón: ¿es el oficio correcto?)" : "")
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
            if (paraGuardar && dto.FuenteTipo != FuenteMinistracion.Inicial && dto.FuenteTipo != FuenteMinistracion.Adecuacion)
                throw new ArgumentException("Elija el oficio con el que se ministra.");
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
                var fuente = FuenteDe(ctx.Fuentes, dto.FuenteTipo, dto.CargaId, dto.OficioId);
                if (fuente == null) throw new ArgumentException("El oficio elegido no existe en el ejercicio.");
                dto.CargaId = fuente.CargaId; dto.OficioId = fuente.OficioId; dto.NumOficio = fuente.NumOficio;

                // Lo capturado por el usuario se respeta, pero cada clave se compara contra lo propuesto recalculado
                foreach (var r in dto.Renglones)
                {
                    var calc = MinistracionCalculo.ClavesDeRenglon(ctx.Claves, r.Enlace, dto.Mes, fuente, ctx.Pos).ToDictionary(c => c.PresupuestoCalendarizadoId);
                    var nuevas = new List<ClavePropuestaMinistracion>();
                    foreach (var c in (r.Claves ?? new List<ClavePropuestaMinistracion>()).Where(c => c.Importe != 0))
                    {
                        ClavePropuestaMinistracion k;
                        if (!calc.TryGetValue(c.PresupuestoCalendarizadoId, out k))
                            throw new ArgumentException("La clave " + c.Clave + " no pertenece al enlace " + r.Enlace.Texto + " o no tiene recurso en el mes con este oficio.");
                        k.Importe = Math.Round(c.Importe, 2);
                        nuevas.Add(k);
                    }
                    r.Claves = nuevas;
                }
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
                        db.Execute(@"INSERT INTO dbo.ministracion_clave (MinistracionId, EnlaceId, PresupuestoCalendarizadoId, ClavePresupuestal, Mes, Importe)
                                     VALUES (@mid, @eid, @pid, @clave, @mes, @imp)",
                                   new { mid = dto.Id, eid = r.Id, pid = c.PresupuestoCalendarizadoId, clave = c.Clave, mes = dto.Mes, imp = c.Importe }, tx);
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
        private static void SincronizarMinistrado(SqlConnection db, SqlTransaction tx, IEnumerable<int> ids)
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
                    SELECT c.Id, c.PresupuestoCalendarizadoId, c.ClavePresupuestal AS Clave, CAST(c.Mes AS INT) AS Mes, c.Importe, c.Cancelado
                    FROM dbo.ministracion_clave c WHERE c.MinistracionId = @id ORDER BY c.ClavePresupuestal", new { id }).ToList();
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
                    dto.Renglones.Add(r);
                }
                if (recalcular && dto.EstatusId == EstatusMinistracion.Borrador)
                {
                    // Para seguir editando: lo propuesto se recalcula y se respeta lo capturado
                    var ctx = Cargar(db, null, dto.Ejercicio, dto.Renglones.Select(r => r.Enlace), dto.Id, false);
                    var fuente = FuenteDe(ctx.Fuentes, dto.FuenteTipo, dto.CargaId, dto.OficioId);
                    foreach (var r in dto.Renglones)
                    {
                        r.Fuentes = MinistracionCalculo.FuentesDeRenglon(ctx.Claves, r.Enlace, dto.Mes, ctx.Fuentes, ctx.Pos).Where(f => f.Fuente.Llave != "S:").ToList();
                        foreach (var f in r.Fuentes) f.Coincide = f.Importe == r.Importe;
                        if (fuente == null) continue;
                        var capt = r.Claves.ToDictionary(c => c.PresupuestoCalendarizadoId, c => c.Importe);
                        r.Claves = MinistracionCalculo.ClavesDeRenglon(ctx.Claves, r.Enlace, dto.Mes, fuente, ctx.Pos).Where(c => c.Propuesto > 0 || capt.ContainsKey(c.PresupuestoCalendarizadoId)).ToList();
                        foreach (var c in r.Claves) { decimal v; c.Importe = capt.TryGetValue(c.PresupuestoCalendarizadoId, out v) ? v : 0; }
                        if (r.Diferencia != 0) Diagnosticar(db, null, dto, r, ctx, fuente);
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
                           OR EXISTS (SELECT 1 FROM dbo.ministracion_clave c WHERE c.MinistracionId = m.Id AND c.ClavePresupuestal LIKE @like))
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
