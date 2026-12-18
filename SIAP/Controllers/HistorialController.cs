using System;
using System.Linq;
using System.Net;
using System.Web;
using System.Web.Http;
using SIAP.Repositories;

namespace SIAP.Controllers
{
    /// <summary>
    /// Historial de movimientos de un documento (quién hizo cada movimiento y cuándo), tomado de la bitácora.
    ///   GET api/historial/ADECUACION/15   GET api/historial/MINISTRACION/8   GET api/historial/CANCELACION/3
    /// Pide sesión y el permiso del módulo del documento.
    /// </summary>
    [RoutePrefix("api/historial")]
    public class HistorialController : ApiController
    {
        [HttpGet, Route("{entidad}/{id:int}")]
        public IHttpActionResult Get(string entidad, int id)
        {
            var s = HttpContext.Current?.Session;
            if (s == null || s["UsuarioId"] == null) return Content(HttpStatusCode.Unauthorized, "La sesión expiró. Vuelva a iniciar sesión.");
            entidad = (entidad ?? "").Trim().ToUpperInvariant();
            string permiso = entidad == "ADECUACION" ? "VerAdecuaciones" : entidad == "MINISTRACION" ? "VerMinistraciones" : entidad == "CANCELACION" ? "VerCancelaciones" : null;
            if (permiso == null) return Content(HttpStatusCode.BadRequest, new { mensaje = "Documento no válido." });
            bool admin = s["UsuarioRol"] != null && s["UsuarioRol"].ToString() == "Administrador";
            object v = s[permiso] ?? (permiso == "VerCancelaciones" ? s["VerMinistraciones"] : null);
            if (!admin && !(v is bool && (bool)v)) return Content(HttpStatusCode.Forbidden, new { mensaje = "Su usuario no tiene permiso para ver este historial." });
            try
            {
                return Ok(new UsuarioRepository().Historial(entidad, id).Select(x => new
                {
                    x.Fecha, Usuario = x.NombreUsuario ?? ("Usuario " + x.UsuarioId), x.Accion, x.Detalle, x.Documento, x.Ip
                }));
            }
            catch (Exception ex) { return InternalServerError(ex); }
        }
    }
}
