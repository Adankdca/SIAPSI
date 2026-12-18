using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Web;
using System.Web.Http;
using SIAP.Models;
using SIAP.Repositories;
using SIAP.Services.Ministraciones;
using SIAP.Services.Reportes;

namespace SIAP.Controllers
{
    /// <summary>
    /// Reportes. Piden sesión y permiso de ministraciones o de presupuesto (o rol Administrador).
    ///   GET  api/reportes/analitico-ministraciones?ejercicio=2026  datos del analítico de ministraciones y claves
    ///   POST api/reportes/excel                                    Excel de la tabla que está en pantalla
    /// </summary>
    [RoutePrefix("api/reportes")]
    public class ReportesController : ApiController
    {
        private static bool TienePermiso()
        {
            var s = HttpContext.Current?.Session;
            if (s == null || s["UsuarioId"] == null) return false;
            if (s["UsuarioRol"] != null && s["UsuarioRol"].ToString() == "Administrador") return true;
            return (s["VerMinistraciones"] is bool && (bool)s["VerMinistraciones"]) || (s["VerPresupuesto"] is bool && (bool)s["VerPresupuesto"]);
        }

        private IHttpActionResult SinAcceso()
        {
            var s = HttpContext.Current?.Session;
            if (s == null || s["UsuarioId"] == null) return Content(HttpStatusCode.Unauthorized, "La sesión expiró. Vuelva a iniciar sesión.");
            return Content(HttpStatusCode.Forbidden, new { mensaje = "Su usuario no tiene permiso para ver reportes." });
        }

        [HttpGet, Route("analitico-ministraciones")]
        public IHttpActionResult AnaliticoMinistraciones(int ejercicio)
        {
            if (!TienePermiso()) return SinAcceso();
            try { return Ok(new MinistracionMotorService().Analitico(ejercicio)); }
            catch (Exception ex) { return InternalServerError(ex); }
        }

        [HttpPost, Route("excel")]
        public IHttpActionResult Excel([FromBody] ReporteTablaDto tabla)
        {
            if (!TienePermiso()) return SinAcceso();
            if (tabla == null) return Content(HttpStatusCode.BadRequest, new { mensaje = "No llegó la tabla." });
            try
            {
                var s = HttpContext.Current.Session;
                string usuario = s["UsuarioNombre"] as string;
                byte[] bytes = new ReporteTablaService().Excel(tabla, usuario);
                try { new UsuarioRepository().RegistrarLog(Convert.ToInt32(s["UsuarioId"]), "Reportes", "Excel", tabla.Titulo + " · " + tabla.Filas.Count + " renglones"); }
                catch { }
                var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
                resp.Content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
                resp.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "Reporte.xlsx" };
                return ResponseMessage(resp);
            }
            catch (Exception ex) { return InternalServerError(ex); }
        }
    }
}
