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
    /// API de ministraciones capturadas desde el volante (búsqueda de claves por enlace y oficio, registro, cancelación).
    /// Todas las acciones piden sesión y el permiso de ministraciones; cada cambio queda en la bitácora.
    /// Las rutas anteriores de api/Ministraciones se conservan, pero la pantalla nueva ya no las usa.
    /// </summary>
    [RoutePrefix("api/ministraciones/motor")]
    public class MinistracionMotorController : ApiController
    {
        private readonly MinistracionMotorService _motor = new MinistracionMotorService();

        private static int? UsuarioId()
        {
            var s = HttpContext.Current?.Session;
            return s == null || s["UsuarioId"] == null ? (int?)null : Convert.ToInt32(s["UsuarioId"]);
        }

        /// <summary>Mismo permiso que la tarjeta del menú (VerMinistraciones) o rol Administrador.</summary>
        private static bool TienePermiso()
        {
            var s = HttpContext.Current?.Session;
            if (s == null || s["UsuarioId"] == null) return false;
            if (s["UsuarioRol"] != null && s["UsuarioRol"].ToString() == "Administrador") return true;
            return s["VerMinistraciones"] is bool && (bool)s["VerMinistraciones"];
        }

        private IHttpActionResult SinAcceso()
        {
            if (!UsuarioId().HasValue) return Content(HttpStatusCode.Unauthorized, "La sesión expiró. Vuelva a iniciar sesión.");
            return Content(HttpStatusCode.Forbidden, new { mensaje = "Su usuario no tiene permiso de ministraciones." });
        }

        /// <param name="id">Id de la ministración: el movimiento queda en su historial.</param>
        private static void Log(string accion, string detalle, int? id = null, string folio = null)
        {
            try
            {
                var u = UsuarioId();
                if (u.HasValue) new UsuarioRepository().RegistrarLog(u.Value, "Ministraciones", accion, detalle, id.HasValue ? "MINISTRACION" : null, id, folio);
            }
            catch { /* el log no debe detener la operación */ }
        }

        private IHttpActionResult Ejecutar(Func<object> accion)
        {
            if (!TienePermiso()) return SinAcceso();
            try { return Ok(accion()); }
            catch (MinistracionInvalidaException ex) { return Content(HttpStatusCode.BadRequest, new { mensaje = ex.Message, ministracion = ex.Ministracion }); }
            catch (ArgumentException ex) { return Content(HttpStatusCode.BadRequest, new { mensaje = ex.Message }); }
            catch (Exception ex) { return InternalServerError(ex); }
        }

        // ---------------------------------------------------------------- Consultas
        [HttpGet, Route("lista")]
        public IHttpActionResult Lista(int ejercicio, int? mes = null, int? estatus = null, string tipoFolio = null, string texto = null)
        { return Ejecutar(() => _motor.Listar(ejercicio, mes, estatus, tipoFolio, texto)); }

        [HttpGet, Route("{id:int}")]
        public IHttpActionResult Obtener(int id)
        {
            return Ejecutar(() =>
            {
                var m = _motor.Obtener(id, true);
                if (m == null) throw new ArgumentException("La ministración no existe.");
                return m;
            });
        }

        [HttpGet, Route("fuentes")]
        public IHttpActionResult Fuentes(int ejercicio) { return Ejecutar(() => _motor.Fuentes(ejercicio)); }

        /// <summary>Catálogo de Programa Fondo del año (para la descripción de cada renglón del volante).</summary>
        [HttpGet, Route("fondos")]
        public IHttpActionResult Fondos(int ejercicio) { return Ejecutar(() => _motor.Fondos(ejercicio)); }

        [HttpGet, Route("tipos")]
        public IHttpActionResult Tipos(int ejercicio) { return Ejecutar(() => _motor.TiposUsados(ejercicio)); }

        /// <summary>Por enlace: lo calendarizado del mes, lo ministrado y lo que falta.</summary>
        [HttpGet, Route("resumen-mes")]
        public IHttpActionResult ResumenMes(int ejercicio, int mes) { return Ejecutar(() => _motor.ResumenMes(ejercicio, mes)); }

        // ---------------------------------------------------------------- Captura
        /// <summary>Busca las claves de cada renglón con lo disponible del mes del oficio; no guarda nada.</summary>
        [HttpPost, Route("buscar")]
        public IHttpActionResult Buscar([FromBody] MinistracionDto dto) { return Ejecutar(() => _motor.Buscar(dto)); }

        /// <summary>Guarda como borrador (no necesita cuadrar).</summary>
        [HttpPost, Route("guardar")]
        public IHttpActionResult Guardar([FromBody] MinistracionDto dto)
        {
            return Ejecutar(() =>
            {
                var r = _motor.Guardar(dto, false, UsuarioId());
                Log("GuardarBorrador", "Folio " + r.Folio + " (Id " + r.Id + "), " + r.Importe.ToString("C2", MinistracionCalculo.Mx), r.Id, r.Folio);
                return r;
            });
        }

        /// <summary>Guarda y registra: solo si cada renglón y el total cuadran al centavo.</summary>
        [HttpPost, Route("registrar")]
        public IHttpActionResult GuardarYRegistrar([FromBody] MinistracionDto dto)
        {
            return Ejecutar(() =>
            {
                var r = _motor.Guardar(dto, true, UsuarioId());
                Log("Registrar", "Folio " + r.Folio + " (Id " + r.Id + "), " + r.Importe.ToString("C2", MinistracionCalculo.Mx) + ", " +
                    r.Renglones.Sum(x => x.Claves.Count) + " claves, oficio " + r.NumOficio, r.Id, r.Folio);
                return r;
            });
        }

        [HttpPost, Route("{id:int}/registrar")]
        public IHttpActionResult Registrar(int id)
        {
            return Ejecutar(() =>
            {
                var r = _motor.Registrar(id, UsuarioId());
                Log("Registrar", "Folio " + r.Folio + " (Id " + id + "), " + r.Importe.ToString("C2", MinistracionCalculo.Mx), id, r.Folio);
                return r;
            });
        }

        // También por POST: en algunos IIS (WebDAV) el verbo DELETE da 405
        [HttpDelete, Route("{id:int}")]
        [HttpPost, Route("{id:int}/eliminar")]
        public IHttpActionResult Eliminar(int id)
        {
            return Ejecutar(() =>
            {
                _motor.EliminarBorrador(id);
                Log("EliminarBorrador", "Id " + id, id);
                return new { id };
            });
        }

        [HttpPost, Route("{id:int}/cancelar")]
        public IHttpActionResult Cancelar(int id, [FromBody] CancelarMinistracionRequest req)
        {
            return Ejecutar(() =>
            {
                var r = _motor.Cancelar(id, req, UsuarioId());
                bool parcial = req != null && req.Claves != null && req.Claves.Any(c => c.Importe != 0);
                Log(parcial ? "CancelarParcial" : "Cancelar", "Folio " + r.Folio + " (Id " + id + ")" +
                    (parcial ? ", " + req.Claves.Count(c => c.Importe != 0) + " clave(s), " + req.Claves.Sum(c => c.Importe).ToString("C2", MinistracionCalculo.Mx) : "") +
                    ". Motivo: " + req.Motivo, id, r.Folio);
                return r;
            });
        }

        /// <summary>Corrige el folio (número de ministración) mal capturado sin tocar nada más. Solo Administrador.</summary>
        [HttpPost, Route("{id:int}/corregir-folio")]
        public IHttpActionResult CorregirFolio(int id, [FromBody] CorregirFolioRequest req)
        {
            var s = System.Web.HttpContext.Current?.Session;
            if (s != null && s["UsuarioId"] != null && (s["UsuarioRol"] == null || s["UsuarioRol"].ToString() != "Administrador"))
                return Content(HttpStatusCode.Forbidden, new { mensaje = "Solo el Administrador puede corregir el folio de una ministración." });
            return Ejecutar(() =>
            {
                var r = _motor.CorregirFolio(id, req);
                Log("CorregirFolio", "Folio " + r.Anterior + " → " + r.Folio + " (Id " + id + ")" +
                    (r.CancelacionesActualizadas > 0 ? ", " + r.CancelacionesActualizadas + " registro(s) ligados (cancelaciones/gastos) con el folio nuevo" : "") +
                    ". Motivo: " + req.Motivo, id, r.Folio);
                return r;
            });
        }

        // ---------------------------------------------------------------- Volante (PDF escaneado)
        [HttpPost, Route("{id:int}/volante")]
        public async Task<IHttpActionResult> SubirVolante(int id)
        {
            if (!TienePermiso()) return SinAcceso();
            try
            {
                var datos = _motor.DatosVolante(id);
                if (!Request.Content.IsMimeMultipartContent()) throw new ArgumentException("Envíe el PDF como formulario (multipart).");
                var provider = await Request.Content.ReadAsMultipartAsync(new MultipartMemoryStreamProvider());
                var parte = provider.Contents.FirstOrDefault(c => c.Headers.ContentDisposition != null && !string.IsNullOrEmpty(c.Headers.ContentDisposition.FileName));
                if (parte == null) throw new ArgumentException("No se recibió ningún archivo.");
                var bytes = await parte.ReadAsByteArrayAsync();
                if (bytes.Length == 0) throw new ArgumentException("El archivo está vacío.");
                if (bytes.Length > 15 * 1024 * 1024) throw new ArgumentException("El archivo pasa de 15 MB.");
                if (!(bytes.Length > 4 && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F')) throw new ArgumentException("El archivo no es un PDF.");

                string carpeta = "~/Uploads/Ministraciones/" + datos.Item2 + "/";
                string nombre = string.Join("_", datos.Item3.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)) + ".pdf";
                string fisica = HttpContext.Current.Server.MapPath(carpeta);
                Directory.CreateDirectory(fisica);
                File.WriteAllBytes(Path.Combine(fisica, nombre), bytes);
                _motor.GuardarVolante(id, carpeta.Substring(2) + nombre);
                Log("SubirVolante", "Folio " + datos.Item3 + " (Id " + id + ")", id, datos.Item3);
                return Ok(new { id, archivo = nombre });
            }
            catch (ArgumentException ex) { return Content(HttpStatusCode.BadRequest, new { mensaje = ex.Message }); }
            catch (Exception ex) { return InternalServerError(ex); }
        }

        [HttpGet, Route("{id:int}/volante")]
        public IHttpActionResult VerVolante(int id)
        {
            if (!TienePermiso()) return SinAcceso();
            try
            {
                var datos = _motor.DatosVolante(id);
                if (string.IsNullOrWhiteSpace(datos.Item1)) return Content(HttpStatusCode.NotFound, new { mensaje = "La ministración no tiene el volante escaneado." });
                string fisica = HttpContext.Current.Server.MapPath("~/" + datos.Item1.TrimStart('~', '/'));
                if (!File.Exists(fisica)) return Content(HttpStatusCode.NotFound, new { mensaje = "No se encontró el archivo " + datos.Item1 + " en el servidor." });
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
