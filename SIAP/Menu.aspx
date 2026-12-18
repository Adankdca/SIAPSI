<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="Menu.aspx.cs" Inherits="SIAP.Menu" %>

<!DOCTYPE html>
<html xmlns="http://www.w3.org/1999/xhtml" lang="es">
<head runat="server">
    <meta http-equiv="Content-Type" content="text/html; charset=utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, shrink-to-fit=no" />
    <link rel="icon" type="image/png" href="assets/img/favicon.png" />
    <title>Menú principal | SIAP</title>
    <link href="assets/css/googleapis.css" rel="stylesheet" />
    <link rel="stylesheet" href="https://cdnjs.cloudflare.com/ajax/libs/font-awesome/6.4.0/css/all.min.css" integrity="sha512-iecdLmaskl7CVkqkXNQ/ZH/XLlvWZOJyj7Yy7tcenmpD1ypASozpmT/E0iPtmFIB46ZmdtAc9eNBvH0H/ZpiBw==" crossorigin="anonymous" referrerpolicy="no-referrer" />
    <link href="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.min.css" rel="stylesheet" />
    <link id="pagestyle" href="assets/css/argon-dashboard.css?v=2.0.0" rel="stylesheet" />
    <link href="assets/css/gobierno-theme.css" rel="stylesheet" />
    <link href="assets/css/siap-menu.css?v=1" rel="stylesheet" />
    <script>
        if (sessionStorage.getItem('name') == null) { window.location.href = "Login.aspx"; }
    </script>
    <script src="assets/js/SesionExpirada.js"></script>
</head>
<body class="siap-menu">
    <form id="form1" runat="server">
        <asp:ScriptManager ID="ScriptManager1" runat="server"></asp:ScriptManager>
        <asp:UpdatePanel ID="updatepanelobras" runat="server"><ContentTemplate></ContentTemplate></asp:UpdatePanel>
    </form>

    <header class="sm-top">
        <div class="sm-marca">
            <span class="sm-logo" aria-hidden="true"><i class="fa-solid fa-landmark"></i></span>
            <div>
                <div class="sm-inst">Secretaría de Infraestructura</div>
                <div class="sm-sis">SIAP<small>Sistema presupuestal</small></div>
            </div>
        </div>
        <div class="sm-usuario">
            <div class="sm-quien"><b><%: Nombre %></b><span><%: Rol %></span></div>
            <span class="sm-avatar" aria-hidden="true"><%: Iniciales %></span>
            <a href="Configuracion.aspx" class="sm-btn-top" title="Configuración"><i class="fa-solid fa-gear"></i></a>
            <button type="button" class="sm-btn-top" onclick="eliminarsesion()" title="Cerrar sesión"><i class="fa-solid fa-right-from-bracket me-1"></i>Salir</button>
        </div>
    </header>

    <main class="sm-main">
        <div class="sm-bienvenida">
            <div>
                <h1><%: Saludo %>, <%: Nombre.Split(' ')[0] %></h1>
                <p>Elija el módulo con el que va a trabajar.</p>
            </div>
            <span class="sm-fecha"><i class="fa-regular fa-calendar me-1"></i><%: DateTime.Now.ToString("dddd d 'de' MMMM 'de' yyyy", new System.Globalization.CultureInfo("es-MX")) %></span>
        </div>

        <%= Seccion("Presupuesto",
            Modulo(Puede("VerPresupuesto"), "PresupuestoInicial.aspx", "fa-file-import", "Presupuesto inicial", "Carga del Excel del ejercicio, validación por fila e historial de cargas."),
            Modulo(Puede("VerPresupuesto"), "Presupuesto_Inicial.aspx", "fa-sack-dollar", "Presupuesto", "Matriz del presupuesto inicial y calendarizado por clave."),
            Modulo(Puede("VerAdecuaciones"), "Adecuaciones.aspx", "fa-money-bill-transfer", "Adecuaciones", "Traspasos, ampliaciones, reducciones y oficios de autorización.")) %>

        <%= Seccion("Recursos",
            Modulo(Puede("VerMinistraciones"), "Ministraciones.aspx", "fa-building-columns", "Ministraciones", "Captura de volantes, claves que reciben y lo que falta por ministrar."),
            Modulo(Puede("VerCancelaciones"), "Cancelaciones.aspx", "fa-ban", "Cancelaciones de ministración", "Documentos OM: quitan lo ministrado del mes de la ministración; su recurso va a un traspaso o reducción."),
            Modulo(EsAdmin, null, "fa-file-invoice-dollar", "Gastos y pagos", "Comprometido, devengado y pagado por clave.")) %>

        <%= Seccion("Consulta y análisis",
            Modulo(Puede("VerDashboard"), "Dashboard.aspx", "fa-chart-pie", "Dashboard", "Indicadores globales y resumen financiero del ejercicio."),
            Modulo(Puede("VerPresupuesto"), "ArchivoMaestro.aspx", "fa-table-list", "Archivo maestro", "Cómo están los recursos por clave: tablero, gráficas y Excel."),
            Modulo(Puede("VerMinistraciones") || Puede("VerPresupuesto"), "Reportes.aspx", "fa-file-lines", "Reportes", "Analítico de ministraciones y claves y otros reportes, en Excel y PDF.")) %>

        <%= Seccion("Administración",
            Modulo(Puede("VerCatalogos"), "Catalogos.aspx", "fa-server", "Catálogos", "Estructura de la clave, URs, regiones y fuentes."),
            Modulo(EsAdmin, "Usuarios.aspx", "fa-users", "Usuarios", "Cuentas de acceso, roles y permisos."),
            Modulo(EsAdmin, "Bitacora.aspx", "fa-clock-rotate-left", "Bitácora", "Historial de movimientos y auditoría de usuarios.")) %>
    </main>
    <footer class="sm-pie">Secretaría de Infraestructura · SIAP</footer>

    <script src="assets/js/core/popper.min.js"></script>
    <script src="assets/js/core/bootstrap.min.js"></script>
    <script src="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.all.min.js"></script>
    <script src="assets/js/EliminarSesion.js"></script>
</body>
</html>
