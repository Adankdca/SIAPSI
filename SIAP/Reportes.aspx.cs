using System;

namespace SIAP
{
    public partial class Reportes : System.Web.UI.Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            // Solo pide sesión; cada reporte se muestra según el permiso del usuario.
            Seguridad.Requerir(this);
        }

        protected bool Puede(string permiso)
        {
            return Seguridad.EsAdministrador(this) || (Session[permiso] is bool && (bool)Session[permiso]);
        }
    }
}
