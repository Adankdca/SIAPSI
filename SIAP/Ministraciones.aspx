<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="Ministraciones.aspx.cs" Inherits="SIAP.Ministraciones" %>
<!DOCTYPE html>
<html xmlns="http://www.w3.org/1999/xhtml" lang="es">
<head runat="server">
    <meta http-equiv="Content-Type" content="text/html; charset=utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, shrink-to-fit=no" />
    <title>Ministraciones | SIAP</title>
    <link href="assets/css/googleapis.css" rel="stylesheet" />
    <link href="assets/css/nucleo-icons.css" rel="stylesheet" />
    <link rel="stylesheet" href="https://cdnjs.cloudflare.com/ajax/libs/font-awesome/6.4.0/css/all.min.css" />
    <script src="assets/js/jquery-3.5.1.js"></script>
    <link id="pagestyle" href="assets/css/argon-dashboard.css?v=2.0.0" rel="stylesheet" />
    <link href="assets/css/gobierno-theme.css" rel="stylesheet" />
    <link href="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.min.css" rel="stylesheet" />
    <script type="text/javascript">
        if (sessionStorage.getItem('name') == null) { window.location.href = "Login.aspx"; }
    </script>
    <style>
        .glass-card { background: #fff; border-radius: 1rem; box-shadow: 0 10px 30px rgba(0,0,0,0.05); border: 1px solid rgba(0,0,0,0.05); }
        .sec-titulo { color: #9F2241; font-weight: 700; font-size: .95rem; margin: 0; }
        .num { text-align: right; white-space: nowrap; font-variant-numeric: tabular-nums; }
        .mono { font-family: Consolas, monospace; font-size: .74rem; letter-spacing: .2px; }
        .kpi { background: #fff; border-radius: .9rem; border: 1px solid #ebe7e0; padding: .7rem .9rem; height: 100%; border-left: 4px solid var(--acento, #A7AAAD); }
        .kpi .et { display: block; font-size: .62rem; text-transform: uppercase; color: #5f6b70; letter-spacing: .35px; font-weight: 700; }
        .kpi .val { display: block; font-size: 1.05rem; font-weight: 700; color: #1f2a2e; font-variant-numeric: tabular-nums; }
        .kpi .det { font-size: .7rem; color: #5f6b70; }
        .chip { border-radius: .5rem; padding: .15rem .5rem; font-size: .68rem; font-weight: 700; display: inline-block; white-space: nowrap; }
        .chip.MM { background: #10312B; color: #fff; } .chip.MD { background: #BC955C; color: #fff; } .chip.MV { background: #6c757d; color: #fff; }
        .chip.otro { background: #eef0f2; color: #444; }
        .chip.e1 { background: #eef0f2; color: #555; } .chip.e2 { background: #e3f1ec; color: #235B4E; } .chip.e3 { background: #f8e3e8; color: #9F2241; }
        table.lista { width: 100%; font-size: .76rem; }
        table.lista th { font-size: .62rem; text-transform: uppercase; color: #777; font-weight: 700; padding: .45rem .4rem; border-bottom: 2px solid #ebe7e0; white-space: nowrap; background: #fbf9f5; position: sticky; top: 0; }
        table.lista td { padding: .4rem; border-bottom: 1px solid #f3f1ed; vertical-align: top; }
        table.lista tbody tr:hover td { background: #fcfaf6; }
        table.lista tfoot td { font-weight: 700; background: #f6f1e7; border-top: 2px solid #BC955C; }
        .enlaces { font-family: Consolas, monospace; font-size: .7rem; color: #10312B; }
        .tabla-wrap { max-height: 62vh; overflow: auto; border: 1px solid #ebe7e0; border-radius: .8rem; }
        .acc .btn { padding: .15rem .45rem; font-size: .68rem; margin: 0 .1rem .1rem 0; }
        .vacio { color: #999; font-size: .85rem; text-align: center; padding: 2.5rem 1rem; }
        .tabs-min .nav-link { font-size: .8rem; font-weight: 700; color: #5f6b70; }
        .tabs-min .nav-link.active { color: #9F2241; border-bottom: 3px solid #9F2241; }
        .barra { height: 6px; border-radius: 3px; background: #f0ede8; overflow: hidden; min-width: 90px; }
        .barra i { display: block; height: 100%; background: #235B4E; }
        .no-min td { color: #999; }
        .ayuda { font-size: .72rem; color: #6c757d; }
    </style>
    <script src="assets/js/SesionExpirada.js"></script>
</head>
<body>
    <nav class="navbar navbar-main navbar-expand-lg px-0 mx-4 shadow-none border-radius-xl mt-3 mx-3 bg-gradient-primary" id="navbarBlur" data-scroll="false">
      <div class="container-fluid py-1 px-3">
        <nav aria-label="breadcrumb">
          <ol class="breadcrumb bg-transparent mb-0 pb-0 pt-1 px-0 me-sm-6 me-5">
            <li class="breadcrumb-item text-sm"><a class="opacity-5 text-white" href="Menu.aspx">Menú</a></li>
            <li class="breadcrumb-item text-sm text-white active" aria-current="page">Ministraciones</li>
          </ol>
          <h6 class="font-weight-bolder text-white mb-0">Ministraciones</h6>
        </nav>
        <div class="collapse navbar-collapse mt-sm-0 mt-2 me-md-0 me-sm-4" id="navbar">
          <div class="ms-md-auto pe-md-3 d-flex align-items-center gap-2">
            <a href="Menu.aspx" class="btn btn-outline-white btn-sm mb-0 shadow-sm"><i class="fa-solid fa-arrow-left me-2"></i> Menú</a>
          </div>
        </div>
      </div>
    </nav>

    <main class="main-content mt-4">
        <div class="container-fluid py-3">
            <div class="d-flex flex-wrap gap-2 mb-3">
                <a href="CapturaMinistracion.aspx" class="btn btn-sm text-white mb-0" style="background:#9F2241;"><i class="fa-solid fa-plus me-1"></i>Nueva ministración (volante)</a> <% if ((Session["UsuarioRol"] != null && Session["UsuarioRol"].ToString() == "Administrador") || (Session["VerCancelaciones"] is bool && (bool)Session["VerCancelaciones"])) { %><a href="Cancelaciones.aspx" class="btn btn-sm btn-outline-danger mb-0 ms-1"><i class="fa-solid fa-ban me-1"></i>Cancelaciones de ministración</a><% } %>
            </div>

            <div class="row g-2 mb-3" id="kpis"></div>

            <div class="glass-card p-3 mb-3">
                <div class="row g-2 align-items-end">
                    <div class="col-6 col-md-1"><label class="form-label text-xs mb-0">Ejercicio</label><select class="form-select form-select-sm" id="fEjercicio"></select></div>
                    <div class="col-6 col-md-2"><label class="form-label text-xs mb-0">Mes</label><select class="form-select form-select-sm" id="fMes"></select></div>
                    <div class="col-6 col-md-2"><label class="form-label text-xs mb-0">Tipo de folio</label>
                        <select class="form-select form-select-sm" id="fTipo"><option value="">Todos</option><option value="MM">MM · Mensual</option><option value="MD">MD · Diaria</option><option value="MV">MV · Virtual</option></select></div>
                    <div class="col-6 col-md-2"><label class="form-label text-xs mb-0">Estatus</label>
                        <select class="form-select form-select-sm" id="fEstatus"><option value="">Todos</option><option value="1">Borrador</option><option value="2">Registrada</option><option value="3">Cancelada</option></select></div>
                    <div class="col-12 col-md-5"><label class="form-label text-xs mb-0">Buscar</label><input class="form-control form-control-sm" id="fTexto" placeholder="Folio, oficio, tipo, concepto o clave" /></div>
                </div>
            </div>

            <ul class="nav tabs-min mb-2" role="tablist">
                <li class="nav-item"><a class="nav-link active" href="#" data-tab="lista">Ministraciones</a></li>
                <li class="nav-item"><a class="nav-link" href="#" data-tab="resumen">Por ministrar en el mes</a></li>
            </ul>

            <div class="glass-card p-3" id="tabLista">
                <div class="tabla-wrap"><table class="lista" id="tabla">
                    <thead><tr><th>Folio</th><th>Mes</th><th>Tipo de ministración</th><th>Renglones (TR FTE SFTE RM PF DM PROY)</th><th>Oficio</th><th class="num">Importe</th><th class="num">Claves</th><th>Estatus</th><th>Acciones</th></tr></thead>
                    <tbody><tr><td class="vacio" colspan="9">Cargando…</td></tr></tbody><tfoot></tfoot>
                </table></div>
            </div>

            <div class="glass-card p-3" id="tabResumen" style="display:none;">
                <div class="d-flex flex-wrap gap-2 align-items-center mb-2">
                    <p class="sec-titulo mb-0" id="tituloResumen">Por ministrar en el mes</p>
                    <span class="ayuda">Por enlace: lo calendarizado del mes, lo ya ministrado y lo que falta. Sirve para ver qué volantes faltan de capturar.</span>
                </div>
                <div class="tabla-wrap"><table class="lista" id="tablaResumen">
                    <thead><tr><th>Enlace (TR FTE SFTE RM PF DM PROY)</th><th class="num">Claves</th><th class="num">Calendarizado</th><th class="num">Ministrado</th><th>Avance</th><th class="num">Por ministrar</th><th class="num">Por recibir (en trámite)</th><th></th></tr></thead>
                    <tbody></tbody><tfoot></tfoot>
                </table></div>
            </div>
        </div>
    </main>

    <script src="assets/js/core/popper.min.js"></script>
    <script src="assets/js/core/bootstrap.min.js"></script>
    <script src="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.all.min.js"></script>
    <script src="assets/js/MinistracionesLista.js?v=3"></script>
</body>
</html>
