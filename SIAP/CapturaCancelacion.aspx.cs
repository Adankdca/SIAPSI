using System;

namespace SIAP
{
    public partial class CapturaCancelacion : System.Web.UI.Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            // Sin sesión: al Login. Sin permiso de ministraciones: al Menú.
            Seguridad.Requerir(this, "VerCancelaciones");
        }
    }
}
