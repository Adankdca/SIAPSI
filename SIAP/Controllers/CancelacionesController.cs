using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;
using System.Web.Http;
using SIAP.Models;
using SIAP.Repositories;
using SIAP.Services.Ministraciones;

namespace SIAP.Controllers
{
    /// <summary>
    /// Cancelaciones de ministración (documento OM). Piden sesión y permiso de ministraciones (o Administrador);
    /// cada cambio queda en la bitácora ("Cancelaciones").
    ///   GET  lista?ejercicio=&amp;estatus=&amp;texto=     GET {id}     GET disponibles?ejercicio=&amp;adecuacionId=
    ///   GET  saldos?clave=&amp;ejercicio=                POST revisar  POST leer-pdf (multipart)   POST guardar
    ///   POST {id}/tramite   POST {id}/registrar   POST {id}/cancelar   GET {id}/pdf
    /// </summary>
    [RoutePrefix("api/cancelaciones")]
    public class CancelacionesController : ApiController
    {
        private readonly CancelacionMinistracionService _srv = new CancelacionMinistracionService();

        private static int? UsuarioId()
        {
            var s = HttpContext.Current?.Session;
            return s == null || s["UsuarioId"] == null ? (int?)null : Convert.ToInt32(s["UsuarioId"]);
        }

        private static bool EsAdmin()
        {
            var s = HttpContext.Current?.Session;
            return s != null && s["UsuarioRol"] != null && s["UsuarioRol"].ToString() == "Administrador";
        }

        private static bool TienePermiso()
        {
            var s = HttpContext.Current?.Session;
            if (s == null || s["UsuarioId"] == null) return false;
            // Permiso propio del módulo (script 18); si la sesión es anterior, el de ministraciones
            object v = s["VerCancelaciones"] ?? s["VerMinistraciones"];
            return EsAdmin() || (v is bool && (bool)v);
        }

        private IHttpActionResult SinAcceso()
        {
            if (!UsuarioId().HasValue) return Content(HttpStatusCode.Unauthorized, "La sesión expiró. Vuelva a iniciar sesión.");
            return Content(HttpStatusCode.Forbidden, new { mensaje = "Su usuario no tiene permiso de cancelaciones de ministración." });
        }

        /// <param name="id">Id de la cancelación: el movimiento queda en su historial.</param>
        private static void Log(string accion, string detalle, int? id = null, string documento = null)
        {
            try { var u = UsuarioId(); if (u.HasValue) new UsuarioRepository().RegistrarLog(u.Value, "Cancelaciones", accion, detalle, id.HasValue ? "CANCELACION" : null, id, documento); }
            catch { }
        }

        private IHttpActionResult Ejecutar(Func<object> accion)
        {
            if (!TienePermiso()) return SinAcceso();
            try { return Ok(accion()); }
            catch (ArgumentException ex) { return Content(HttpStatusCode.BadRequest, new { mensaje = ex.Message }); }
            catch (UnauthorizedAccessException ex)
            {
                return Content(HttpStatusCode.InternalServerError, new { mensaje = "El servidor no tiene permiso de escribir en la carpeta Uploads/Cancelaciones. Dé permiso de escritura al usuario del sitio en IIS. Detalle: " + ex.Message });
            }
            catch (Exception ex) { return Content(HttpStatusCode.InternalServerError, new { mensaje = "Error: " + ex.Message }); }
        }

        [HttpGet, Route("lista")]
        public IHttpActionResult Lista(int ejercicio, int? estatus = null, string texto = null) { return Ejecutar(() => _srv.Listar(ejercicio, estatus, texto)); }

        [HttpGet, Route("disponibles")]
        public IHttpActionResult Disponibles(int ejercicio, int? adecuacionId = null) { return Ejecutar(() => _srv.Disponibles(ejercicio, adecuacionId)); }

        [HttpGet, Route("saldos")]
        public IHttpActionResult Saldos(string clave, int ejercicio) { return Ejecutar(() => _srv.Saldos(clave, ejercicio)); }

        [HttpGet, Route("{id:int}")]
        public IHttpActionResult Obtener(int id)
        {
            return Ejecutar(() => { var c = _srv.Obtener(id); if (c == null) throw new ArgumentException("La cancelación no existe."); return c; });
        }

        [HttpPost, Route("revisar")]
        public IHttpActionResult Revisar([FromBody] CancelacionDto c) { return Ejecutar(() => _srv.Revisar(c)); }

        /// <summary>Lee el PDF del documento OM, lo deja en una carpeta temporal y devuelve los datos revisados (no guarda).</summary>
        [HttpPost, Route("leer-pdf")]
        public async Task<IHttpActionResult> LeerPdf()
        {
            if (!TienePermiso()) return SinAcceso();
            try
            {
                if (!Request.Content.IsMimeMultipartContent()) throw new ArgumentException("Envíe el PDF como formulario (multipart).");
                var provider = await Request.Content.ReadAsMultipartAsync(new MultipartMemoryStreamProvider());
                var parte = provider.Contents.FirstOrDefault(x => x.Headers.ContentDisposition != null && !string.IsNullOrEmpty(x.Headers.ContentDisposition.FileName));
                if (parte == null) throw new ArgumentException("No se recibió ningún archivo.");
                var bytes = await parte.ReadAsByteArrayAsync();
                if (bytes.Length == 0) throw new ArgumentException("El archivo está vacío.");
                if (bytes.Length > 15 * 1024 * 1024) throw new ArgumentException("El archivo pasa de 15 MB.");
                if (!(bytes.Length > 4 && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F')) throw new ArgumentException("El archivo no es un PDF.");
                CancelacionDto c;
                using (var ms = new MemoryStream(bytes)) c = LectorCancelacionPdf.Leer(ms);
                string tmp = Guid.NewGuid().ToString("N") + ".pdf";
                string carpeta = HttpContext.Current.Server.MapPath("~/Uploads/Cancelaciones/tmp/");
                Directory.CreateDirectory(carpeta);
                File.WriteAllBytes(Path.Combine(carpeta, tmp), bytes);
                c.ArchivoTemporal = tmp;
                var avisosLectura = c.Avisos.ToList();
                if (c.Ejercicio > 0) _srv.Revisar(c);
                c.Avisos.InsertRange(0, avisosLectura.Where(a => !c.Avisos.Contains(a)));
                return Ok(c);
            }
            catch (ArgumentException ex) { return Content(HttpStatusCode.BadRequest, new { mensaje = ex.Message }); }
            catch (Exception ex) { return InternalServerError(ex); }
        }

        [HttpPost, Route("guardar")]
        public IHttpActionResult Guardar([FromBody] CancelacionDto c)
        {
            return Ejecutar(() =>
            {
                if (c == null) throw new ArgumentException("No se recibieron datos.");
                bool existia = c.Id > 0;
                string archivo = null;
                if (!string.IsNullOrWhiteSpace(c.ArchivoTemporal) && System.Text.RegularExpressions.Regex.IsMatch(c.ArchivoTemporal, @"^[0-9a-f]{32}\.pdf$"))
                {
                    string origen = HttpContext.Current.Server.MapPath("~/Uploads/Cancelaciones/tmp/" + c.ArchivoTemporal);
                    if (!File.Exists(origen))
                        throw new ArgumentException("El PDF que se leyó ya no está en la carpeta temporal del servidor (Uploads/Cancelaciones/tmp). Vuelva a subir el PDF y guarde.");
                    {
                        int ej = c.Ejercicio > 0 ? c.Ejercicio : DateTime.Today.Year;
                        string carpeta = "~/Uploads/Cancelaciones/" + ej + "/";
                        string nombre = string.Join("_", (c.NumDocumento ?? "cancelacion").Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)) + ".pdf";
                        string destino = HttpContext.Current.Server.MapPath(carpeta);
                        Directory.CreateDirectory(destino);
                        File.Copy(origen, Path.Combine(destino, nombre), true);
                        try { File.Delete(origen); } catch { }
                        archivo = carpeta.Substring(2) + nombre;
                    }
                }
                var r = _srv.Guardar(c, UsuarioId(), archivo);
                Log(existia ? "Modificar" : "Guardar", r.NumDocumento + " (Id " + r.Id + ") " + r.Renglones.Count + " renglón(es) por " + r.Importe.ToString("C2", System.Globalization.CultureInfo.GetCultureInfo("es-MX")), r.Id, r.NumDocumento);
                return r;
            });
        }

        [HttpPost, Route("{id:int}/tramite")]
        public IHttpActionResult Tramite(int id)
        {
            return Ejecutar(() => { var r = _srv.EnviarATramite(id, UsuarioId()); Log("Tramite", r.NumDocumento + " (Id " + id + ") enviada a trámite", id, r.NumDocumento); return r; });
        }

        [HttpPost, Route("{id:int}/registrar")]
        public IHttpActionResult Registrar(int id)
        {
            return Ejecutar(() => { var r = _srv.Registrar(id, UsuarioId()); Log("Registrar", r.NumDocumento + " (Id " + id + ") registrada", id, r.NumDocumento); return r; });
        }

        [HttpPost, Route("{id:int}/cancelar")]
        public IHttpActionResult Cancelar(int id, [FromBody] CancelarCancelacionRequest req)
        {
            return Ejecutar(() =>
            {
                var r = _srv.Cancelar(id, req == null ? null : req.Motivo, EsAdmin(), UsuarioId());
                Log("Cancelar", r.NumDocumento + " (Id " + id + ") cancelada: " + req.Motivo, id, r.NumDocumento);
                return r;
            });
        }

        /// <summary>
        /// Adjunta (o reemplaza) el PDF del documento OM de una cancelación ya guardada, en cualquier estatus.
        /// Solo guarda el archivo: no lee ni cambia los datos de la cancelación.
        /// </summary>
        [HttpPost, Route("{id:int}/pdf")]
        public async Task<IHttpActionResult> SubirPdf(int id)
        {
            if (!TienePermiso()) return SinAcceso();
            try
            {
                if (!Request.Content.IsMimeMultipartContent()) throw new ArgumentException("Envíe el PDF como formulario (multipart).");
                var provider = await Request.Content.ReadAsMultipartAsync(new MultipartMemoryStreamProvider());
                var parte = provider.Contents.FirstOrDefault(x => x.Headers.ContentDisposition != null && !string.IsNullOrEmpty(x.Headers.ContentDisposition.FileName));
                if (parte == null) throw new ArgumentException("No se recibió ningún archivo.");
                var bytes = await parte.ReadAsByteArrayAsync();
                if (bytes.Length == 0) throw new ArgumentException("El archivo está vacío.");
                if (bytes.Length > 15 * 1024 * 1024) throw new ArgumentException("El archivo pasa de 15 MB.");
                if (!(bytes.Length > 4 && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F')) throw new ArgumentException("El archivo no es un PDF.");
                var d = _srv.DatosPdf(id);
                string carpeta = "~/Uploads/Cancelaciones/" + d.Item1 + "/";
                string nombre = string.Join("_", (d.Item2 ?? ("cancelacion_" + id)).Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)) + ".pdf";
                string destino = HttpContext.Current.Server.MapPath(carpeta);
                Directory.CreateDirectory(destino);
                File.WriteAllBytes(Path.Combine(destino, nombre), bytes);
                string ruta = carpeta.Substring(2) + nombre;
                _srv.GuardarPdf(id, ruta);
                Log("SubirPdf", d.Item2 + " (Id " + id + "): " + ruta, id, d.Item2);
                return Ok(new { Id = id, ArchivoPdf = ruta, Carpeta = destino });
            }
            catch (ArgumentException ex) { return Content(HttpStatusCode.BadRequest, new { mensaje = ex.Message }); }
            catch (UnauthorizedAccessException ex)
            {
                return Content(HttpStatusCode.InternalServerError, new { mensaje = "El servidor no tiene permiso de escribir en la carpeta Uploads/Cancelaciones. Dé permiso de escritura al usuario del sitio en IIS. Detalle: " + ex.Message });
            }
            catch (Exception ex) { return Content(HttpStatusCode.InternalServerError, new { mensaje = "No se guardó el PDF: " + ex.Message }); }
        }

        [HttpGet, Route("{id:int}/pdf")]
        public IHttpActionResult Pdf(int id)
        {
            if (!TienePermiso()) return SinAcceso();
            try
            {
                var d = _srv.DatosPdf(id);
                if (string.IsNullOrWhiteSpace(d.Item3)) return Content(HttpStatusCode.NotFound, new { mensaje = "La cancelación no tiene el PDF del documento." });
                string fisica = HttpContext.Current.Server.MapPath("~/" + d.Item3.TrimStart('~', '/'));
                if (!File.Exists(fisica)) return Content(HttpStatusCode.NotFound, new { mensaje = "No se encontró el archivo " + d.Item3 + " en el servidor." });
                var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(File.ReadAllBytes(fisica)) };
                resp.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
                resp.Content.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("inline") { FileName = Path.GetFileName(fisica) };
                return ResponseMessage(resp);
            }
            catch (ArgumentException ex) { return Content(HttpStatusCode.BadRequest, new { mensaje = ex.Message }); }
            catch (Exception ex) { return InternalServerError(ex); }
        }
    }
}
