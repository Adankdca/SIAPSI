using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using System.Web;
using System.Web.Http;
using SIAP.Models;
using SIAP.Repositories;
using SIAP.Services.Adecuaciones;

namespace SIAP.Controllers
{
    /// <summary>
    /// API del motor de adecuaciones (oficios, captura, trámite, registro, cancelación y saldos).
    /// Todas las acciones piden sesión y el permiso de adecuaciones; cada cambio queda en la bitácora.
    /// Las rutas anteriores de api/adecuaciones se conservan para las pantallas actuales.
    /// </summary>
    [RoutePrefix("api/adecuaciones/motor")]
    public class AdecuacionMotorController : ApiController
    {
        private readonly AdecuacionMotorService _motor = new AdecuacionMotorService();

        private static int? UsuarioId()
        {
            var s = System.Web.HttpContext.Current?.Session;
            return s == null || s["UsuarioId"] == null ? (int?)null : Convert.ToInt32(s["UsuarioId"]);
        }

        /// <summary>Mismo permiso que la pantalla de adecuaciones (VerAdecuaciones) o rol Administrador.</summary>
        private static bool TienePermiso()
        {
            var s = System.Web.HttpContext.Current?.Session;
            if (s == null || s["UsuarioId"] == null) return false;
            if (s["UsuarioRol"] != null && s["UsuarioRol"].ToString() == "Administrador") return true;
            return s["VerAdecuaciones"] is bool && (bool)s["VerAdecuaciones"];
        }

        private IHttpActionResult SinAcceso()
        {
            if (!UsuarioId().HasValue) return Content(HttpStatusCode.Unauthorized, "La sesión expiró. Vuelva a iniciar sesión.");
            return Content(HttpStatusCode.Forbidden, new { mensaje = "Su usuario no tiene permiso de adecuaciones." });
        }

        /// <param name="id">Id de la adecuación: el movimiento queda en su historial.</param>
        private static void Log(string accion, string detalle, int? id = null, string documento = null)
        {
            try
            {
                var u = UsuarioId();
                if (u.HasValue) new UsuarioRepository().RegistrarLog(u.Value, "Adecuaciones", accion, detalle, id.HasValue ? "ADECUACION" : null, id, documento);
            }
            catch { /* el log no debe detener la operación */ }
        }

        /// <summary>Administrador o usuario con la facultad "Cancelar adecuaciones" (en trámite o registradas).</summary>
        private static bool PuedeCancelarAutorizadas()
        {
            var s = System.Web.HttpContext.Current?.Session;
            if (s == null || s["UsuarioId"] == null) return false;
            if (s["UsuarioRol"] != null && s["UsuarioRol"].ToString() == "Administrador") return true;
            return s["CancelarAdecuaciones"] is bool && (bool)s["CancelarAdecuaciones"];
        }

        /// <summary>Ejecuta la acción con sesión obligatoria y convierte los errores en respuestas claras.</summary>
        private IHttpActionResult Ejecutar(Func<object> accion)
        {
            if (!TienePermiso()) return SinAcceso();
            try { return Ok(accion()); }
            catch (AdecuacionInvalidaException ex) { return Content(HttpStatusCode.BadRequest, new { mensaje = ex.Message, validacion = ex.Resultado }); }
            catch (SinFacultadException ex) { return Content(HttpStatusCode.Forbidden, new { mensaje = ex.Message }); }
            catch (ArgumentException ex) { return Content(HttpStatusCode.BadRequest, new { mensaje = ex.Message }); }
            catch (System.Data.SqlClient.SqlException ex) when (ex.Number == 2601 || ex.Number == 2627)
            {
                // Llave duplicada: casi siempre la regla única de NumSolicitud que todavía cuenta las adecuaciones canceladas
                return Content(HttpStatusCode.BadRequest, new
                {
                    mensaje = (ex.Message.IndexOf("adecuaciones", StringComparison.OrdinalIgnoreCase) >= 0
                        ? "La base de datos no deja repetir el número de solicitud aunque la otra adecuación esté cancelada. " +
                          "Ejecute el script 19 (versión corregida) en esta base y vuelva a guardar. "
                        : "La base de datos rechazó un registro repetido. ") + "Detalle: " + ex.Message
                });
            }
            catch (System.Data.SqlClient.SqlException ex)
            {
                return Content(HttpStatusCode.InternalServerError, new { mensaje = "La base de datos rechazó la operación: " + ex.Message });
            }
            catch (Exception ex) { return Content(HttpStatusCode.InternalServerError, new { mensaje = "Error inesperado: " + ex.Message }); }
        }

        // ---------------------------------------------------------------- Oficios
        [HttpGet, Route("oficios")]
        public IHttpActionResult GetOficios(int ejercicio) { return Ejecutar(() => _motor.ListarOficios(ejercicio)); }

        [HttpPost, Route("oficios")]
        public IHttpActionResult GuardarOficio([FromBody] OficioAdecuacionDto oficio)
        {
            return Ejecutar(() =>
            {
                int id = _motor.GuardarOficio(oficio, UsuarioId());
                Log("GuardarOficio", "Oficio " + oficio.NumOficio + " (Id " + id + ")");
                return new { id };
            });
        }

        // ---------------------------------------------------------------- Adecuaciones
        [HttpGet, Route("{id:int}")]
        public IHttpActionResult Get(int id)
        {
            return Ejecutar(() =>
            {
                var a = _motor.Obtener(id);
                if (a == null) throw new ArgumentException("La adecuación no existe.");
                return a;
            });
        }

        /// <summary>Adecuaciones del ejercicio (filtros opcionales: estatus, tipo, texto en solicitud, oficio o clave).</summary>
        [HttpGet, Route("lista")]
        public IHttpActionResult Lista(int ejercicio, int? estatus = null, string tipo = null, string texto = null, DateTime? desde = null, DateTime? hasta = null)
        {
            return Ejecutar(() => _motor.Listar(ejercicio, estatus, tipo, texto, desde, hasta));
        }

        /// <summary>
        /// Reporte en Excel para comparar con el control del área (ADECUACION, OFICIO DE AUTORIZACION, FECHA DE OFICIO,
        /// Fecha adecuación, Mes, Tipo, Tipo (nombre), Total), con los mismos filtros de la pantalla y sin límite de renglones.
        /// </summary>
        [HttpGet, Route("lista/excel")]
        public IHttpActionResult ListaExcel(int ejercicio, int? estatus = null, string tipo = null, string texto = null, DateTime? desde = null, DateTime? hasta = null, string filtros = null)
        {
            if (!TienePermiso()) return SinAcceso();
            try
            {
                var lista = _motor.Listar(ejercicio, estatus, tipo, texto, desde, hasta, sinLimite: true);
                var usuario = System.Web.HttpContext.Current.Session["UsuarioNombre"] as string;
                var bytes = AdecuacionReporteExcel.Generar(lista, ejercicio, filtros, usuario);
                Log("ExcelReporte", "Ejercicio " + ejercicio + ", " + lista.Count + " adecuaciones" + (string.IsNullOrWhiteSpace(filtros) ? "" : " · " + filtros));
                var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
                resp.Content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
                resp.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
                { FileName = "Adecuaciones_" + ejercicio + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".xlsx" };
                return ResponseMessage(resp);
            }
            catch (Exception ex) { return InternalServerError(ex); }
        }

        /// <summary>Búsqueda dinámica de claves (mínimo 3 caracteres de cualquier parte de la clave).</summary>
        [HttpGet, Route("claves")]
        public IHttpActionResult Claves(int ejercicio, string texto) { return Ejecutar(() => _motor.BuscarClaves(ejercicio, texto)); }

        [HttpGet, Route("oficios/{id:int}")]
        public IHttpActionResult GetOficio(int id)
        {
            return Ejecutar(() =>
            {
                var o = _motor.ObtenerOficio(id);
                if (o == null) throw new ArgumentException("El oficio no existe.");
                return o;
            });
        }

        // ---------------------------------------------------------------- Archivos (PDF de la adecuación y carátula del oficio)

        /// <summary>Abre el PDF de la adecuación (el de SIAHE importado o el que se adjuntó en la captura).</summary>
        [HttpGet, Route("{id:int}/pdf")]
        public IHttpActionResult VerPdf(int id)
        {
            if (!TienePermiso()) return SinAcceso();
            return Archivo(_motor.RutaPdf(id), "La adecuación no tiene PDF guardado.");
        }

        /// <summary>Adjunta o reemplaza el PDF de la adecuación (multipart, un archivo). No se permite si está cancelada.</summary>
        [HttpPost, Route("{id:int}/pdf")]
        public async Task<IHttpActionResult> SubirPdf(int id)
        {
            if (!TienePermiso()) return SinAcceso();
            try
            {
                var d = _motor.DatosArchivo(id);
                if (d == null) throw new ArgumentException("La adecuación no existe.");
                if ((int)d.EstatusId == EstatusAdecuacion.Cancelada) throw new ArgumentException("La adecuación está cancelada.");
                var bytes = await LeerPdfSubido();
                string carpeta = "~/Uploads/Oficios/Adecuaciones/" + (int)d.Ejercicio + "/";
                string nombre = NombreArchivo((string)d.NumSolicitud ?? ("Adecuacion_" + id));
                string ruta = Guardar(bytes, carpeta, nombre);
                _motor.GuardarArchivoPdf(id, ruta);
                Log("SubirPdf", "Adecuación Id " + id + ": " + ruta, id, (string)d.NumSolicitud);
                return Ok(new { ruta });
            }
            catch (ArgumentException ex) { return Content(HttpStatusCode.BadRequest, new { mensaje = ex.Message }); }
            catch (Exception ex) { return InternalServerError(ex); }
        }

        /// <summary>Abre la carátula escaneada del oficio de autorización.</summary>
        [HttpGet, Route("oficios/{id:int}/caratula")]
        public IHttpActionResult VerCaratula(int id)
        {
            if (!TienePermiso()) return SinAcceso();
            return Archivo(_motor.RutaCaratula(id), "El oficio no tiene carátula escaneada.");
        }

        [HttpPost, Route("oficios/{id:int}/caratula")]
        public async Task<IHttpActionResult> SubirCaratula(int id)
        {
            if (!TienePermiso()) return SinAcceso();
            try
            {
                var o = _motor.DatosOficio(id);
                if (o == null) throw new ArgumentException("El oficio no existe.");
                var bytes = await LeerPdfSubido();
                string ruta = Guardar(bytes, "~/Uploads/Oficios/Autorizacion/" + (int)o.Ejercicio + "/", NombreArchivo((string)o.NumOficio));
                _motor.GuardarCaratula(id, ruta);
                Log("SubirCaratula", "Oficio " + (string)o.NumOficio + ": " + ruta);
                return Ok(new { ruta });
            }
            catch (ArgumentException ex) { return Content(HttpStatusCode.BadRequest, new { mensaje = ex.Message }); }
            catch (Exception ex) { return InternalServerError(ex); }
        }

        private async Task<byte[]> LeerPdfSubido()
        {
            if (!Request.Content.IsMimeMultipartContent()) throw new ArgumentException("Envíe el PDF como formulario (multipart).");
            var provider = await Request.Content.ReadAsMultipartAsync(new MultipartMemoryStreamProvider());
            var parte = provider.Contents.FirstOrDefault(c => c.Headers.ContentDisposition != null && !string.IsNullOrEmpty(c.Headers.ContentDisposition.FileName));
            if (parte == null) throw new ArgumentException("No se recibió ningún archivo.");
            var bytes = await parte.ReadAsByteArrayAsync();
            if (bytes.Length == 0) throw new ArgumentException("El archivo está vacío.");
            if (bytes.Length > 15 * 1024 * 1024) throw new ArgumentException("El archivo pasa de 15 MB.");
            if (!(bytes.Length > 4 && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F')) throw new ArgumentException("El archivo no es un PDF.");
            return bytes;
        }

        private static string NombreArchivo(string texto)
        {
            return string.Join("_", (texto ?? "archivo").Trim().Split(Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\' }).ToArray(), StringSplitOptions.RemoveEmptyEntries)) + ".pdf";
        }

        /// <summary>Guarda el archivo en la carpeta (ruta virtual ~/...) y devuelve la ruta relativa (Uploads/...).</summary>
        private static string Guardar(byte[] bytes, string carpeta, string nombre)
        {
            string fisica = HttpContext.Current.Server.MapPath(carpeta);
            Directory.CreateDirectory(fisica);
            File.WriteAllBytes(Path.Combine(fisica, nombre), bytes);
            return carpeta.Substring(2) + nombre;
        }

        /// <summary>Devuelve el PDF para verlo en el navegador (pasa por la API: pide sesión y permiso).</summary>
        private IHttpActionResult Archivo(string rutaRelativa, string siNoHay)
        {
            if (string.IsNullOrWhiteSpace(rutaRelativa)) return Content(HttpStatusCode.NotFound, new { mensaje = siNoHay });
            string fisica = HttpContext.Current.Server.MapPath("~/" + rutaRelativa.TrimStart('~', '/'));
            if (!File.Exists(fisica)) return Content(HttpStatusCode.NotFound, new { mensaje = "No se encontró el archivo " + rutaRelativa + " en el servidor." });
            var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(File.ReadAllBytes(fisica)) };
            resp.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            resp.Content.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("inline") { FileName = Path.GetFileName(fisica) };
            return ResponseMessage(resp);
        }

        /// <summary>Lo que hizo la adecuación en cada clave: antes, movimientos y después.</summary>
        [HttpGet, Route("{id:int}/afectaciones")]
        public IHttpActionResult AfectacionesDeAdecuacion(int id)
        {
            return Ejecutar(() =>
            {
                var r = _motor.AfectacionesDeAdecuacion(id);
                if (r == null) throw new ArgumentException("La adecuación no existe.");
                return r;
            });
        }

        /// <summary>Valida sin guardar: errores, avisos y cuánto falta para el total.</summary>
        [HttpPost, Route("validar")]
        public IHttpActionResult Validar([FromBody] AdecuacionGuardarDto dto)
        {
            return Ejecutar(() =>
            {
                if (dto == null) throw new ArgumentException("No se recibieron datos.");
                if (dto.Ejercicio <= 0) dto.Ejercicio = dto.Fecha.Year;
                return _motor.Validar(dto);
            });
        }

        [HttpPost, Route("guardar")]
        public IHttpActionResult Guardar([FromBody] AdecuacionGuardarDto dto)
        {
            return Ejecutar(() =>
            {
                if (dto == null) throw new ArgumentException("No se recibieron datos.");
                bool existia = dto.Id > 0;
                // Importación: el PDF se leyó antes y quedó en un archivo temporal; se pasa a su carpeta al guardar
                string temporal = null;
                if (string.Equals(dto.Origen, "PDF", StringComparison.OrdinalIgnoreCase) && EsToken(dto.ArchivoPdf))
                {
                    temporal = RutaTemporal(dto.ArchivoPdf);
                    dto.ArchivoPdf = null;
                }
                var r = _motor.Guardar(dto, UsuarioId());
                if (temporal != null && File.Exists(temporal))
                {
                    try
                    {
                        string carpeta = "~/Uploads/Oficios/Adecuaciones/" + dto.Ejercicio + "/";
                        string fisica = HttpContext.Current.Server.MapPath(carpeta);
                        Directory.CreateDirectory(fisica);
                        string nombre = string.Join("_", (dto.NumSolicitud ?? ("Adecuacion_" + r.Id)).Split(Path.GetInvalidFileNameChars())) + ".pdf";
                        string destino = Path.Combine(fisica, nombre);
                        if (File.Exists(destino)) File.Delete(destino);
                        File.Move(temporal, destino);
                        _motor.GuardarArchivoPdf(r.Id, carpeta.Substring(2) + nombre);
                    }
                    catch { /* la adecuación ya quedó guardada; el PDF se puede volver a subir */ }
                }
                Log(existia ? "Modificar" : "Guardar", "Adecuación " + dto.NumSolicitud + " (Id " + r.Id + ") " + r.Estatus + (dto.Origen == "PDF" ? " desde PDF" : "") +
                    (dto.CancelacionId.HasValue ? ", usa la cancelación Id " + dto.CancelacionId : ""), r.Id, dto.NumSolicitud);
                if (dto.CancelacionId.HasValue)
                    try
                    {
                        var u = UsuarioId();
                        if (u.HasValue) new UsuarioRepository().RegistrarLog(u.Value, "Cancelaciones", "UsadaPorAdecuacion",
                            "Su recurso lo usa la adecuación " + dto.NumSolicitud + " (Id " + r.Id + ")", "CANCELACION", dto.CancelacionId, dto.NumCancelacion);
                    }
                    catch { }
                return r;
            });
        }

        // ---------------------------------------------------------------- Importación de PDF de SIAHE
        private static bool EsToken(string t) { Guid g; return !string.IsNullOrEmpty(t) && Guid.TryParseExact(t, "N", out g); }
        private static string RutaTemporal(string token)
        {
            string dir = HttpContext.Current.Server.MapPath("~/App_Data/AdecuacionesTmp/");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, token + ".pdf");
        }

        /// <summary>
        /// Lee uno o varios PDF de adecuación (multipart, campo "archivos") y devuelve sus datos para revisarlos.
        /// No guarda nada en la base; cada PDF queda en un archivo temporal hasta que se importe.
        /// </summary>
        [HttpPost, Route("leer-pdf")]
        public async Task<IHttpActionResult> LeerPdf(int ejercicio)
        {
            if (!TienePermiso()) return SinAcceso();
            if (!Request.Content.IsMimeMultipartContent()) return Content(HttpStatusCode.BadRequest, new { mensaje = "Envíe los PDF como formulario (multipart)." });
            try
            {
                int largo = _motor.LargoClave(ejercicio);
                var provider = await Request.Content.ReadAsMultipartAsync(new MultipartMemoryStreamProvider());
                LimpiarTemporales();
                var lista = new List<PdfLeidoDto>();
                foreach (var parte in provider.Contents)
                {
                    string nombre = (parte.Headers.ContentDisposition?.FileName ?? "archivo.pdf").Trim('"');
                    nombre = Path.GetFileName(nombre);
                    var bytes = await parte.ReadAsByteArrayAsync();
                    var item = new PdfLeidoDto { Archivo = nombre };
                    lista.Add(item);
                    if (bytes.Length == 0) continue;
                    if (bytes.Length > 15 * 1024 * 1024) { item.Error = "El archivo pasa de 15 MB."; continue; }
                    if (!(bytes.Length > 4 && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F')) { item.Error = "No es un PDF."; continue; }
                    try
                    {
                        AdecuacionPdfLeida l;
                        using (var ms = new MemoryStream(bytes)) l = LectorAdecuacionPdf.Leer(ms, largo);
                        item.Leido = l.Movimientos.Count > 0 && l.NumSolicitud != null;
                        if (!item.Leido) item.Error = "No parece un formato de adecuación de SIAHE (no se encontró la solicitud o la tabla de movimientos). Si es un documento escaneado, se captura a mano.";
                        item.TipoTexto = l.TipoTexto;
                        item.AvisosLectura = l.Avisos;
                        item.Token = Guid.NewGuid().ToString("N");
                        File.WriteAllBytes(RutaTemporal(item.Token), bytes);
                        item.Adecuacion = new AdecuacionGuardarDto
                        {
                            Ejercicio = ejercicio, TipoClave = l.TipoClave, NumSolicitud = l.NumSolicitud,
                            Fecha = l.Fecha ?? DateTime.MinValue, Total = l.Total ?? 0m, Concepto = l.Concepto,
                            Origen = "PDF", ArchivoPdf = item.Token, EstatusDestino = EstatusAdecuacion.Registrada,
                            Movimientos = l.Movimientos
                        };
                    }
                    catch (Exception ex) { item.Error = "No se pudo leer el PDF: " + ex.Message; }
                }
                Log("LeerPdf", lista.Count + " archivo(s): " + string.Join(", ", lista.Select(x => x.Archivo)));
                return Ok(lista);
            }
            catch (ArgumentException ex) { return Content(HttpStatusCode.BadRequest, new { mensaje = ex.Message }); }
            catch (Exception ex) { return InternalServerError(ex); }
        }

        /// <summary>Valida varias adecuaciones en orden de fecha, como se aplicarían (para la revisión de la importación).</summary>
        [HttpPost, Route("validar-lote")]
        public IHttpActionResult ValidarLote([FromBody] List<AdecuacionGuardarDto> lote)
        {
            return Ejecutar(() => _motor.ValidarLote(lote));
        }

        /// <summary>Borra los PDF temporales de más de un día (lecturas que no se importaron).</summary>
        private static void LimpiarTemporales()
        {
            try
            {
                var dir = new DirectoryInfo(HttpContext.Current.Server.MapPath("~/App_Data/AdecuacionesTmp/"));
                if (!dir.Exists) return;
                foreach (var f in dir.GetFiles("*.pdf").Where(f => f.LastWriteTime < DateTime.Now.AddDays(-1))) f.Delete();
            }
            catch { }
        }

        [HttpPost, Route("{id:int}/tramite")]
        public IHttpActionResult Tramite(int id)
        {
            return Ejecutar(() => { var r = _motor.EnviarATramite(id, UsuarioId()); Log("Tramite", "Adecuación Id " + id + " enviada a trámite", id); return r; });
        }

        [HttpPost, Route("{id:int}/registrar")]
        public IHttpActionResult Registrar(int id)
        {
            return Ejecutar(() => { var r = _motor.Registrar(id, UsuarioId()); Log("Registrar", "Adecuación Id " + id + " registrada", id); return r; });
        }

        /// <summary>Asigna, cambia o quita el oficio de autorización (cualquier estatus; no mueve el presupuesto).</summary>
        [HttpPost, Route("{id:int}/oficio")]
        public IHttpActionResult AsignarOficio(int id, [FromBody] AsignarOficioRequest req)
        {
            return Ejecutar(() =>
            {
                if (req == null) throw new ArgumentException("No se recibieron datos.");
                var num = _motor.AsignarOficio(id, req.NumOficio, req.FechaOficio, UsuarioId());
                Log("AsignarOficio", "Adecuación Id " + id + ": " + (num.Length == 0 ? "sin oficio" : num), id);
                return new { NumOficio = num };
            });
        }

        [HttpPost, Route("cancelar")]
        public IHttpActionResult Cancelar([FromBody] CancelarAdecuacionRequest req)
        {
            return Ejecutar(() =>
            {
                if (req == null) throw new ArgumentException("No se recibieron datos.");
                var r = _motor.Cancelar(req.Id, req.Motivo, UsuarioId(), PuedeCancelarAutorizadas());
                Log("Cancelar", "Adecuación Id " + req.Id + " cancelada: " + req.Motivo, req.Id);
                return r;
            });
        }

        /// <summary>Cancelaciones de ministración cuyo recurso puede usar una adecuación (traspaso compensado o reducción líquida).</summary>
        [HttpGet, Route("cancelaciones-disponibles")]
        public IHttpActionResult CancelacionesDisponibles(int ejercicio, int? adecuacionId = null)
        {
            return Ejecutar(() => new SIAP.Services.Ministraciones.CancelacionMinistracionService().Disponibles(ejercicio, adecuacionId));
        }

        /// <summary>Renglones de una cancelación (ministración, clave, mes e importe) para prorratear su recurso entre las claves que reciben.</summary>
        [HttpGet, Route("cancelacion/{id:int}/origenes")]
        public IHttpActionResult OrigenesCancelacion(int id)
        {
            return Ejecutar(() => _motor.OrigenesDeCancelacion(id));
        }

        /// <summary>
        /// Anula (cancela) una adecuación REGISTRADA: devuelve el recurso a las claves en los mismos meses.
        /// Solo el Administrador o un usuario con la facultad "Cancelar adecuaciones", y sin ministraciones asignadas.
        /// </summary>
        [HttpPost, Route("anular")]
        public IHttpActionResult Anular([FromBody] CancelarAdecuacionRequest req)
        {
            return Ejecutar(() =>
            {
                if (req == null) throw new ArgumentException("No se recibieron datos.");
                var r = _motor.Anular(req.Id, req.Motivo, UsuarioId(), PuedeCancelarAutorizadas());
                Log("Anular", "Adecuación registrada Id " + req.Id + " cancelada (anulada): " + req.Motivo, req.Id);
                return r;
            });
        }

        // ---------------------------------------------------------------- Claves
        /// <summary>Saldo de la clave para la captura: meses, ministrado, disponible y por recibir.</summary>
        [HttpGet, Route("saldo")]
        public IHttpActionResult Saldo(string clave, int ejercicio) { return Ejecutar(() => _motor.Saldo(clave, ejercicio)); }

        /// <summary>Kardex de adecuaciones de la clave.</summary>
        [HttpGet, Route("afectaciones")]
        public IHttpActionResult Afectaciones(string clave) { return Ejecutar(() => _motor.AfectacionesDeClave(clave)); }
    }
}
