using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using Dapper;
using SIAP.Models;

namespace SIAP.Services.Ministraciones
{
    /// <summary>
    /// Cancelaciones de ministración (documento OM de Finanzas). Reglas:
    ///   1. Se cancela lo ministrado en un mes con una orden de ministración, revisando del mes más antiguo al más reciente.
    ///      Saldo cancelable = Ministrado − (cancelado + gastos + reintegro); gastos y reintegro en cero por ahora.
    ///   2. Cada renglón va al MES DE LA MINISTRACIÓN que dice el documento, no al mes actual.
    ///   3. Estatus 1 Formulación, 2 En trámite, 3 Registrada, 4 Cancelada. Desde EN TRÁMITE aplica:
    ///        - sube el Cancelado de la ministración (baja lo ministrado del mes) — tabla cancelacion_ministracion_aplic;
    ///        - le quita el importe al calendario de ese mes y lo cuenta como disminución de la clave, para que no se vuelva
    ///          a ministrar. El recurso queda en la posición virtual de la cancelación.
    ///   4. Una adecuación (traspaso compensado ET o reducción líquida ER) usa el recurso, por el total y completa.
    ///   La cancelación puede ser parcial o total del saldo.
    /// </summary>
    public class CancelacionMinistracionService
    {
        private static readonly CultureInfo Mx = CultureInfo.GetCultureInfo("es-MX");
        private static readonly string[] Col =
            { "PorLiberar", "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre" };
        private static readonly string[] NombreMes =
            { "", "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre" };

        // ------------------------------------------------------------------ Consultas

        public List<CancelacionResumenDto> Listar(int ejercicio, int? estatus, string texto)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                string like = string.IsNullOrWhiteSpace(texto) ? null : "%" + texto.Trim() + "%";
                return db.Query<CancelacionResumenDto>(@"
                    SELECT c.Id, c.Ejercicio, c.NumDocumento, c.Fecha, c.Importe, c.Concepto, c.EstatusId,
                           CAST(CASE WHEN ISNULL(c.ArchivoPdf, N'') <> N'' THEN 1 ELSE 0 END AS BIT) AS TienePdf,
                           (SELECT COUNT(*) FROM dbo.cancelacion_ministracion_det d WHERE d.CancelacionId = c.Id) AS Renglones,
                           STUFF((SELECT DISTINCT N', ' + d.Folio FROM dbo.cancelacion_ministracion_det d WHERE d.CancelacionId = c.Id FOR XML PATH(''), TYPE).value('.', 'NVARCHAR(MAX)'), 1, 2, N'') AS Folios,
                           STUFF((SELECT DISTINCT N', ' + RIGHT(N'0' + CAST(d.Mes AS NVARCHAR(2)), 2) FROM dbo.cancelacion_ministracion_det d WHERE d.CancelacionId = c.Id FOR XML PATH(''), TYPE).value('.', 'NVARCHAR(MAX)'), 1, 2, N'') AS Meses,
                           a.Id AS AdecuacionId, a.NumSolicitud AS AdecuacionSolicitud, t.Clave AS AdecuacionTipo, a.Estatus AS AdecuacionEstatus
                    FROM dbo.cancelacion_ministracion c
                    OUTER APPLY (SELECT TOP 1 x.Id, x.NumSolicitud, x.TipoId, x.Estatus FROM dbo.adecuaciones x
                                 WHERE x.CancelacionId = c.Id AND x.EstatusId <> 4 ORDER BY x.Id DESC) a
                    LEFT JOIN dbo.cat_adecuacion_tipo t ON t.Id = a.TipoId
                    WHERE c.Ejercicio = @ejercicio AND (@estatus IS NULL OR c.EstatusId = @estatus)
                      AND (@like IS NULL OR c.NumDocumento LIKE @like OR c.Concepto LIKE @like
                           OR EXISTS (SELECT 1 FROM dbo.cancelacion_ministracion_det d WHERE d.CancelacionId = c.Id AND (d.Folio LIKE @like OR d.ClavePresupuestal LIKE @like)))
                    ORDER BY c.Fecha DESC, c.Id DESC", new { ejercicio, estatus, like }).ToList();
            }
        }

        /// <summary>Cancelaciones en trámite o registradas cuyo recurso todavía no usa ninguna adecuación (para la captura de adecuaciones).</summary>
        public List<CancelacionResumenDto> Disponibles(int ejercicio, int? adecuacionId)
        {
            return Listar(ejercicio, null, null)
                .Where(c => (c.EstatusId == EstatusCancelacion.Tramite || c.EstatusId == EstatusCancelacion.Registrada) &&
                            (!c.AdecuacionId.HasValue || c.AdecuacionId == adecuacionId))
                .ToList();
        }

        public CancelacionDto Obtener(int id)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                var c = Leer(db, null, id);
                if (c != null) Validar(db, null, c, false);
                return c;
            }
        }

        /// <summary>Lo que se puede cancelar de una clave, por mes (del más antiguo al más reciente) y orden de ministración.</summary>
        public List<SaldoCancelableDto> Saldos(string clave, int ejercicio)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                return SaldosDe(db, null, (clave ?? "").Trim().ToUpperInvariant(), ejercicio, null);
        }

        private static List<SaldoCancelableDto> SaldosDe(SqlConnection db, SqlTransaction tx, string clave, int ejercicio, int? excluirCancelacion)
        {
            // Ministrado = lo registrado de la orden a la clave en el mes; Cancelado = lo ya cancelado (de cualquier forma).
            // Si se revisa una cancelación ya aplicada, se le devuelve lo suyo para no contarlo dos veces.
            return db.Query<SaldoCancelableDto>(@"
                SELECT CAST(c.Mes AS INT) AS Mes, m.Folio, m.Id AS MinistracionId,
                       STUFF((SELECT DISTINCT N', ' + ISNULL(x.NumOficio, N'') FROM dbo.ministracion_clave x
                              WHERE x.MinistracionId = m.Id AND x.PresupuestoCalendarizadoId = c.PresupuestoCalendarizadoId AND x.Mes = c.Mes
                              FOR XML PATH(''), TYPE).value('.', 'NVARCHAR(MAX)'), 1, 2, N'') AS NumOficio,
                       SUM(c.Importe) AS Ministrado,
                       SUM(c.Cancelado) - ISNULL(SUM(ap.Propio), 0) AS Cancelado
                FROM dbo.ministracion_clave c
                JOIN dbo.ministracion m ON m.Id = c.MinistracionId
                JOIN dbo.presupuestocalendarizado p ON p.Id = c.PresupuestoCalendarizadoId
                OUTER APPLY (SELECT SUM(a.Importe) AS Propio FROM dbo.cancelacion_ministracion_aplic a
                             JOIN dbo.cancelacion_ministracion_det d ON d.Id = a.DetalleId
                             WHERE a.MinistracionClaveId = c.Id AND a.Revertido = 0 AND d.CancelacionId = @excluir) ap
                WHERE p.ClavePresupuestal = @clave AND m.Ejercicio = @ejercicio AND m.EstatusId IN (2, 3)
                GROUP BY c.Mes, m.Folio, m.Id, c.PresupuestoCalendarizadoId
                ORDER BY c.Mes, m.Folio", new { clave, ejercicio, excluir = excluirCancelacion ?? -1 }, tx).ToList();
        }

        private static CancelacionDto Leer(SqlConnection db, SqlTransaction tx, int id)
        {
            var c = db.QuerySingleOrDefault<CancelacionDto>(@"
                SELECT c.Id, c.Ejercicio, c.NumDocumento, c.Fecha, c.Importe, c.Concepto, c.EstatusId, c.Origen,
                       CAST(CASE WHEN ISNULL(c.ArchivoPdf, N'') <> N'' THEN 1 ELSE 0 END AS BIT) AS TienePdf,
                       c.FechaTramite, c.FechaRegistro, c.FechaCancelacion, c.MotivoCancelacion,
                       a.Id AS AdecuacionId, a.NumSolicitud AS AdecuacionSolicitud, t.Clave AS AdecuacionTipo, a.Estatus AS AdecuacionEstatus
                FROM dbo.cancelacion_ministracion c
                OUTER APPLY (SELECT TOP 1 x.Id, x.NumSolicitud, x.TipoId, x.Estatus FROM dbo.adecuaciones x
                             WHERE x.CancelacionId = c.Id AND x.EstatusId <> 4 ORDER BY x.Id DESC) a
                LEFT JOIN dbo.cat_adecuacion_tipo t ON t.Id = a.TipoId
                WHERE c.Id = @id", new { id }, tx);
            if (c == null) return null;
            c.Renglones = db.Query<CancelacionRenglonDto>(@"
                SELECT Id, Renglon, ClavePresupuestal AS Clave, PresupuestoCalendarizadoId, CAST(Mes AS INT) AS Mes, Folio, MinistracionId, Importe, SaldoMesDocumento
                FROM dbo.cancelacion_ministracion_det WHERE CancelacionId = @id ORDER BY Renglon, Id", new { id }, tx).ToList();
            return c;
        }

        // ------------------------------------------------------------------ Validación

        /// <summary>
        /// Revisa cada renglón contra su orden de ministración y su mes: que la clave exista, que la orden esté registrada y le haya
        /// ministrado a la clave en ese mes, y que el importe no pase del saldo cancelable. El total debe ser igual al ABONO.
        /// </summary>
        private static void Validar(SqlConnection db, SqlTransaction tx, CancelacionDto c, bool bloquear)
        {
            c.Errores.Clear(); c.Avisos.Clear();
            if (string.IsNullOrWhiteSpace(c.NumDocumento)) c.Errores.Add("Capture el número de documento de la cancelación.");
            if (c.Renglones.Count == 0) c.Errores.Add("La cancelación no tiene renglones.");
            if (c.Importe <= 0) c.Errores.Add("Capture el importe total (ABONO) de la cancelación.");
            else if (c.Importe != c.SumaRenglones)
                c.Errores.Add(string.Format(Mx, "El ABONO es {0:C2} y los renglones suman {1:C2}.", c.Importe, c.SumaRenglones));

            // Lo que piden los renglones de esta cancelación por (clave, mes, folio), para revisar el saldo junto
            var pedido = new Dictionary<string, decimal>();
            var saldos = new Dictionary<string, List<SaldoCancelableDto>>();
            foreach (var r in c.Renglones)
            {
                r.Errores.Clear();
                r.Clave = (r.Clave ?? "").Trim().ToUpperInvariant().Replace(" ", "");
                r.Folio = (r.Folio ?? "").Trim().ToUpperInvariant();
                if (r.Importe <= 0) r.Errores.Add("El importe debe ser mayor a cero.");
                if (r.Mes < 1 || r.Mes > 12) r.Errores.Add("El mes no es válido.");
                var p = db.QuerySingleOrDefault<dynamic>("SELECT Id FROM dbo.presupuestocalendarizado" + (bloquear ? " WITH (UPDLOCK)" : "") +
                                                         " WHERE ClavePresupuestal = @c AND (Ejercicio = @e OR Ejercicio IS NULL)", new { c = r.Clave, e = c.Ejercicio }, tx);
                r.PresupuestoCalendarizadoId = p == null ? (int?)null : (int)p.Id;
                if (p == null) { r.Errores.Add("La clave no existe en el presupuesto " + c.Ejercicio + "."); continue; }
                var fm = System.Text.RegularExpressions.Regex.Match(r.Folio, @"^(\d{4})(\d{2})-[A-Z]{2}\d+$");
                if (!fm.Success) r.Errores.Add("El folio de la ministración no es válido (ej. 202603-MM00859).");
                else if (int.Parse(fm.Groups[2].Value) != r.Mes)
                    c.Avisos.Add(string.Format("Renglón {0}: el folio {1} es de {2} y el renglón dice {3}; se usa el mes del renglón.",
                        r.Renglon, r.Folio, NombreMes[int.Parse(fm.Groups[2].Value)], NombreMes[r.Mes]));

                List<SaldoCancelableDto> s;
                if (!saldos.TryGetValue(r.Clave, out s)) saldos[r.Clave] = s = SaldosDe(db, tx, r.Clave, c.Ejercicio, c.Id > 0 && c.EstatusId >= EstatusCancelacion.Tramite ? c.Id : (int?)null);
                var x = s.FirstOrDefault(z => z.Folio == r.Folio && z.Mes == r.Mes);
                if (x == null)
                {
                    var otros = s.Where(z => z.Folio == r.Folio).Select(z => NombreMes[z.Mes]).ToList();
                    r.Errores.Add(otros.Count > 0
                        ? "La ministración " + r.Folio + " le dio a esta clave en " + string.Join(", ", otros) + ", no en " + NombreMes[r.Mes] + "."
                        : "La ministración " + r.Folio + " no está registrada para esta clave en " + c.Ejercicio + ".");
                    continue;
                }
                r.MinistracionId = x.MinistracionId;
                r.Ministrado = x.Ministrado - x.Cancelado;
                r.Cancelable = x.Cancelable;
                string k = r.Clave + "|" + r.Mes + "|" + r.Folio;
                decimal antes; pedido.TryGetValue(k, out antes);
                pedido[k] = antes + r.Importe;
                if (pedido[k] > x.Cancelable)
                    r.Errores.Add(string.Format(Mx, "Pide cancelar {0:C2} y el saldo cancelable de {1} en {2} es {3:C2} (ministrado {4:C2} − cancelado {5:C2}).",
                        pedido[k], r.Folio, NombreMes[r.Mes], x.Cancelable, x.Ministrado, x.Cancelado));
                r.SaldoMesSistema = MinistradoMes(db, tx, r.PresupuestoCalendarizadoId.Value, r.Mes, c.Ejercicio) -
                                    (c.EstatusId >= EstatusCancelacion.Tramite && c.EstatusId != EstatusCancelacion.Cancelada ? 0 : r.Importe);
                if (r.SaldoMesDocumento.HasValue && r.SaldoMesDocumento.Value != r.SaldoMesSistema)
                    c.Avisos.Add(string.Format(Mx, "Renglón {0}: el documento dice saldo del mes {1:C2} y en el sistema queda {2:C2}.", r.Renglon, r.SaldoMesDocumento.Value, r.SaldoMesSistema));
            }
            foreach (var r in c.Renglones.Where(r => r.Errores.Count > 0))
                foreach (var e in r.Errores) c.Errores.Add("Renglón " + r.Renglon + ": " + e);

            // Regla 1: se cancela del mes más antiguo al más reciente (aviso si queda saldo en un mes anterior de la misma clave)
            foreach (var g in c.Renglones.Where(r => r.Errores.Count == 0).GroupBy(r => r.Clave))
            {
                int minimo = g.Min(r => r.Mes);
                List<SaldoCancelableDto> s;
                if (!saldos.TryGetValue(g.Key, out s)) continue;
                var antes = s.Where(z => z.Mes < minimo && z.Cancelable > 0).Select(z => NombreMes[z.Mes]).Distinct().ToList();
                if (antes.Count > 0)
                    c.Avisos.Add("La clave " + g.Key + " todavía tiene saldo ministrado en " + string.Join(", ", antes) + " (meses anteriores al que se cancela).");
            }
            if (c.Id > 0 && c.NumDocumento != null &&
                db.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.cancelacion_ministracion WHERE Ejercicio = @e AND NumDocumento = @n AND Id <> @id",
                                      new { e = c.Ejercicio, n = c.NumDocumento, id = c.Id }, tx) > 0)
                c.Errores.Add("El documento " + c.NumDocumento + " ya está capturado.");
        }

        /// <summary>Lo ministrado neto a la clave en el mes (todas las órdenes).</summary>
        private static decimal MinistradoMes(SqlConnection db, SqlTransaction tx, int pid, int mes, int ejercicio)
        {
            return db.ExecuteScalar<decimal?>("SELECT SUM(Ministrado) FROM dbo.vw_ministrado_clave_mes WHERE PresupuestoCalendarizadoId = @pid AND Mes = @mes AND Ejercicio = @ejercicio",
                                              new { pid, mes, ejercicio }, tx) ?? 0m;
        }

        /// <summary>Revisa sin guardar (para la pantalla).</summary>
        public CancelacionDto Revisar(CancelacionDto c)
        {
            Normalizar(c);
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                Validar(db, null, c, false);
                return c;
            }
        }

        private static void Normalizar(CancelacionDto c)
        {
            if (c == null) throw new ArgumentException("No se recibieron datos.");
            c.NumDocumento = string.IsNullOrWhiteSpace(c.NumDocumento) ? null : c.NumDocumento.Trim().ToUpperInvariant();
            if (c.Ejercicio <= 0) c.Ejercicio = c.Fecha.HasValue ? c.Fecha.Value.Year : DateTime.Today.Year;
            int i = 1;
            foreach (var r in c.Renglones) { if (r.Renglon <= 0) r.Renglon = i; i++; }
        }

        // ------------------------------------------------------------------ Guardar y estatus

        /// <summary>Guarda en formulación (nueva o modificada). Se puede guardar con errores; no se envía a trámite así.</summary>
        public CancelacionDto Guardar(CancelacionDto c, int? usuarioId, string archivoPdf)
        {
            Normalizar(c);
            if (string.IsNullOrWhiteSpace(c.NumDocumento)) throw new ArgumentException("Capture el número de documento de la cancelación.");
            if (c.Fecha.HasValue && c.Fecha.Value.Year != c.Ejercicio) throw new ArgumentException("La fecha del documento no corresponde al ejercicio " + c.Ejercicio + ".");
            return EnTransaccion((db, tx) =>
            {
                if (db.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.cancelacion_ministracion WITH (UPDLOCK, HOLDLOCK) WHERE Ejercicio = @e AND NumDocumento = @n AND Id <> @id",
                                          new { e = c.Ejercicio, n = c.NumDocumento, id = c.Id }, tx) > 0)
                    throw new ArgumentException("El documento " + c.NumDocumento + " ya está capturado.");
                if (c.Id > 0)
                {
                    int? est = db.ExecuteScalar<int?>("SELECT EstatusId FROM dbo.cancelacion_ministracion WITH (UPDLOCK) WHERE Id = @id", new { id = c.Id }, tx);
                    if (!est.HasValue) throw new ArgumentException("La cancelación no existe.");
                    if (est != EstatusCancelacion.Formulacion) throw new ArgumentException("Solo se modifica una cancelación en formulación.");
                    db.Execute(@"UPDATE dbo.cancelacion_ministracion SET NumDocumento = @NumDocumento, Fecha = @Fecha, Importe = @Importe, Concepto = @Concepto,
                                        ArchivoPdf = ISNULL(@archivoPdf, ArchivoPdf), FechaModificacion = SYSDATETIME() WHERE Id = @Id;
                                 DELETE FROM dbo.cancelacion_ministracion_det WHERE CancelacionId = @Id;",
                               new { c.Id, c.NumDocumento, c.Fecha, c.Importe, c.Concepto, archivoPdf }, tx);
                }
                else
                {
                    c.Id = db.QuerySingle<int>(@"
                        INSERT INTO dbo.cancelacion_ministracion (Ejercicio, NumDocumento, Fecha, Importe, Concepto, EstatusId, Origen, ArchivoPdf, UsuarioId)
                        VALUES (@Ejercicio, @NumDocumento, @Fecha, @Importe, @Concepto, 1, @origen, @archivoPdf, @usuarioId);
                        SELECT CAST(SCOPE_IDENTITY() AS INT);",
                        new { c.Ejercicio, c.NumDocumento, c.Fecha, c.Importe, c.Concepto, origen = c.Origen == "PDF" ? "PDF" : "MANUAL", archivoPdf, usuarioId }, tx);
                }
                c.EstatusId = EstatusCancelacion.Formulacion;
                Validar(db, tx, c, false);
                foreach (var r in c.Renglones)
                    r.Id = db.QuerySingle<int>(@"
                        INSERT INTO dbo.cancelacion_ministracion_det (CancelacionId, Renglon, PresupuestoCalendarizadoId, ClavePresupuestal, Mes, Folio, MinistracionId, Importe, SaldoMesDocumento)
                        VALUES (@cid, @Renglon, @PresupuestoCalendarizadoId, @Clave, @Mes, @Folio, @MinistracionId, @Importe, @SaldoMesDocumento);
                        SELECT CAST(SCOPE_IDENTITY() AS INT);",
                        new { cid = c.Id, r.Renglon, r.PresupuestoCalendarizadoId, r.Clave, Mes = (byte)Math.Max(1, Math.Min(12, r.Mes)), r.Folio, r.MinistracionId,
                              Importe = r.Importe <= 0 ? 0.01m : r.Importe, r.SaldoMesDocumento }, tx);
                return c;
            });
        }

        public CancelacionDto EnviarATramite(int id, int? usuarioId)
        {
            return EnTransaccion((db, tx) => { TramiteEn(db, tx, id); return Leer(db, tx, id); });
        }

        /// <summary>Registra (si está en formulación, primero la envía a trámite en la misma transacción).</summary>
        public CancelacionDto Registrar(int id, int? usuarioId)
        {
            return EnTransaccion((db, tx) =>
            {
                int est = EstatusDe(db, tx, id);
                if (est == EstatusCancelacion.Formulacion) { TramiteEn(db, tx, id); est = EstatusCancelacion.Tramite; }
                if (est != EstatusCancelacion.Tramite) throw new ArgumentException("Solo una cancelación en formulación o en trámite se puede registrar.");
                db.Execute("UPDATE dbo.cancelacion_ministracion SET EstatusId = 3, FechaRegistro = SYSDATETIME() WHERE Id = @id", new { id }, tx);
                return Leer(db, tx, id);
            });
        }

        /// <summary>
        /// A trámite: valida con bloqueo y aplica. Por renglón: sube el Cancelado de los renglones de la ministración (clave, mes, folio)
        /// — del último oficio al primero — y le quita el importe al calendario de ese mes como disminución de la clave.
        /// </summary>
        private static void TramiteEn(SqlConnection db, SqlTransaction tx, int id)
        {
            if (EstatusDe(db, tx, id) != EstatusCancelacion.Formulacion) throw new ArgumentException("Solo una cancelación en formulación se envía a trámite.");
            var c = Leer(db, tx, id);
            Validar(db, tx, c, true);
            if (!c.Valida) throw new ArgumentException("No se puede enviar a trámite:\n- " + string.Join("\n- ", c.Errores));
            var claves = new HashSet<int>();
            foreach (var r in c.Renglones)
            {
                decimal resto = r.Importe;
                var filas = db.Query<dynamic>(@"
                    SELECT c.Id, c.Importe - c.Cancelado AS Queda FROM dbo.ministracion_clave c WITH (UPDLOCK)
                    WHERE c.MinistracionId = @mid AND c.PresupuestoCalendarizadoId = @pid AND c.Mes = @mes AND c.Importe - c.Cancelado > 0
                    ORDER BY c.Id DESC", new { mid = r.MinistracionId, pid = r.PresupuestoCalendarizadoId, mes = r.Mes }, tx).ToList();
                foreach (var f in filas)
                {
                    if (resto <= 0) break;
                    decimal toma = Math.Min(resto, (decimal)f.Queda);
                    db.Execute(@"UPDATE dbo.ministracion_clave SET Cancelado = Cancelado + @toma WHERE Id = @fid;
                                 INSERT INTO dbo.cancelacion_ministracion_aplic (DetalleId, MinistracionClaveId, Importe) VALUES (@det, @fid, @toma);",
                               new { toma, fid = (int)f.Id, det = r.Id }, tx);
                    resto -= toma;
                }
                if (resto > 0) throw new ArgumentException(string.Format(Mx, "Renglón {0}: a la ministración {1} le faltan {2:C2} por cancelar.", r.Renglon, r.Folio, resto));
                MoverMes(db, tx, r.PresupuestoCalendarizadoId.Value, r.Mes, -r.Importe);
                claves.Add(r.PresupuestoCalendarizadoId.Value);
            }
            MinistracionMotorService.SincronizarMinistrado(db, tx, claves);
            db.Execute("UPDATE dbo.cancelacion_ministracion SET EstatusId = 2, FechaTramite = SYSDATETIME() WHERE Id = @id", new { id }, tx);
        }

        /// <summary>Suma (o resta) al mes de la clave, al liberado y a las disminuciones (con signo contrario).</summary>
        private static void MoverMes(SqlConnection db, SqlTransaction tx, int pid, int mes, decimal delta)
        {
            string col = Col[mes];
            db.Execute("UPDATE dbo.presupuestocalendarizado SET " + col + " = ISNULL(" + col + ", 0) + @delta, Liberado = ISNULL(Liberado, 0) + @delta, " +
                       "Disminuciones = ISNULL(Disminuciones, 0) - @delta WHERE Id = @pid", new { pid, delta }, tx);
        }

        /// <summary>
        /// Cancela la cancelación. En formulación solo cambia el estatus. En trámite o registrada devuelve lo aplicado
        /// (cancelado de la ministración y calendario del mes). No se puede si una adecuación ya usa su recurso.
        /// Una registrada solo la cancela el Administrador.
        /// </summary>
        public CancelacionDto Cancelar(int id, string motivo, bool esAdmin, int? usuarioId)
        {
            if (string.IsNullOrWhiteSpace(motivo)) throw new ArgumentException("Capture el motivo.");
            return EnTransaccion((db, tx) =>
            {
                int est = EstatusDe(db, tx, id);
                if (est == EstatusCancelacion.Cancelada) throw new ArgumentException("La cancelación ya está cancelada.");
                if (est == EstatusCancelacion.Registrada && !esAdmin) throw new ArgumentException("Una cancelación registrada solo la cancela el Administrador.");
                var adec = db.QuerySingleOrDefault<dynamic>("SELECT TOP 1 NumSolicitud, Estatus FROM dbo.adecuaciones WHERE CancelacionId = @id AND EstatusId <> 4", new { id }, tx);
                if (adec != null)
                    throw new ArgumentException("La adecuación " + adec.NumSolicitud + " (" + adec.Estatus + ") usa el recurso de esta cancelación: primero cancele o anule esa adecuación.");
                if (est != EstatusCancelacion.Formulacion)
                {
                    var claves = new HashSet<int>();
                    foreach (var a in db.Query<dynamic>(@"
                        SELECT a.Id, a.MinistracionClaveId, a.Importe FROM dbo.cancelacion_ministracion_aplic a
                        JOIN dbo.cancelacion_ministracion_det d ON d.Id = a.DetalleId WHERE d.CancelacionId = @id AND a.Revertido = 0", new { id }, tx))
                        db.Execute(@"UPDATE dbo.ministracion_clave SET Cancelado = Cancelado - @imp WHERE Id = @mc;
                                     UPDATE dbo.cancelacion_ministracion_aplic SET Revertido = 1, FechaReversion = SYSDATETIME() WHERE Id = @aid;",
                                   new { imp = (decimal)a.Importe, mc = (int)a.MinistracionClaveId, aid = (int)a.Id }, tx);
                    foreach (var r in db.Query<dynamic>("SELECT PresupuestoCalendarizadoId AS Pid, CAST(Mes AS INT) AS Mes, Importe FROM dbo.cancelacion_ministracion_det WHERE CancelacionId = @id", new { id }, tx))
                    {
                        MoverMes(db, tx, (int)r.Pid, (int)r.Mes, (decimal)r.Importe);
                        claves.Add((int)r.Pid);
                    }
                    MinistracionMotorService.SincronizarMinistrado(db, tx, claves);
                }
                db.Execute("UPDATE dbo.cancelacion_ministracion SET EstatusId = 4, FechaCancelacion = SYSDATETIME(), MotivoCancelacion = @motivo WHERE Id = @id",
                           new { id, motivo = motivo.Trim() }, tx);
                return Leer(db, tx, id);
            });
        }

        public void GuardarPdf(int id, string ruta)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                db.Execute("UPDATE dbo.cancelacion_ministracion SET ArchivoPdf = @ruta WHERE Id = @id", new { id, ruta });
        }

        public Tuple<int, string, string> DatosPdf(int id)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                var x = db.QuerySingleOrDefault<dynamic>("SELECT Ejercicio, NumDocumento, ArchivoPdf FROM dbo.cancelacion_ministracion WHERE Id = @id", new { id });
                if (x == null) throw new ArgumentException("La cancelación no existe.");
                return Tuple.Create((int)x.Ejercicio, (string)x.NumDocumento, (string)x.ArchivoPdf);
            }
        }

        private static int EstatusDe(SqlConnection db, SqlTransaction tx, int id)
        {
            int? e = db.ExecuteScalar<int?>("SELECT EstatusId FROM dbo.cancelacion_ministracion WITH (UPDLOCK) WHERE Id = @id", new { id }, tx);
            if (!e.HasValue) throw new ArgumentException("La cancelación no existe.");
            return e.Value;
        }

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
}
