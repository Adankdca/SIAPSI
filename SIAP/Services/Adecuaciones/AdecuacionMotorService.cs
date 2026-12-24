using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using Dapper;
using SIAP.Models;
using SIAP.Repositories;

namespace SIAP.Services.Adecuaciones
{
    /// <summary>
    /// Motor de adecuaciones: guarda, envía a trámite, registra y cancela, y aplica los efectos a las claves.
    ///   · En formulación: solo se captura; no toca las claves.
    ///   · En trámite: lo que SALE de cada clave se aplica (queda apartado); lo que ENTRA queda pendiente.
    ///   · Registrada: se aplica lo que entra. Ya no hay vuelta atrás (se revierte con otra adecuación).
    ///   · Cancelada (solo desde formulación o trámite): se devuelve lo apartado y se descarta lo pendiente.
    /// Cada aplicación queda en presupuesto_afectaciones, que es el kardex de la clave.
    /// </summary>
    public class AdecuacionMotorService
    {
        /// <summary>
        /// Regla de saldo (web.config, appSettings "Adecuaciones:SaldoAcumulado"; si no está, true):
        /// true = lo no ministrado de meses anteriores se suma al mes, como en SIAHE. Un mes puede quedar en negativo
        /// si se cubrió con meses anteriores; lo que no puede quedar negativo es el acumulado.
        /// false = cada mes por separado; ningún mes puede quedar negativo.
        /// </summary>
        static AdecuacionMotorService()
        {
            var v = System.Configuration.ConfigurationManager.AppSettings["Adecuaciones:SaldoAcumulado"];
            AdecuacionCalculo.SaldoAcumulado = string.IsNullOrWhiteSpace(v) || !v.Trim().Equals("false", StringComparison.OrdinalIgnoreCase);
        }

        private readonly EstructuraClaveRepository _estructuraRepo = new EstructuraClaveRepository();
        private readonly PresupuestoConsultaService _presupuesto = new PresupuestoConsultaService();

        private static readonly string[] Col =
            { "PorLiberar", "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre" };
        private static readonly string ColsSql = string.Join(", ", Col);

        // ------------------------------------------------------------------ Oficios

        public List<OficioAdecuacionDto> ListarOficios(int ejercicio)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                return db.Query<OficioAdecuacionDto>(@"
                    SELECT o.Id, o.Ejercicio, o.NumOficio, o.Fecha, o.Asunto, o.OficioSolicitud, o.MontoAutorizado, o.Observaciones, o.ArchivoCaratula,
                           (SELECT COUNT(*) FROM dbo.adecuaciones a WHERE a.OficioId = o.Id AND a.EstatusId <> 4) AS Adecuaciones,
                           ISNULL((SELECT SUM(a.MontoTotal) FROM dbo.adecuaciones a WHERE a.OficioId = o.Id AND a.EstatusId <> 4), 0) AS MontoAdecuaciones
                    FROM dbo.oficios_adecuacion o WHERE o.Ejercicio = @ejercicio
                    ORDER BY o.Fecha DESC, o.Id DESC", new { ejercicio }).ToList();
        }

        public int GuardarOficio(OficioAdecuacionDto o, int? usuarioId)
        {
            if (o == null || string.IsNullOrWhiteSpace(o.NumOficio)) throw new ArgumentException("Capture el número de oficio.");
            if (o.Ejercicio <= 0) throw new ArgumentException("Indique el ejercicio.");
            o.NumOficio = o.NumOficio.Trim().ToUpperInvariant();
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                int repetido = db.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.oficios_adecuacion WHERE Ejercicio = @Ejercicio AND NumOficio = @NumOficio AND Id <> @Id", o);
                if (repetido > 0) throw new ArgumentException("El oficio " + o.NumOficio + " ya está capturado en " + o.Ejercicio + ".");
                if (o.Id == 0)
                    return db.QuerySingle<int>(@"
                        INSERT INTO dbo.oficios_adecuacion (Ejercicio, NumOficio, Fecha, Asunto, OficioSolicitud, MontoAutorizado, Observaciones, ArchivoCaratula, UsuarioId)
                        VALUES (@Ejercicio, @NumOficio, @Fecha, @Asunto, @OficioSolicitud, @MontoAutorizado, @Observaciones, @ArchivoCaratula, @usuarioId);
                        SELECT CAST(SCOPE_IDENTITY() AS INT);",
                        new { o.Ejercicio, o.NumOficio, o.Fecha, o.Asunto, o.OficioSolicitud, o.MontoAutorizado, o.Observaciones, o.ArchivoCaratula, usuarioId });
                db.Execute(@"
                    UPDATE dbo.oficios_adecuacion SET NumOficio = @NumOficio, Fecha = @Fecha, Asunto = @Asunto, OficioSolicitud = @OficioSolicitud,
                           MontoAutorizado = @MontoAutorizado, Observaciones = @Observaciones, ArchivoCaratula = ISNULL(@ArchivoCaratula, ArchivoCaratula)
                    WHERE Id = @Id;
                    UPDATE dbo.adecuaciones SET NumOficio = @NumOficio WHERE OficioId = @Id;", o);
                return o.Id;
            }
        }

        // ------------------------------------------------------------------ Validar y guardar

        /// <summary>Valida sin guardar (para el contador "cuánto falta" y la revisión del PDF).</summary>
        public ResultadoCalculo Validar(AdecuacionGuardarDto dto)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                var r = ValidarEn(db, null, dto, false);
                if (!string.IsNullOrWhiteSpace(dto.NumSolicitud))
                {
                    // Una adecuación cancelada libera su número: se puede volver a capturar con el mismo número de solicitud
                    string rep = SolicitudOcupada(db, null, dto.Ejercicio, dto.NumSolicitud.Trim().ToUpperInvariant(), dto.Id);
                    if (rep != null) r.Errores.Insert(0, new Observacion { Mensaje = rep });
                }
                return r;
            }
        }

        /// <summary>
        /// Guarda la adecuación en formulación. Si viene de la importación con EstatusDestino 2 o 3,
        /// en la misma transacción la envía a trámite o la registra (si algo falla no se guarda nada).
        /// </summary>
        public ResultadoAdecuacion Guardar(AdecuacionGuardarDto dto, int? usuarioId)
        {
            if (dto == null) throw new ArgumentException("No se recibieron datos.");
            dto.TipoClave = (dto.TipoClave ?? "").Trim().ToUpperInvariant();
            dto.NumSolicitud = string.IsNullOrWhiteSpace(dto.NumSolicitud) ? null : dto.NumSolicitud.Trim().ToUpperInvariant();
            if (dto.Ejercicio <= 0) dto.Ejercicio = dto.Fecha.Year;
            if (dto.Fecha == DateTime.MinValue) throw new ArgumentException("Capture la fecha de la adecuación.");
            if (dto.Fecha.Year != dto.Ejercicio) throw new ArgumentException("La fecha de la adecuación no corresponde al ejercicio " + dto.Ejercicio + ".");
            if (dto.NumSolicitud != null)
            {
                var ms = System.Text.RegularExpressions.Regex.Match(dto.NumSolicitud, @"^\d{8}([A-Z]{2})\d+$");
                if (ms.Success && ms.Groups[1].Value != dto.TipoClave)
                    throw new ArgumentException("La solicitud " + dto.NumSolicitud + " es de tipo " + ms.Groups[1].Value + " y la adecuación se captura como " + dto.TipoClave + ".");
            }
            if (dto.EstatusDestino.HasValue && dto.EstatusDestino != EstatusAdecuacion.Tramite && dto.EstatusDestino != EstatusAdecuacion.Registrada)
                throw new ArgumentException("El estatus de destino solo puede ser En trámite o Registrada.");
            int i = 1;
            foreach (var m in dto.Movimientos)
            {
                m.Clave = (m.Clave ?? "").Trim().ToUpperInvariant();
                if (m.Secuencia <= 0) m.Secuencia = i;
                i++;
            }

            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                using (var tx = db.BeginTransaction())
                {
                    try
                    {
                        int tipoId = db.ExecuteScalar<int?>("SELECT Id FROM dbo.cat_adecuacion_tipo WHERE Clave = @c AND Activo = 1", new { c = dto.TipoClave }, tx)
                                     ?? throw new ArgumentException("El tipo de adecuación '" + dto.TipoClave + "' no existe o no está activo.");
                        string numOficio = null;
                        // Oficio por número (importación con relación de oficios): se busca o se da de alta
                        if (!dto.OficioId.HasValue && !string.IsNullOrWhiteSpace(dto.NumOficio))
                            dto.OficioId = OficioPorNumero(db, tx, dto.Ejercicio, dto.NumOficio, dto.FechaOficio, usuarioId);
                        if (dto.OficioId.HasValue)
                        {
                            numOficio = db.ExecuteScalar<string>("SELECT NumOficio FROM dbo.oficios_adecuacion WHERE Id = @id AND Ejercicio = @e",
                                new { id = dto.OficioId, e = dto.Ejercicio }, tx);
                            if (numOficio == null) throw new ArgumentException("El oficio seleccionado no existe en el ejercicio " + dto.Ejercicio + ".");
                        }
                        ResolverCancelacion(db, tx, dto);
                        if (dto.NumSolicitud != null)
                        {
                            string rep = SolicitudOcupada(db, tx, dto.Ejercicio, dto.NumSolicitud, dto.Id);
                            if (rep != null) throw new ArgumentException(rep);
                        }

                        if (dto.Id > 0)
                        {
                            var actual = db.QuerySingleOrDefault<dynamic>("SELECT EstatusId, TipoId FROM dbo.adecuaciones WITH (UPDLOCK) WHERE Id = @Id", dto, tx);
                            if (actual == null) throw new ArgumentException("La adecuación no existe.");
                            if ((int)actual.EstatusId != EstatusAdecuacion.Formulacion) throw new ArgumentException("Solo se puede modificar una adecuación en formulación.");
                            if (actual.TipoId != null && (int)actual.TipoId != tipoId) throw new ArgumentException("El tipo de adecuación ya no se puede cambiar.");
                            db.Execute(@"
                                UPDATE dbo.adecuaciones SET OficioId = @OficioId, NumOficio = ISNULL(@numOficio, N''), NumSolicitud = @NumSolicitud, FechaSolicitud = @Fecha,
                                       MontoTotal = @Total, Concepto = @Concepto, Asunto = LEFT(@Concepto, 255), FechaModificacion = SYSDATETIME(), CancelacionId = @CancelacionId
                                WHERE Id = @Id;
                                DELETE FROM dbo.adecuacionmovimientos WHERE AdecuacionId = @Id;",
                                new { dto.Id, dto.OficioId, numOficio, dto.NumSolicitud, dto.Fecha, dto.Total, dto.Concepto, dto.CancelacionId }, tx);
                        }
                        else
                        {
                            dto.Id = db.QuerySingle<int>(@"
                                INSERT INTO dbo.adecuaciones (NumOficio, NumSolicitud, Asunto, TipoAdecuacion, FechaSolicitud, MontoTotal, Estatus,
                                                              OficioId, Ejercicio, TipoId, EstatusId, Origen, Concepto, ArchivoPdf, UsuarioId, CancelacionId)
                                VALUES (ISNULL(@numOficio, N''), @NumSolicitud, LEFT(@Concepto, 255), @TipoClave, @Fecha, @Total, N'EN FORMULACION',
                                        @OficioId, @Ejercicio, @tipoId, 1, @origen, @Concepto, @ArchivoPdf, @usuarioId, @CancelacionId);
                                SELECT CAST(SCOPE_IDENTITY() AS INT);",
                                new { numOficio, dto.NumSolicitud, dto.Concepto, dto.TipoClave, dto.Fecha, dto.Total, dto.OficioId, dto.Ejercicio, tipoId,
                                      origen = string.IsNullOrWhiteSpace(dto.Origen) ? "MANUAL" : dto.Origen.ToUpperInvariant(), dto.ArchivoPdf, usuarioId, dto.CancelacionId }, tx);
                        }

                        // Valida estructura (los saldos se revisan al pasar a trámite) y guarda los movimientos
                        var validacion = ValidarEn(db, tx, dto, false);
                        GuardarMovimientos(db, tx, dto);
                        GuardarProrrateo(db, tx, dto, validacion);

                        var res = new ResultadoAdecuacion { Id = dto.Id, EstatusId = EstatusAdecuacion.Formulacion, Validacion = validacion };
                        if (dto.EstatusDestino.HasValue)
                        {
                            var r2 = EnviarATramiteEn(db, tx, dto.Id, usuarioId, res.ClavesNuevas);
                            res.Validacion = r2;
                            res.EstatusId = EstatusAdecuacion.Tramite;
                            if (dto.EstatusDestino == EstatusAdecuacion.Registrada)
                            {
                                RegistrarEn(db, tx, dto.Id, usuarioId);
                                res.EstatusId = EstatusAdecuacion.Registrada;
                            }
                        }
                        tx.Commit();
                        return res;
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
        }

        /// <summary>Busca el oficio de autorización por número en el ejercicio; si no existe lo da de alta. Completa la fecha si no tenía.</summary>
        private static int OficioPorNumero(SqlConnection db, SqlTransaction tx, int ejercicio, string numOficio, DateTime? fecha, int? usuarioId)
        {
            string num = numOficio.Trim().ToUpperInvariant();
            int? id = db.ExecuteScalar<int?>("SELECT Id FROM dbo.oficios_adecuacion WITH (UPDLOCK, HOLDLOCK) WHERE Ejercicio = @ejercicio AND NumOficio = @num",
                new { ejercicio, num }, tx);
            if (!id.HasValue)
                return db.QuerySingle<int>(@"
                    INSERT INTO dbo.oficios_adecuacion (Ejercicio, NumOficio, Fecha, Observaciones, UsuarioId)
                    VALUES (@ejercicio, @num, @fecha, N'Alta automática al capturar o importar adecuaciones', @usuarioId);
                    SELECT CAST(SCOPE_IDENTITY() AS INT);", new { ejercicio, num, fecha, usuarioId }, tx);
            if (fecha.HasValue)
                db.Execute("UPDATE dbo.oficios_adecuacion SET Fecha = @fecha WHERE Id = @id AND Fecha IS NULL", new { id, fecha }, tx);
            return id.Value;
        }

        /// <summary>
        /// Asigna, cambia o quita el oficio de autorización de una adecuación en cualquier estatus: es un dato
        /// administrativo y no mueve el presupuesto. Número vacío = sin oficio.
        /// </summary>
        public string AsignarOficio(int id, string numOficio, DateTime? fechaOficio, int? usuarioId)
        {
            return EnTransaccion((db, tx) =>
            {
                var a = db.QuerySingleOrDefault("SELECT ISNULL(Ejercicio, YEAR(FechaSolicitud)) AS Ejercicio FROM dbo.adecuaciones WITH (UPDLOCK) WHERE Id = @id", new { id }, tx);
                if (a == null) throw new ArgumentException("La adecuación no existe.");
                int? oficioId = string.IsNullOrWhiteSpace(numOficio) ? (int?)null : OficioPorNumero(db, tx, (int)a.Ejercicio, numOficio, fechaOficio, usuarioId);
                string num = oficioId.HasValue ? numOficio.Trim().ToUpperInvariant() : "";
                db.Execute("UPDATE dbo.adecuaciones SET OficioId = @oficioId, NumOficio = @num, FechaModificacion = SYSDATETIME() WHERE Id = @id",
                    new { id, oficioId, num }, tx);
                return num;
            });
        }

        /// <summary>
        /// Null si el número de solicitud está libre en el ejercicio; si no, el mensaje. Las adecuaciones canceladas no lo ocupan:
        /// la adecuación correcta se puede capturar con el mismo número de la que se canceló.
        /// </summary>
        private static string SolicitudOcupada(SqlConnection db, SqlTransaction tx, int ejercicio, string numSolicitud, int id)
        {
            var otra = db.QueryFirstOrDefault(@"
                SELECT TOP 1 a.Id, CAST(a.EstatusId AS INT) AS EstatusId FROM dbo.adecuaciones a" + (tx != null ? " WITH (UPDLOCK, HOLDLOCK)" : "") + @"
                WHERE ISNULL(a.Ejercicio, YEAR(a.FechaSolicitud)) = @ejercicio AND a.NumSolicitud = @numSolicitud AND a.Id <> @id AND ISNULL(a.EstatusId, 1) <> 4
                ORDER BY a.Id", new { ejercicio, numSolicitud, id }, tx);
            if (otra == null) return null;
            return "La solicitud " + numSolicitud + " ya está capturada (adecuación Id " + otra.Id + ", " + EstatusAdecuacion.Nombre((int)otra.EstatusId).ToLowerInvariant() +
                   "). Solo se puede volver a usar el número de una adecuación cancelada.";
        }

        // ------------------------------------------------------------------ Prorrateo del recurso de una cancelación

        private static bool? _tieneProrrateo;
        /// <summary>La tabla del prorrateo es del script 19; sin ella todo sigue como antes (sin prorrateo).</summary>
        private static bool TieneProrrateo(SqlConnection db, SqlTransaction tx)
        {
            if (_tieneProrrateo != true)
                _tieneProrrateo = db.ExecuteScalar<int>("SELECT CASE WHEN OBJECT_ID(N'dbo.adecuacion_prorrateo_cancelacion', N'U') IS NULL THEN 0 ELSE 1 END", null, tx) == 1;
            return _tieneProrrateo.Value;
        }

        /// <summary>Renglones de la cancelación: de qué ministración, clave y mes salió el recurso y cuánto.</summary>
        private static List<OrigenCancelacion> OrigenesEn(SqlConnection db, SqlTransaction tx, int cancelacionId)
        {
            return db.Query<OrigenCancelacion>(@"
                SELECT Id AS DetalleId, Renglon, MinistracionId, Folio, ClavePresupuestal AS Clave, CAST(Mes AS INT) AS Mes, Importe
                FROM dbo.cancelacion_ministracion_det WHERE CancelacionId = @cancelacionId AND Importe > 0
                ORDER BY Mes, Renglon", new { cancelacionId }, tx).ToList();
        }

        public List<OrigenCancelacion> OrigenesDeCancelacion(int cancelacionId)
        {
            using (var db = DbConnectionFactory.GetSqlConnection()) { db.Open(); return OrigenesEn(db, null, cancelacionId); }
        }

        private static List<ProrrateoCancelacionDto> LeerProrrateo(SqlConnection db, SqlTransaction tx, int adecuacionId)
        {
            if (!TieneProrrateo(db, tx)) return new List<ProrrateoCancelacionDto>();
            return db.Query<ProrrateoCancelacionDto>(@"
                SELECT Secuencia, CancelacionDetId, Importe, ClaveRecibe, MinistracionId, Folio, ClaveOrigen, CAST(MesOrigen AS INT) AS MesOrigen
                FROM dbo.adecuacion_prorrateo_cancelacion WHERE AdecuacionId = @adecuacionId
                ORDER BY Secuencia, MesOrigen, CancelacionDetId", new { adecuacionId }, tx).ToList();
        }

        private static void EscribirProrrateo(SqlConnection db, SqlTransaction tx, int adecuacionId, IEnumerable<ProrrateoCancelacionDto> filas)
        {
            db.Execute("DELETE FROM dbo.adecuacion_prorrateo_cancelacion WHERE AdecuacionId = @adecuacionId", new { adecuacionId }, tx);
            foreach (var f in filas.Where(x => x.Importe > 0))
                db.Execute(@"
                    INSERT INTO dbo.adecuacion_prorrateo_cancelacion (AdecuacionId, Secuencia, ClaveRecibe, CancelacionDetId, MinistracionId, Folio, ClaveOrigen, MesOrigen, Importe)
                    VALUES (@adecuacionId, @Secuencia, @ClaveRecibe, @CancelacionDetId, @MinistracionId, @Folio, @ClaveOrigen, @MesOrigen, @Importe)",
                    new { adecuacionId, f.Secuencia, f.ClaveRecibe, f.CancelacionDetId, f.MinistracionId, f.Folio, f.ClaveOrigen, MesOrigen = (byte)Math.Max(0, Math.Min(12, f.MesOrigen)), Importe = Math.Round(f.Importe, 2) }, tx);
        }

        /// <summary>Completa los datos de origen y de la clave que recibe; quita renglones que no son de la cancelación o de un movimiento que recibe.</summary>
        private static List<ProrrateoCancelacionDto> Completar(IEnumerable<ProrrateoCancelacionDto> filas, List<OrigenCancelacion> origenes, List<ReceptorProrrateo> receptores)
        {
            var porDet = origenes.ToDictionary(x => x.DetalleId);
            var porSec = receptores.ToDictionary(x => x.Secuencia);
            return filas.Where(f => f != null && f.Importe > 0 && porDet.ContainsKey(f.CancelacionDetId) && porSec.ContainsKey(f.Secuencia))
                .GroupBy(f => new { f.Secuencia, f.CancelacionDetId })
                .Select(g =>
                {
                    var o = porDet[g.Key.CancelacionDetId];
                    return new ProrrateoCancelacionDto
                    {
                        Secuencia = g.Key.Secuencia, CancelacionDetId = o.DetalleId, Importe = Math.Round(g.Sum(x => x.Importe), 2), ClaveRecibe = porSec[g.Key.Secuencia].Clave,
                        MinistracionId = o.MinistracionId, Folio = o.Folio, ClaveOrigen = o.Clave, MesOrigen = o.Mes
                    };
                }).ToList();
        }

        private static List<ReceptorProrrateo> Receptores(IEnumerable<MovimientoAdecuacion> movimientos)
        {
            return movimientos.Where(m => m.Papel == Papel.Recibe && m.Importe > 0)
                .Select(m => new ReceptorProrrateo { Secuencia = m.Secuencia, Clave = m.Clave, Importe = m.Importe }).ToList();
        }

        /// <summary>
        /// Al guardar (formulación): solo un traspaso compensado con cancelación lleva prorrateo. Se guarda el que capturó el usuario;
        /// si no capturó ninguno y lo que reciben las claves ya suma la cancelación, se guarda la propuesta del sistema.
        /// Si no cuadra se avisa (se exige al enviar a trámite).
        /// </summary>
        private static void GuardarProrrateo(SqlConnection db, SqlTransaction tx, AdecuacionGuardarDto dto, ResultadoCalculo validacion)
        {
            if (!TieneProrrateo(db, tx)) return;
            if (!dto.CancelacionId.HasValue || dto.TipoClave != "ET")
            {
                EscribirProrrateo(db, tx, dto.Id, Enumerable.Empty<ProrrateoCancelacionDto>());
                return;
            }
            var origenes = OrigenesEn(db, tx, dto.CancelacionId.Value);
            var receptores = Receptores(dto.Movimientos);
            var filas = Completar(dto.Prorrateo ?? new List<ProrrateoCancelacionDto>(), origenes, receptores);
            if (filas.Count == 0 && Math.Abs(receptores.Sum(r => r.Importe) - origenes.Sum(o => o.Importe)) <= 0.005m)
                filas = ProrrateoCancelacion.Proponer(origenes, receptores);
            EscribirProrrateo(db, tx, dto.Id, filas);
            foreach (var e in ProrrateoCancelacion.Validar(origenes, receptores, filas))
                validacion.Avisos.Add(new Observacion { Mensaje = "Prorrateo: " + e });
        }

        /// <summary>Al enviar a trámite: el prorrateo debe cuadrar. Si no hay, se usa la propuesta del sistema.</summary>
        private static void ProrrateoEnTramite(SqlConnection db, SqlTransaction tx, AdecuacionGuardarDto dto)
        {
            if (!TieneProrrateo(db, tx) || !dto.CancelacionId.HasValue || dto.TipoClave != "ET") return;
            var origenes = OrigenesEn(db, tx, dto.CancelacionId.Value);
            var receptores = Receptores(dto.Movimientos);
            var filas = Completar(LeerProrrateo(db, tx, dto.Id), origenes, receptores);
            if (filas.Count == 0) filas = ProrrateoCancelacion.Proponer(origenes, receptores);
            var err = ProrrateoCancelacion.Validar(origenes, receptores, filas);
            if (err.Count > 0)
                throw new ArgumentException("El prorrateo de la cancelación no cuadra (cuánto recibe cada clave de cada ministración): " + string.Join(" ", err));
            EscribirProrrateo(db, tx, dto.Id, filas);
        }

        private static void GuardarMovimientos(SqlConnection db, SqlTransaction tx, AdecuacionGuardarDto dto)
        {
            foreach (var m in dto.Movimientos)
            {
                var e = new decimal[13];
                foreach (var l in m.Calendario)
                    for (int mes = l.MesDe; mes <= (l.MesDe == 0 ? 0 : l.MesAl); mes++) e[mes] += l.ImporteMes;
                var p = new DynamicParameters();
                p.Add("AdecuacionId", dto.Id); p.Add("Secuencia", m.Secuencia); p.Add("Op", m.Operacion); p.Add("Clave", m.Clave);
                p.Add("Pid", m.PresupuestoId); p.Add("Importe", m.Importe); p.Add("Contra", m.EsContraparte); p.Add("Nueva", m.EsClaveNueva);
                p.Add("Papel", m.Papel.HasValue ? m.Papel.Value.ToString().ToUpperInvariant() : null);
                for (int k = 0; k < 13; k++) p.Add("m" + k, e[k]);
                int movId = db.QuerySingle<int>(@"
                    INSERT INTO dbo.adecuacionmovimientos (AdecuacionId, Secuencia, TipoOperacion, OperacionId, ClavePresupuestal, PresupuestoCalendarizadoId,
                        PorLiberar, Enero, Febrero, Marzo, Abril, Mayo, Junio, Julio, Agosto, Septiembre, Octubre, Noviembre, Diciembre,
                        MontoTotal, EsContraparte, EsClaveNueva, Papel)
                    VALUES (@AdecuacionId, @Secuencia, CAST(@Op AS NVARCHAR(20)), CASE WHEN @Op BETWEEN 1 AND 7 THEN @Op END, @Clave, @Pid,
                        @m0, @m1, @m2, @m3, @m4, @m5, @m6, @m7, @m8, @m9, @m10, @m11, @m12,
                        @Importe, @Contra, @Nueva, @Papel);
                    SELECT CAST(SCOPE_IDENTITY() AS INT);", p, tx);
                int linea = 1;
                foreach (var l in m.Calendario)
                    db.Execute("INSERT INTO dbo.adecuacion_calendario (MovimientoId, Linea, MesDe, MesAl, ImporteMes) VALUES (@movId, @linea, @MesDe, @MesAl, @ImporteMes)",
                        new { movId, linea = linea++, l.MesDe, l.MesAl, l.ImporteMes }, tx);
            }
        }

        // ------------------------------------------------------------------ Cambios de estatus

        public ResultadoAdecuacion EnviarATramite(int id, int? usuarioId)
        {
            return EnTransaccion((db, tx) =>
            {
                var res = new ResultadoAdecuacion { Id = id };
                res.Validacion = EnviarATramiteEn(db, tx, id, usuarioId, res.ClavesNuevas);
                res.EstatusId = EstatusAdecuacion.Tramite;
                return res;
            });
        }

        /// <summary>Registra. Si está en formulación, primero la envía a trámite (en la misma transacción).</summary>
        public ResultadoAdecuacion Registrar(int id, int? usuarioId)
        {
            return EnTransaccion((db, tx) =>
            {
                var res = new ResultadoAdecuacion { Id = id };
                int estatus = EstatusDe(db, tx, id);
                if (estatus == EstatusAdecuacion.Formulacion) res.Validacion = EnviarATramiteEn(db, tx, id, usuarioId, res.ClavesNuevas);
                RegistrarEn(db, tx, id, usuarioId);
                res.EstatusId = EstatusAdecuacion.Registrada;
                return res;
            });
        }

        /// <summary>
        /// Cancela la adecuación. En formulación la cancela cualquiera con permiso de adecuaciones; en trámite o registrada
        /// solo el Administrador o un usuario con la facultad "Cancelar adecuaciones" (<paramref name="puedeAutorizadas"/>),
        /// y siempre que ninguna ministración (borrador o registrada) tenga asignado recurso de lo que la adecuación dio.
        /// Una registrada se anula: se devuelve a cada clave lo que se le quitó o se le dio.
        /// </summary>
        public ResultadoAdecuacion Cancelar(int id, string motivo, int? usuarioId, bool puedeAutorizadas = false)
        {
            if (string.IsNullOrWhiteSpace(motivo)) throw new ArgumentException("Capture el motivo de la cancelación.");
            int previo;
            using (var db = DbConnectionFactory.GetSqlConnection()) { db.Open(); previo = EstatusDe(db, null, id); }
            if (previo == EstatusAdecuacion.Registrada) return Anular(id, motivo, usuarioId, puedeAutorizadas);
            return EnTransaccion((db, tx) =>
            {
                int estatus = EstatusDe(db, tx, id);
                if (estatus == EstatusAdecuacion.Registrada)
                    throw new ArgumentException("La adecuación se acaba de registrar. Vuelva a abrirla y anúlela.");
                if (estatus == EstatusAdecuacion.Cancelada) throw new ArgumentException("La adecuación ya está cancelada.");
                if (estatus == EstatusAdecuacion.Tramite)
                {
                    if (!puedeAutorizadas) throw new SinFacultadException("Una adecuación en trámite solo la cancela el Administrador o un usuario con la facultad \"Cancelar adecuaciones\".");
                    VerificarSinMinistraciones(db, tx, id);
                }

                // Devuelve a las claves lo que se apartó
                var aplicadas = db.Query<FilaAfectacion>("SELECT * FROM dbo.presupuesto_afectaciones WHERE AdecuacionId = @id AND Estado = N'APLICADO'", new { id }, tx).ToList();
                foreach (var f in aplicadas) AplicarDelta(db, tx, f.PresupuestoCalendarizadoId, f.Vector().Select(v => -v).ToArray(), -f.Aumentos, -f.Disminuciones);
                db.Execute(@"
                    UPDATE dbo.presupuesto_afectaciones SET Estado = N'REVERTIDO', FechaReversion = SYSDATETIME() WHERE AdecuacionId = @id AND Estado = N'APLICADO';
                    UPDATE dbo.presupuesto_afectaciones SET Estado = N'DESCARTADO', FechaReversion = SYSDATETIME() WHERE AdecuacionId = @id AND Estado = N'PENDIENTE';
                    UPDATE dbo.adecuaciones SET EstatusId = 4, Estatus = N'CANCELADA', FechaCancelacion = SYSDATETIME(), MotivoCancelacion = @motivo WHERE Id = @id;",
                    new { id, motivo = motivo.Trim() }, tx);
                return new ResultadoAdecuacion { Id = id, EstatusId = EstatusAdecuacion.Cancelada };
            });
        }

        /// <summary>
        /// Liga la adecuación con una cancelación de ministración (por Id o por número): debe ser del mismo ejercicio, estar en
        /// trámite o registrada, el tipo debe ser ET (traspaso compensado) o ER (reducción líquida) y ninguna otra adecuación
        /// vigente puede usar ya su recurso (va completa a una sola).
        /// </summary>
        private static void ResolverCancelacion(SqlConnection db, SqlTransaction tx, AdecuacionGuardarDto dto)
        {
            if (!dto.CancelacionId.HasValue && !string.IsNullOrWhiteSpace(dto.NumCancelacion))
            {
                dto.CancelacionId = db.ExecuteScalar<int?>("SELECT Id FROM dbo.cancelacion_ministracion WHERE Ejercicio = @e AND NumDocumento = @n",
                                                           new { e = dto.Ejercicio, n = dto.NumCancelacion.Trim().ToUpperInvariant() }, tx);
                if (!dto.CancelacionId.HasValue) throw new ArgumentException("La cancelación " + dto.NumCancelacion + " no está capturada en " + dto.Ejercicio + ".");
            }
            if (!dto.CancelacionId.HasValue) return;
            var c = db.QuerySingleOrDefault<dynamic>("SELECT Ejercicio, NumDocumento, EstatusId FROM dbo.cancelacion_ministracion WITH (UPDLOCK) WHERE Id = @id", new { id = dto.CancelacionId }, tx);
            if (c == null) throw new ArgumentException("La cancelación de ministración no existe.");
            if ((int)c.Ejercicio != dto.Ejercicio) throw new ArgumentException("La cancelación " + c.NumDocumento + " es de otro ejercicio.");
            if ((int)c.EstatusId != 2 && (int)c.EstatusId != 3) throw new ArgumentException("La cancelación " + c.NumDocumento + " debe estar en trámite o registrada para usar su recurso.");
            string tipo = (dto.TipoClave ?? "").ToUpperInvariant();
            if (tipo != "ET" && tipo != "ER") throw new ArgumentException("Solo un traspaso compensado (ET) o una reducción líquida (ER) puede usar el recurso de una cancelación.");
            var otra = db.ExecuteScalar<string>("SELECT TOP 1 ISNULL(NumSolicitud, CAST(Id AS NVARCHAR(20))) FROM dbo.adecuaciones WHERE CancelacionId = @c AND EstatusId <> 4 AND Id <> @id",
                                                new { c = dto.CancelacionId, id = dto.Id }, tx);
            if (otra != null) throw new ArgumentException("El recurso de la cancelación " + c.NumDocumento + " ya lo usa la adecuación " + otra + ".");
        }

        /// <summary>
        /// Anula una adecuación REGISTRADA que no se debió aplicar (p. ej. una cancelación de ministración capturada como traspaso):
        /// devuelve a cada clave lo que la adecuación le quitó o le dio, en los mismos meses, y la deja CANCELADA con el motivo.
        /// Solo el Administrador (lo valida el controlador). No se puede si después de anular alguna clave quedaría con menos
        /// calendarizado que lo ya ministrado en un mes: primero hay que cancelar esa ministración.
        /// </summary>
        public ResultadoAdecuacion Anular(int id, string motivo, int? usuarioId, bool puedeAutorizadas = true)
        {
            if (string.IsNullOrWhiteSpace(motivo)) throw new ArgumentException("Capture el motivo de la anulación.");
            if (!puedeAutorizadas) throw new SinFacultadException("Una adecuación registrada solo la cancela el Administrador o un usuario con la facultad \"Cancelar adecuaciones\".");
            return EnTransaccion((db, tx) =>
            {
                int estatus = EstatusDe(db, tx, id);
                if (estatus != EstatusAdecuacion.Registrada)
                    throw new ArgumentException("Solo se anula una adecuación REGISTRADA. Si está en formulación o en trámite, use Cancelar.");
                VerificarSinMinistraciones(db, tx, id);

                var aplicadas = db.Query<FilaAfectacion>("SELECT * FROM dbo.presupuesto_afectaciones WHERE AdecuacionId = @id AND Estado = N'APLICADO'", new { id }, tx).ToList();
                foreach (var f in aplicadas) AplicarDelta(db, tx, f.PresupuestoCalendarizadoId, f.Vector().Select(v => -v).ToArray(), -f.Aumentos, -f.Disminuciones);

                // Lo ya ministrado de cada mes no puede quedar arriba del calendario
                var ids = aplicadas.Select(f => f.PresupuestoCalendarizadoId).Distinct().ToList();
                if (ids.Count > 0)
                {
                    var calendario = db.Query("SELECT Id, ClavePresupuestal, " + ColsSql + " FROM dbo.presupuestocalendarizado WHERE Id IN @ids", new { ids }, tx)
                                       .Cast<IDictionary<string, object>>().ToDictionary(x => Convert.ToInt32(x["Id"]));
                    foreach (var m in db.Query("SELECT PresupuestoCalendarizadoId AS Id, CAST(Mes AS INT) AS Mes, SUM(Ministrado) AS Ministrado FROM dbo.vw_ministrado_clave_mes " +
                                               "WHERE PresupuestoCalendarizadoId IN @ids GROUP BY PresupuestoCalendarizadoId, Mes", new { ids }, tx))
                    {
                        var c = calendario[(int)m.Id];
                        decimal cal = c[Col[(int)m.Mes]] == null ? 0m : Convert.ToDecimal(c[Col[(int)m.Mes]]);
                        if ((decimal)m.Ministrado > cal)
                            throw new ArgumentException(string.Format(System.Globalization.CultureInfo.GetCultureInfo("es-MX"),
                                "No se puede anular: la clave {0} ya tiene {1:C2} ministrados en {2} y quedaría con {3:C2} calendarizados. Primero cancele esa ministración.",
                                c["ClavePresupuestal"], (decimal)m.Ministrado, AdecuacionCalculo.NombreMes[(int)m.Mes], cal));
                    }
                }
                db.Execute(@"
                    UPDATE dbo.presupuesto_afectaciones SET Estado = N'REVERTIDO', FechaReversion = SYSDATETIME() WHERE AdecuacionId = @id AND Estado = N'APLICADO';
                    UPDATE dbo.adecuaciones SET EstatusId = 4, Estatus = N'CANCELADA', FechaCancelacion = SYSDATETIME(), MotivoCancelacion = @motivo WHERE Id = @id;",
                    new { id, motivo = ("ANULADA (estaba registrada): " + motivo.Trim()) }, tx);
                return new ResultadoAdecuacion { Id = id, EstatusId = EstatusAdecuacion.Cancelada };
            });
        }

        /// <summary>
        /// Una adecuación no se cancela si alguna ministración (borrador o registrada) ya tiene asignado recurso de ella:
        /// misma clave que recibe, mismo oficio de la adecuación (o sin oficio) y un mes en el que la adecuación dio calendario.
        /// Primero hay que cancelar o eliminar esas ministraciones.
        /// </summary>
        private static void VerificarSinMinistraciones(SqlConnection db, SqlTransaction tx, int id)
        {
            string mesDa = "CASE c.Mes " + string.Join(" ", Enumerable.Range(1, 12).Select(i => "WHEN " + i + " THEN f." + Col[i])) + " ELSE 0 END";
            var usadas = db.Query(@"
                SELECT m.Folio, CAST(m.EstatusId AS INT) AS EstatusId, p.ClavePresupuestal, CAST(c.Mes AS INT) AS Mes, SUM(c.Importe - ISNULL(c.Cancelado, 0)) AS Importe
                FROM dbo.adecuaciones a
                JOIN dbo.presupuesto_afectaciones f ON f.AdecuacionId = a.Id AND f.Etapa = N'POR_RECIBIR' AND f.Estado IN (N'APLICADO', N'PENDIENTE')
                JOIN dbo.ministracion_clave c ON c.PresupuestoCalendarizadoId = f.PresupuestoCalendarizadoId
                     AND (c.OficioId = a.OficioId OR (a.OficioId IS NULL AND c.OficioId IS NULL AND c.FuenteTipo = N'ADECUACION'))
                JOIN dbo.ministracion m ON m.Id = c.MinistracionId AND m.EstatusId IN (1, 2)
                JOIN dbo.presupuestocalendarizado p ON p.Id = c.PresupuestoCalendarizadoId
                WHERE a.Id = @id AND " + mesDa + @" > 0
                GROUP BY m.Folio, m.EstatusId, p.ClavePresupuestal, c.Mes
                HAVING SUM(c.Importe - ISNULL(c.Cancelado, 0)) > 0
                ORDER BY c.Mes, m.Folio", new { id }, tx).ToList();
            if (usadas.Count == 0) return;
            var mx = System.Globalization.CultureInfo.GetCultureInfo("es-MX");
            throw new ArgumentException("No se puede cancelar: ya hay ministraciones asignadas con recurso de esta adecuación. Primero cancele (o elimine si es borrador): " +
                string.Join("; ", usadas.Take(8).Select(u => string.Format(mx, "{0}{1} · {2} · {3} {4:C2}", (string)u.Folio, (int)u.EstatusId == 1 ? " (borrador)" : "",
                    (string)u.ClavePresupuestal, AdecuacionCalculo.NombreMes[(int)u.Mes], (decimal)u.Importe))) +
                (usadas.Count > 8 ? " y " + (usadas.Count - 8) + " más." : "."));
        }

        private ResultadoCalculo EnviarATramiteEn(SqlConnection db, SqlTransaction tx, int id, int? usuarioId, List<string> clavesNuevas)
        {
            if (EstatusDe(db, tx, id) != EstatusAdecuacion.Formulacion)
                throw new ArgumentException("Solo una adecuación en formulación se puede enviar a trámite.");
            var dto = Leer(db, tx, id);
            var r = ValidarEn(db, tx, dto, true);
            if (!r.Valido) throw new AdecuacionInvalidaException(r);

            // Claves nuevas que reciben: se dan de alta con aprobado 0
            foreach (var m in dto.Movimientos.Where(x => x.EsClaveNueva && x.Papel == Papel.Recibe).GroupBy(x => x.Clave).Select(g => g.First()))
            {
                List<SegmentoValor> segs;
                int pid = _presupuesto.InsertarClave(db, tx, m.Clave, dto.Ejercicio, 0m, out segs, permitirCicloAnterior: true);
                foreach (var x in dto.Movimientos.Where(x => x.Clave == m.Clave)) x.PresupuestoId = pid;
                clavesNuevas.Add(m.Clave);
            }

            var movIds = db.Query<dynamic>("SELECT Id, Secuencia FROM dbo.adecuacionmovimientos WHERE AdecuacionId = @id", new { id }, tx)
                           .ToDictionary(x => (int)x.Secuencia, x => (int)x.Id);
            if (dto.CancelacionId.HasValue) ResolverCancelacion(db, tx, dto);   // vuelve a revisar que siga disponible
            ProrrateoEnTramite(db, tx, dto);
            foreach (var m in dto.Movimientos.Where(x => x.Papel.HasValue && x.Papel != Papel.Contraparte))
            {
                int movId = movIds[m.Secuencia];
                db.Execute("UPDATE dbo.adecuacionmovimientos SET PresupuestoCalendarizadoId = @pid, EsClaveNueva = @nueva, Papel = @papel WHERE Id = @movId",
                    new { pid = m.PresupuestoId, nueva = m.EsClaveNueva, papel = m.Papel.ToString().ToUpperInvariant(), movId }, tx);
                var e = AdecuacionCalculo.EfectoDe(m, dto.TipoClave);
                // Con cancelación lo que cede es virtual: ya salió de la clave (y contó como disminución) al cancelar la ministración
                if (dto.CancelacionId.HasValue && m.Papel == Papel.Cede) continue;
                if (e.Sale.Any(v => v != 0) || e.Disminuciones != 0)
                {
                    var delta = e.Sale.Select(v => -v).ToArray();
                    InsertarAfectacion(db, tx, m.PresupuestoId.Value, id, movId, "APARTADO", "APLICADO", delta, 0, e.Disminuciones, usuarioId);
                    AplicarDelta(db, tx, m.PresupuestoId.Value, delta, 0, e.Disminuciones);
                }
                if (e.Entra.Any(v => v != 0) || e.Aumentos != 0)
                    InsertarAfectacion(db, tx, m.PresupuestoId.Value, id, movId, "POR_RECIBIR", "PENDIENTE", e.Entra, e.Aumentos, 0, usuarioId);
            }
            db.Execute("UPDATE dbo.adecuaciones SET EstatusId = 2, Estatus = N'EN TRAMITE', FechaTramite = SYSDATETIME() WHERE Id = @id", new { id }, tx);
            return r;
        }

        private static void RegistrarEn(SqlConnection db, SqlTransaction tx, int id, int? usuarioId)
        {
            if (EstatusDe(db, tx, id) != EstatusAdecuacion.Tramite)
                throw new ArgumentException("Solo una adecuación en trámite se puede registrar.");
            var pendientes = db.Query<FilaAfectacion>("SELECT * FROM dbo.presupuesto_afectaciones WHERE AdecuacionId = @id AND Estado = N'PENDIENTE'", new { id }, tx).ToList();
            foreach (var f in pendientes) AplicarDelta(db, tx, f.PresupuestoCalendarizadoId, f.Vector(), f.Aumentos, f.Disminuciones);
            db.Execute(@"
                UPDATE dbo.presupuesto_afectaciones SET Estado = N'APLICADO', FechaAplicacion = SYSDATETIME() WHERE AdecuacionId = @id AND Estado = N'PENDIENTE';
                UPDATE dbo.adecuaciones SET EstatusId = 3, Estatus = N'REGISTRADA', FechaRegistro = SYSDATETIME() WHERE Id = @id;", new { id }, tx);
        }

        // ------------------------------------------------------------------ Consultas

        public AdecuacionDetalleDto Obtener(int id)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                var cab = db.QuerySingleOrDefault<AdecuacionDetalleDto>(@"
                    SELECT a.Id, a.OficioId, a.NumOficio, ISNULL(a.Ejercicio, YEAR(a.FechaSolicitud)) AS Ejercicio, t.Clave AS TipoClave, t.Nombre AS TipoNombre,
                           a.NumSolicitud, a.FechaSolicitud AS Fecha, ISNULL(a.MontoTotal, 0) AS Total, a.Concepto, a.Origen, a.EstatusId,
                           a.FechaTramite, a.FechaRegistro, a.FechaCancelacion, a.MotivoCancelacion,
                           CAST(CASE WHEN ISNULL(a.ArchivoPdf, N'') <> N'' THEN 1 ELSE 0 END AS BIT) AS TienePdf,
                           o.Fecha AS FechaOficio, CAST(CASE WHEN ISNULL(o.ArchivoCaratula, N'') <> N'' THEN 1 ELSE 0 END AS BIT) AS OficioTieneCaratula,
                           a.CancelacionId, cm.NumDocumento AS NumCancelacion, cm.Importe AS ImporteCancelacion
                    FROM dbo.adecuaciones a LEFT JOIN dbo.cat_adecuacion_tipo t ON t.Id = a.TipoId
                    LEFT JOIN dbo.oficios_adecuacion o ON o.Id = a.OficioId
                    LEFT JOIN dbo.cancelacion_ministracion cm ON cm.Id = a.CancelacionId
                    WHERE a.Id = @id", new { id });
                if (cab == null) return null;
                cab.Movimientos = Leer(db, null, id).Movimientos;
                cab.Prorrateo = LeerProrrateo(db, null, id);
                return cab;
            }
        }

        public SaldoClaveDto Saldo(string clave, int ejercicio)
        {
            clave = (clave ?? "").Trim().ToUpperInvariant();
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                var s = CargarSaldos(db, null, new[] { clave }, ejercicio, false);
                var dto = new SaldoClaveDto { Clave = clave };
                SaldoClave sc;
                if (!s.TryGetValue(clave, out sc)) return dto;
                dto.Id = sc.Id; dto.Existe = true; dto.Meses = sc.Meses; dto.Ministrado = sc.Ministrado;
                for (int i = 0; i < 13; i++) dto.Disponible[i] = sc.Disponible(i);
                var pend = db.Query<FilaAfectacion>("SELECT * FROM dbo.presupuesto_afectaciones WHERE PresupuestoCalendarizadoId = @id AND Estado = N'PENDIENTE'", new { id = sc.Id }).ToList();
                foreach (var f in pend) { var v = f.Vector(); for (int i = 0; i < 13; i++) dto.PorRecibir[i] += v[i]; }
                return dto;
            }
        }

        /// <summary>Kardex de adecuaciones de una clave: qué se apartó, qué está por recibir, qué se aplicó o revirtió.</summary>
        public List<AfectacionClaveDto> AfectacionesDeClave(string clave)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                var filas = db.Query<FilaAfectacion>(@"
                    SELECT f.*, a.NumSolicitud, a.NumOficio, t.Clave AS TipoClave, a.EstatusId, a.FechaSolicitud AS FechaAdecuacion
                    FROM dbo.presupuesto_afectaciones f
                    JOIN dbo.presupuestocalendarizado p ON p.Id = f.PresupuestoCalendarizadoId
                    JOIN dbo.adecuaciones a ON a.Id = f.AdecuacionId
                    LEFT JOIN dbo.cat_adecuacion_tipo t ON t.Id = a.TipoId
                    WHERE p.ClavePresupuestal = @clave
                    ORDER BY a.FechaSolicitud, a.Id, f.Id", new { clave = (clave ?? "").Trim().ToUpperInvariant() }).ToList();
                return filas.Select(f =>
                {
                    var v = f.Vector();
                    return new AfectacionClaveDto
                    {
                        Id = f.Id, AdecuacionId = f.AdecuacionId, NumSolicitud = f.NumSolicitud, NumOficio = f.NumOficio, TipoClave = f.TipoClave,
                        EstatusId = f.EstatusId, Etapa = f.Etapa, Estado = f.Estado, FechaAdecuacion = f.FechaAdecuacion, FechaAplicacion = f.FechaAplicacion,
                        PorLiberar = v[0], Meses = v.Skip(1).ToArray(), Total = v.Sum(), Aumentos = f.Aumentos, Disminuciones = f.Disminuciones
                    };
                }).ToList();
            }
        }

        // ------------------------------------------------------------------ Detalle de afectaciones

        /// <summary>Adecuaciones del ejercicio para elegir cuál ver (más recientes primero).</summary>
        public List<AdecuacionResumenDto> Listar(int ejercicio, int? estatusId, string tipo, string texto, DateTime? desde = null, DateTime? hasta = null, bool sinLimite = false)
        {
            // La pantalla muestra hasta 1000; el reporte de Excel (sinLimite) trae todas las del filtro
            using (var db = DbConnectionFactory.GetSqlConnection())
                return db.Query<AdecuacionResumenDto>(@"
                    SELECT " + (sinLimite ? "" : "TOP 1000 ") + @"a.Id, ISNULL(o.NumOficio, NULLIF(a.NumOficio, N'')) AS NumOficio, a.NumSolicitud, t.Clave AS TipoClave, t.Nombre AS TipoNombre,
                           a.FechaSolicitud AS Fecha, ISNULL(a.MontoTotal, 0) AS Total, a.EstatusId, a.Origen, a.Concepto,
                           a.OficioId, o.Fecha AS FechaOficio,
                           CAST(CASE WHEN ISNULL(o.ArchivoCaratula, N'') <> N'' THEN 1 ELSE 0 END AS BIT) AS OficioTieneCaratula,
                           CAST(CASE WHEN ISNULL(a.ArchivoPdf, N'') <> N'' THEN 1 ELSE 0 END AS BIT) AS TienePdf,
                           (SELECT COUNT(DISTINCT m.ClavePresupuestal) FROM dbo.adecuacionmovimientos m WHERE m.AdecuacionId = a.Id AND m.EsContraparte = 0) AS Claves,
                           (SELECT COUNT(*) FROM dbo.adecuacionmovimientos m WHERE m.AdecuacionId = a.Id) AS Movimientos
                    FROM dbo.adecuaciones a
                    JOIN dbo.cat_adecuacion_tipo t ON t.Id = a.TipoId
                    LEFT JOIN dbo.oficios_adecuacion o ON o.Id = a.OficioId
                    WHERE a.Ejercicio = @ejercicio
                      AND (@estatusId IS NULL OR a.EstatusId = @estatusId)
                      AND (@tipo IS NULL OR t.Clave = @tipo)
                      AND (@desde IS NULL OR a.FechaSolicitud >= @desde)
                      AND (@hasta IS NULL OR a.FechaSolicitud <= @hasta)
                      AND (@texto IS NULL OR a.NumSolicitud LIKE @like OR ISNULL(o.NumOficio, a.NumOficio) LIKE @like OR a.Concepto LIKE @like
                           OR EXISTS (SELECT 1 FROM dbo.adecuacionmovimientos m WHERE m.AdecuacionId = a.Id AND m.ClavePresupuestal LIKE @like))
                    ORDER BY a.FechaSolicitud DESC, a.Id DESC",
                    new
                    {
                        ejercicio, estatusId, desde, hasta,
                        tipo = string.IsNullOrWhiteSpace(tipo) ? null : tipo.Trim().ToUpperInvariant(),
                        texto = string.IsNullOrWhiteSpace(texto) ? null : texto.Trim(),
                        like = "%" + (texto ?? "").Trim() + "%"
                    }).ToList();
        }

        /// <summary>Búsqueda dinámica de claves para la captura: por cualquier parte de la clave.</summary>
        public List<ClaveBuscadaDto> BuscarClaves(int ejercicio, string texto)
        {
            texto = (texto ?? "").Trim().ToUpperInvariant().Replace(" ", "");
            if (texto.Length < 3) return new List<ClaveBuscadaDto>();
            using (var db = DbConnectionFactory.GetSqlConnection())
                return db.Query<ClaveBuscadaDto>(@"
                    SELECT TOP 20 p.Id, p.ClavePresupuestal AS Clave, ISNULL(p.Aprobado, 0) AS Aprobado,
                           ISNULL(p.Aprobado, 0) + ISNULL(p.Aumentos, 0) - ISNULL(p.Disminuciones, 0) AS Modificado, ISNULL(p.PorLiberar, 0) AS PorLiberar,
                           ISNULL(p.Enero,0)+ISNULL(p.Febrero,0)+ISNULL(p.Marzo,0)+ISNULL(p.Abril,0)+ISNULL(p.Mayo,0)+ISNULL(p.Junio,0)+ISNULL(p.Julio,0)
                           +ISNULL(p.Agosto,0)+ISNULL(p.Septiembre,0)+ISNULL(p.Octubre,0)+ISNULL(p.Noviembre,0)+ISNULL(p.Diciembre,0) AS Meses
                    FROM dbo.presupuestocalendarizado p
                    WHERE (p.Ejercicio = @ejercicio OR p.Ejercicio IS NULL) AND p.ClavePresupuestal LIKE @like
                    ORDER BY CASE WHEN p.ClavePresupuestal LIKE @inicio THEN 0 ELSE 1 END, p.ClavePresupuestal",
                    new { ejercicio, like = "%" + texto + "%", inicio = texto + "%" }).ToList();
        }

        // ------------------------------------------------------------------ Archivos: PDF de la adecuación y carátula del oficio

        /// <summary>Ruta relativa al sitio (Uploads/...) del PDF de la adecuación, o null.</summary>
        public string RutaPdf(int id)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                return db.ExecuteScalar<string>("SELECT NULLIF(ArchivoPdf, N'') FROM dbo.adecuaciones WHERE Id = @id", new { id });
        }

        public string RutaCaratula(int oficioId)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                return db.ExecuteScalar<string>("SELECT NULLIF(ArchivoCaratula, N'') FROM dbo.oficios_adecuacion WHERE Id = @oficioId", new { oficioId });
        }

        /// <summary>Datos para nombrar el archivo del PDF: ejercicio y solicitud.</summary>
        public dynamic DatosArchivo(int id)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                return db.QuerySingleOrDefault("SELECT ISNULL(Ejercicio, YEAR(FechaSolicitud)) AS Ejercicio, NumSolicitud, EstatusId FROM dbo.adecuaciones WHERE Id = @id", new { id });
        }

        public dynamic DatosOficio(int oficioId)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                return db.QuerySingleOrDefault("SELECT Ejercicio, NumOficio FROM dbo.oficios_adecuacion WHERE Id = @oficioId", new { oficioId });
        }

        public void GuardarCaratula(int oficioId, string ruta)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                db.Execute("UPDATE dbo.oficios_adecuacion SET ArchivoCaratula = @ruta WHERE Id = @oficioId", new { oficioId, ruta });
        }

        public OficioAdecuacionDto ObtenerOficio(int oficioId)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                return db.QuerySingleOrDefault<OficioAdecuacionDto>(@"
                    SELECT o.Id, o.Ejercicio, o.NumOficio, o.Fecha, o.Asunto, o.OficioSolicitud, o.MontoAutorizado, o.Observaciones, o.ArchivoCaratula,
                           (SELECT COUNT(*) FROM dbo.adecuaciones a WHERE a.OficioId = o.Id AND a.EstatusId <> 4) AS Adecuaciones,
                           ISNULL((SELECT SUM(a.MontoTotal) FROM dbo.adecuaciones a WHERE a.OficioId = o.Id AND a.EstatusId <> 4), 0) AS MontoAdecuaciones
                    FROM dbo.oficios_adecuacion o WHERE o.Id = @oficioId", new { oficioId });
        }

        /// <summary>Lo que hizo la adecuación en cada clave: antes, cada movimiento y después (o lo que haría, si está en formulación).</summary>
        public AfectacionesAdecuacionDto AfectacionesDeAdecuacion(int id)
        {
            var a = Obtener(id);
            if (a == null) return null;
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                var claves = a.Movimientos.Where(m => !m.EsContraparte).Select(m => (m.Clave ?? "").Trim().ToUpperInvariant()).Distinct().ToList();
                var actuales = new Dictionary<int, ClaveActual>();
                var porClave = new Dictionary<string, ClaveActual>(StringComparer.OrdinalIgnoreCase);
                if (claves.Count > 0)
                    foreach (IDictionary<string, object> f in db.Query("SELECT Id, ClavePresupuestal, Aprobado, Aumentos, Disminuciones, " + ColsSql +
                                                                    " FROM dbo.presupuestocalendarizado WHERE ClavePresupuestal IN @claves AND (Ejercicio = @e OR Ejercicio IS NULL)",
                                                                    new { claves, e = a.Ejercicio }))
                    {
                        var c = new ClaveActual
                        {
                            Id = (int)f["Id"], Clave = (string)f["ClavePresupuestal"],
                            Aprobado = f["Aprobado"] == null ? 0 : Convert.ToDecimal(f["Aprobado"]),
                            Aumentos = f["Aumentos"] == null ? 0 : Convert.ToDecimal(f["Aumentos"]),
                            Disminuciones = f["Disminuciones"] == null ? 0 : Convert.ToDecimal(f["Disminuciones"])
                        };
                        for (int i = 0; i < 13; i++) c.Meses[i] = f[Col[i]] == null ? 0 : Convert.ToDecimal(f[Col[i]]);
                        actuales[c.Id] = c; porClave[c.Clave] = c;
                    }
                var ids = actuales.Keys.ToList();
                var todas = ids.Count == 0 ? new List<AfectacionRegistro>() :
                    db.Query<FilaAfectacion>("SELECT * FROM dbo.presupuesto_afectaciones WHERE PresupuestoCalendarizadoId IN @ids", new { ids })
                      .Select(Registro).ToList();
                var propias = db.Query<FilaAfectacion>("SELECT * FROM dbo.presupuesto_afectaciones WHERE AdecuacionId = @id", new { id })
                                .Select(Registro).ToList();
                return AdecuacionKardex.Construir(a, propias, todas, actuales, c => { ClaveActual x; return porClave.TryGetValue(c, out x) ? x : null; });
            }
        }

        private static AfectacionRegistro Registro(FilaAfectacion f)
        {
            return new AfectacionRegistro
            {
                Id = f.Id, AdecuacionId = f.AdecuacionId, PresupuestoId = f.PresupuestoCalendarizadoId, Etapa = f.Etapa, Estado = f.Estado,
                V = f.Vector(), Aumentos = f.Aumentos, Disminuciones = f.Disminuciones, FechaAplicacion = f.FechaAplicacion, FechaReversion = f.FechaReversion
            };
        }

        // ------------------------------------------------------------------ Importación

        public int LargoClave(int ejercicio)
        {
            var e = _estructuraRepo.ObtenerEstructura(ejercicio);
            if (e.Count == 0) throw new ArgumentException("No hay estructura de clave para " + ejercicio + ".");
            return e[0].LongitudClave;
        }

        /// <summary>
        /// Valida varias adecuaciones como si se aplicaran en orden de fecha: lo que aparta una lo ve la
        /// siguiente, y lo que entra solo cuenta si la anterior va a quedar registrada (en trámite todavía no
        /// se puede usar). También revisa solicitudes repetidas y da la información de cada clave.
        /// </summary>
        public ResultadoLote ValidarLote(List<AdecuacionGuardarDto> lote)
        {
            var res = new ResultadoLote();
            if (lote == null || lote.Count == 0) return res;
            foreach (var d in lote)
            {
                d.TipoClave = (d.TipoClave ?? "").Trim().ToUpperInvariant();
                d.NumSolicitud = (d.NumSolicitud ?? "").Trim().ToUpperInvariant();
                if (d.Ejercicio <= 0) d.Ejercicio = d.Fecha.Year;
                foreach (var m in d.Movimientos) m.Clave = (m.Clave ?? "").Trim().ToUpperInvariant();
            }
            int ejercicio = lote[0].Ejercicio;
            var claves = lote.SelectMany(d => d.Movimientos.Select(m => m.Clave)).Where(c => c.Length > 0).Distinct().ToList();
            var esContraparte = ReglaContraparte(ejercicio);
            // Claves que en esta carga solo aparecen como contraparte de Hacienda (por su T/O): no se buscan en BDSICOFIN
            var soloContraparte = new HashSet<string>(lote.SelectMany(d => d.Movimientos.Select(m => new { m.Clave, P = AdecuacionCalculo.PapelDe(d.TipoClave, m.Operacion) }))
                .GroupBy(x => x.Clave).Where(g => g.All(x => x.P == Papel.Contraparte)).Select(g => g.Key), StringComparer.OrdinalIgnoreCase);
            var estructura = _estructuraRepo.ObtenerEstructura(ejercicio);
            int largo = estructura.Count > 0 ? estructura[0].LongitudClave : 0;

            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                var reales = CargarSaldos(db, null, claves, ejercicio, false);
                var simulados = reales.ToDictionary(k => k.Key, k => Clonar(k.Value), StringComparer.OrdinalIgnoreCase);
                var solicitudes = lote.Select(d => d.NumSolicitud).Where(x => x.Length > 0).Distinct().ToList();
                var existentes = solicitudes.Count == 0 ? new List<string>() :
                    db.Query<string>("SELECT NumSolicitud FROM dbo.adecuaciones WHERE Ejercicio = @ejercicio AND NumSolicitud IN @solicitudes AND EstatusId <> 4 AND Id NOT IN @propias",
                        new { ejercicio, solicitudes, propias = lote.Select(d => d.Id).Where(x => x > 0).DefaultIfEmpty(-1).ToList() }).ToList();

                // Información de cada clave (con saldos reales, antes de la simulación)
                var sicofin = new SicofinRepository();
                foreach (var c in claves)
                {
                    SaldoClave s;
                    var info = new InfoClaveDto { Clave = c, EsContraparte = soloContraparte.Contains(c), LargoCorrecto = c.Length == largo };
                    if (reales.TryGetValue(c, out s))
                    {
                        info.Existe = true;
                        info.Meses = s.Meses;
                        for (int i = 0; i < 13; i++) info.Disponible[i] = s.Disponible(i);
                    }
                    else if (!info.EsContraparte && info.LargoCorrecto)
                    {
                        if (!SicofinRepository.Configurado) info.AvisoSicofin = "BDSICOFIN no está configurado: no se pudo buscar la obra.";
                        else
                        {
                            try
                            {
                                var obras = sicofin.ObrasDeClave(c, ejercicio, estructura);
                                if (obras.Count > 0) info.ObraSicofin = string.Join(" · ", obras.Select(o => o.Nombre).Distinct());
                                else info.AvisoSicofin = "No está en BDSICOFIN: se dará de alta como caso particular.";
                            }
                            catch (Exception ex) { info.AvisoSicofin = "No se pudo consultar BDSICOFIN: " + ex.Message; }
                        }
                    }
                    res.Claves[c] = info;
                }

                res.SaldoAcumulado = AdecuacionCalculo.SaldoAcumulado;
                res.Resultados = AdecuacionLote.Simular(lote, simulados, esContraparte, existentes, largo, ejercicio);
            }
            return res;
        }

        private static SaldoClave Clonar(SaldoClave s)
        {
            return new SaldoClave { Id = s.Id, Clave = s.Clave, Meses = (decimal[])s.Meses.Clone(), Ministrado = (decimal[])s.Ministrado.Clone() };
        }

        /// <summary>Guarda la ruta del PDF de SIAHE ya copiado a su carpeta definitiva.</summary>
        public void GuardarArchivoPdf(int id, string ruta)
        {
            using (var db = DbConnectionFactory.GetSqlConnection())
                db.Execute("UPDATE dbo.adecuaciones SET ArchivoPdf = @ruta WHERE Id = @id", new { id, ruta });
        }

        // ------------------------------------------------------------------ Internos

        private ResultadoCalculo ValidarEn(SqlConnection db, SqlTransaction tx, AdecuacionGuardarDto dto, bool bloquear)
        {
            var claves = dto.Movimientos.Select(m => (m.Clave ?? "").Trim().ToUpperInvariant()).Distinct().ToList();
            var saldos = CargarSaldos(db, tx, claves, dto.Ejercicio, bloquear);
            var esContraparte = ReglaContraparte(dto.Ejercicio);
            var entrada = new AdecuacionEntrada { TipoClave = dto.TipoClave, NumSolicitud = dto.NumSolicitud, Fecha = dto.Fecha, Total = dto.Total, Movimientos = dto.Movimientos };
            if (dto.CancelacionId.HasValue)
                entrada.ImporteCancelacion = db.ExecuteScalar<decimal?>("SELECT Importe FROM dbo.cancelacion_ministracion WHERE Id = @id", new { id = dto.CancelacionId }, tx) ?? 0m;
            return AdecuacionCalculo.Validar(entrada, c => { SaldoClave s; return saldos.TryGetValue(c, out s) ? s : null; }, esContraparte);
        }

        /// <summary>La contraparte de Hacienda se reconoce por la actividad institucional P25 (segmento AI de la estructura del año).</summary>
        private Func<string, bool> ReglaContraparte(int ejercicio)
        {
            var ai = _estructuraRepo.ObtenerEstructura(ejercicio).FirstOrDefault(s => s.Abreviatura == "AI");
            int ini = ai == null ? 15 : ai.Posicion - 1, lon = ai == null ? 3 : ai.Longitud;
            return c => c != null && c.Length >= ini + lon && c.Substring(ini, lon).ToUpperInvariant() == "P25";
        }

        private static Dictionary<string, SaldoClave> CargarSaldos(SqlConnection db, SqlTransaction tx, IEnumerable<string> claves, int ejercicio, bool bloquear)
        {
            var lista = claves.Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
            var res = new Dictionary<string, SaldoClave>(StringComparer.OrdinalIgnoreCase);
            if (lista.Count == 0) return res;
            var filas = db.Query("SELECT Id, ClavePresupuestal, " + ColsSql + " FROM dbo.presupuestocalendarizado" + (bloquear ? " WITH (UPDLOCK, HOLDLOCK)" : "") +
                                 " WHERE ClavePresupuestal IN @lista AND (Ejercicio = @ejercicio OR Ejercicio IS NULL)", new { lista, ejercicio }, tx);
            foreach (IDictionary<string, object> f in filas)
            {
                var s = new SaldoClave { Id = (int)f["Id"], Clave = (string)f["ClavePresupuestal"] };
                for (int i = 0; i < 13; i++) s.Meses[i] = f[Col[i]] == null ? 0 : Convert.ToDecimal(f[Col[i]]);
                res[s.Clave] = s;
            }
            if (res.Count == 0) return res;
            var ids = res.Values.Select(s => s.Id).ToList();
            var porId = res.Values.ToDictionary(s => s.Id);
            // Lo ministrado por mes sale del detalle por clave de las ministraciones registradas (script 15)
            foreach (var m in db.Query("SELECT PresupuestoCalendarizadoId AS Id, ClavePresupuestal, CAST(Mes AS INT) AS Mes, Ministrado AS Importe " +
                                       "FROM dbo.vw_ministrado_clave_mes WHERE PresupuestoCalendarizadoId IN @ids AND Ejercicio = @ejercicio", new { ids, ejercicio }, tx))
            {
                SaldoClave s = null;
                if (m.Id != null) porId.TryGetValue((int)m.Id, out s);
                if (s == null && m.ClavePresupuestal != null) res.TryGetValue((string)m.ClavePresupuestal, out s);
                int mes = (int)m.Mes;
                if (s != null && mes >= 1 && mes <= 12) s.Ministrado[mes] += (decimal)m.Importe;
            }
            return res;
        }

        /// <summary>Suma el delta a la clave (índice 0 = por liberar) y verifica que nada quede en negativo.</summary>
        private static void AplicarDelta(SqlConnection db, SqlTransaction tx, int pid, decimal[] d, decimal aumentos, decimal disminuciones)
        {
            var p = new DynamicParameters();
            p.Add("pid", pid); p.Add("aum", aumentos); p.Add("dis", disminuciones);
            p.Add("lib", d.Skip(1).Sum());
            var set = new List<string>();
            for (int i = 0; i < 13; i++) { p.Add("d" + i, d[i]); set.Add(Col[i] + " = ISNULL(" + Col[i] + ", 0) + @d" + i); }
            db.Execute("UPDATE dbo.presupuestocalendarizado SET " + string.Join(", ", set) +
                       ", Liberado = ISNULL(Liberado, 0) + @lib, Aumentos = ISNULL(Aumentos, 0) + @aum, Disminuciones = ISNULL(Disminuciones, 0) + @dis WHERE Id = @pid", p, tx);
            var neg = db.QuerySingle("SELECT ClavePresupuestal, " + ColsSql + " FROM dbo.presupuestocalendarizado WHERE Id = @pid", new { pid }, tx) as IDictionary<string, object>;
            Func<int, decimal> v = i => neg[Col[i]] == null ? 0m : Convert.ToDecimal(neg[Col[i]]);
            if (v(0) < 0) throw new ArgumentException("La clave " + neg["ClavePresupuestal"] + " quedaría en negativo en el por liberar.");
            decimal acum = 0;
            for (int i = 1; i < 13; i++)
            {
                acum += v(i);
                if (AdecuacionCalculo.SaldoAcumulado ? acum < 0 : v(i) < 0)
                    throw new ArgumentException("La clave " + neg["ClavePresupuestal"] + " quedaría en negativo " +
                        (AdecuacionCalculo.SaldoAcumulado ? "acumulado a " : "en ") + AdecuacionCalculo.NombreMes[i] + ".");
            }
        }

        private static void InsertarAfectacion(SqlConnection db, SqlTransaction tx, int pid, int adecId, int movId, string etapa, string estado,
                                               decimal[] d, decimal aumentos, decimal disminuciones, int? usuarioId)
        {
            var p = new DynamicParameters();
            p.Add("pid", pid); p.Add("adecId", adecId); p.Add("movId", movId); p.Add("etapa", etapa); p.Add("estado", estado);
            p.Add("aum", aumentos); p.Add("dis", disminuciones); p.Add("usuarioId", usuarioId);
            p.Add("aplicado", estado == "APLICADO");
            for (int i = 0; i < 13; i++) p.Add("d" + i, d[i]);
            db.Execute("INSERT INTO dbo.presupuesto_afectaciones (PresupuestoCalendarizadoId, AdecuacionId, MovimientoId, Etapa, Estado, " + ColsSql +
                       ", Aumentos, Disminuciones, FechaAplicacion, UsuarioId) VALUES (@pid, @adecId, @movId, @etapa, @estado, " +
                       string.Join(", ", Enumerable.Range(0, 13).Select(i => "@d" + i)) +
                       ", @aum, @dis, CASE WHEN @aplicado = 1 THEN SYSDATETIME() END, @usuarioId)", p, tx);
        }

        private static int EstatusDe(SqlConnection db, SqlTransaction tx, int id)
        {
            int? e = db.ExecuteScalar<int?>("SELECT EstatusId FROM dbo.adecuaciones WITH (UPDLOCK) WHERE Id = @id", new { id }, tx);
            if (!e.HasValue) throw new ArgumentException("La adecuación no existe.");
            return e.Value;
        }

        private static AdecuacionGuardarDto Leer(SqlConnection db, SqlTransaction tx, int id)
        {
            var dto = db.QuerySingle<AdecuacionGuardarDto>(@"
                SELECT a.Id, a.OficioId, ISNULL(a.Ejercicio, YEAR(a.FechaSolicitud)) AS Ejercicio, t.Clave AS TipoClave, a.NumSolicitud,
                       a.FechaSolicitud AS Fecha, ISNULL(a.MontoTotal, 0) AS Total, a.Concepto, a.Origen, a.CancelacionId
                FROM dbo.adecuaciones a LEFT JOIN dbo.cat_adecuacion_tipo t ON t.Id = a.TipoId WHERE a.Id = @id", new { id }, tx);
            var movs = db.Query<dynamic>(@"
                SELECT Id, Secuencia, ClavePresupuestal, OperacionId, MontoTotal, PresupuestoCalendarizadoId, EsContraparte, EsClaveNueva
                FROM dbo.adecuacionmovimientos WHERE AdecuacionId = @id ORDER BY Secuencia, Id", new { id }, tx).ToList();
            var cal = db.Query<dynamic>(@"
                SELECT c.MovimientoId, c.MesDe, c.MesAl, c.ImporteMes FROM dbo.adecuacion_calendario c
                JOIN dbo.adecuacionmovimientos m ON m.Id = c.MovimientoId WHERE m.AdecuacionId = @id ORDER BY c.MovimientoId, c.Linea", new { id }, tx)
                .GroupBy(c => (int)c.MovimientoId).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var m in movs)
            {
                List<dynamic> lineas;
                cal.TryGetValue((int)m.Id, out lineas);
                dto.Movimientos.Add(new MovimientoAdecuacion
                {
                    Secuencia = m.Secuencia ?? 0, Clave = m.ClavePresupuestal, Operacion = m.OperacionId ?? 0, Importe = m.MontoTotal ?? 0m,
                    PresupuestoId = m.PresupuestoCalendarizadoId, EsContraparte = m.EsContraparte, EsClaveNueva = m.EsClaveNueva,
                    Calendario = (lineas ?? new List<dynamic>()).Select(l => new LineaCalendario { MesDe = (byte)l.MesDe, MesAl = (byte)l.MesAl, ImporteMes = (decimal)l.ImporteMes }).ToList()
                });
            }
            return dto;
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

        private class FilaAfectacion
        {
            public int Id { get; set; }
            public int PresupuestoCalendarizadoId { get; set; }
            public int AdecuacionId { get; set; }
            public string Etapa { get; set; }
            public string Estado { get; set; }
            public decimal PorLiberar { get; set; }
            public decimal Enero { get; set; } public decimal Febrero { get; set; } public decimal Marzo { get; set; } public decimal Abril { get; set; }
            public decimal Mayo { get; set; } public decimal Junio { get; set; } public decimal Julio { get; set; } public decimal Agosto { get; set; }
            public decimal Septiembre { get; set; } public decimal Octubre { get; set; } public decimal Noviembre { get; set; } public decimal Diciembre { get; set; }
            public decimal Aumentos { get; set; }
            public decimal Disminuciones { get; set; }
            public DateTime? FechaAplicacion { get; set; }
            public DateTime? FechaReversion { get; set; }
            public string NumSolicitud { get; set; }
            public string NumOficio { get; set; }
            public string TipoClave { get; set; }
            public int EstatusId { get; set; }
            public DateTime FechaAdecuacion { get; set; }
            public decimal[] Vector()
            {
                return new[] { PorLiberar, Enero, Febrero, Marzo, Abril, Mayo, Junio, Julio, Agosto, Septiembre, Octubre, Noviembre, Diciembre };
            }
        }
    }

    /// <summary>La adecuación no pasa las validaciones; lleva el detalle para mostrarlo en pantalla.</summary>
    public class AdecuacionInvalidaException : Exception
    {
        public ResultadoCalculo Resultado { get; private set; }
        public AdecuacionInvalidaException(ResultadoCalculo r)
            : base("La adecuación tiene " + r.Errores.Count + " observación(es) que impiden aplicarla.") { Resultado = r; }
    }

    /// <summary>El usuario no tiene la facultad para la acción (el controlador responde 403).</summary>
    public class SinFacultadException : Exception
    {
        public SinFacultadException(string mensaje) : base(mensaje) { }
    }
}
