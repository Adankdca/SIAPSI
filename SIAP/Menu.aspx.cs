using System;
using System.Text;
using System.Web;

namespace SIAP
{
    public partial class Menu : System.Web.UI.Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            // Sin sesión: al Login con aviso de sesión expirada. Sin permiso: al Menú.
            Seguridad.Requerir(this);
        }

        protected bool EsAdmin { get { return Seguridad.EsAdministrador(this); } }

        /// <summary>Permiso de la sesión (VerPresupuesto, VerMinistraciones...). El Administrador ve todo.</summary>
        protected bool Puede(string permiso)
        {
            return EsAdmin || (Session[permiso] is bool && (bool)Session[permiso]);
        }

        protected string Nombre
        {
            get { var n = Session["UsuarioNombre"] as string; return string.IsNullOrWhiteSpace(n) ? "Usuario" : n.Trim(); }
        }

        protected string Rol { get { return Session["UsuarioRol"] != null ? Session["UsuarioRol"].ToString() : ""; } }

        protected string Iniciales
        {
            get
            {
                var partes = Nombre.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                return (partes.Length == 0 ? "U" : partes[0].Substring(0, 1) + (partes.Length > 1 ? partes[1].Substring(0, 1) : "")).ToUpperInvariant();
            }
        }

        protected string Saludo
        {
            get { int h = DateTime.Now.Hour; return h < 12 ? "Buenos días" : h < 19 ? "Buenas tardes" : "Buenas noches"; }
        }

        /// <summary>Un módulo del menú. Vacío si el usuario no tiene permiso.</summary>
        protected string Modulo(bool visible, string url, string icono, string titulo, string descripcion, string etiqueta = null)
        {
            if (!visible) return "";
            var t = HttpUtility.HtmlEncode(titulo);
            var d = HttpUtility.HtmlEncode(descripcion);
            if (string.IsNullOrEmpty(url))
                return "<div class=\"sm-mod sm-off\" aria-disabled=\"true\"><span class=\"sm-ico\"><i class=\"fa-solid " + icono + "\"></i></span>" +
                       "<span class=\"sm-txt\"><b>" + t + "</b><small>" + d + "</small></span><span class=\"sm-etq\">" + HttpUtility.HtmlEncode(etiqueta ?? "Próximamente") + "</span></div>";
            return "<a class=\"sm-mod\" href=\"" + url + "\"><span class=\"sm-ico\"><i class=\"fa-solid " + icono + "\"></i></span>" +
                   "<span class=\"sm-txt\"><b>" + t + "</b><small>" + d + "</small></span><i class=\"fa-solid fa-chevron-right sm-ir\"></i></a>";
        }

        /// <summary>Una sección con sus módulos; no se muestra si el usuario no ve ninguno.</summary>
        protected string Seccion(string titulo, params string[] modulos)
        {
            var sb = new StringBuilder();
            foreach (var m in modulos) sb.Append(m);
            if (sb.Length == 0) return "";
            return "<section class=\"sm-seccion\"><h2 class=\"sm-sec-t\"><span>" + HttpUtility.HtmlEncode(titulo) + "</span></h2><div class=\"sm-grid\">" + sb + "</div></section>";
        }
    }
}
