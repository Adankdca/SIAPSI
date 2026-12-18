<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="Reportes.aspx.cs" Inherits="SIAP.Reportes" %>
<!DOCTYPE html>
<html xmlns="http://www.w3.org/1999/xhtml" lang="es">
<head runat="server">
    <meta http-equiv="Content-Type" content="text/html; charset=utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, shrink-to-fit=no" />
    <link rel="icon" type="image/png" href="assets/img/favicon.png" />
    <title>Reportes | SIAP</title>
    <link href="assets/css/googleapis.css" rel="stylesheet" />
    <link href="assets/css/nucleo-icons.css" rel="stylesheet" />
    <link rel="stylesheet" href="https://cdnjs.cloudflare.com/ajax/libs/font-awesome/6.4.0/css/all.min.css" />
    <link id="pagestyle" href="assets/css/argon-dashboard.css?v=2.0.0" rel="stylesheet" />
    <link href="assets/css/gobierno-theme.css" rel="stylesheet" />
    <link href="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.min.css" rel="stylesheet" />
    <script type="text/javascript">
        if (sessionStorage.getItem('name') == null) { window.location.href = "Login.aspx"; }
    </script>
    <link href="assets/css/siap-menu.css?v=1" rel="stylesheet" />
    <script src="assets/js/SesionExpirada.js"></script>
</head>
<body class="siap-menu">
    <header class="sm-top">
        <div class="sm-marca">
            <a href="Menu.aspx" class="sm-logo" title="Menú principal"><i class="fa-solid fa-landmark"></i></a>
            <div><div class="sm-inst">Secretaría de Infraestructura</div><div class="sm-sis">SIAP · Reportes</div></div>
        </div>
        <div class="sm-usuario"><a href="Menu.aspx" class="sm-btn-top"><i class="fa-solid fa-arrow-left me-2"></i>Menú principal</a></div>
    </header>
    <main class="sm-main">
        <div class="sm-bienvenida">
            <div>
                <h1>Reportes</h1>
                <p>Consultas para revisar y validar contra lo físico. Todos se filtran como en Excel y se exportan a Excel y PDF.</p>
            </div>
        </div>
        <section class="sm-seccion">
            <h2 class="sm-sec-t"><span>Ministraciones</span></h2>
            <div class="sm-grid">
                <% if (Puede("VerMinistraciones")) { %>
                <a href="ReporteAnaliticoMinistraciones.aspx" class="sm-mod">
                    <span class="sm-ico"><i class="fa-solid fa-table-cells"></i></span>
                    <span class="sm-txt"><b>Analítico de ministraciones y claves</b><small>Por enlace, programa fondo, mes, oficio de autorización y orden de ministración. Incluye lo que falta ministrar.</small></span>
                    <i class="fa-solid fa-chevron-right sm-ir"></i>
                </a>
                <% } %>
            </div>
            <% if (!Puede("VerMinistraciones")) { %><p class="sm-vacio">Su usuario no tiene reportes disponibles. Pida el permiso de ministraciones al administrador.</p><% } %>
        </section>
        <section class="sm-seccion">
            <h2 class="sm-sec-t"><span>Próximamente</span></h2>
            <div class="sm-grid">
                <div class="sm-mod sm-off"><span class="sm-ico"><i class="fa-solid fa-scale-balanced"></i></span><span class="sm-txt"><b>Conciliación de adecuaciones</b><small>Oficios, movimientos y su efecto por clave.</small></span><span class="sm-etq">Próximamente</span></div>
                <div class="sm-mod sm-off"><span class="sm-ico"><i class="fa-solid fa-receipt"></i></span><span class="sm-txt"><b>Ejercido por clave</b><small>Comprometido, devengado y pagado (con el módulo de gastos).</small></span><span class="sm-etq">Próximamente</span></div>
            </div>
        </section>
    </main>
</body>
</html>
