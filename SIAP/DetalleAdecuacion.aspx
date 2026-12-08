<%@ Page Language="C#" AutoEventWireup="true" %>
<script runat="server">
    // Sin sesión: al Login con aviso de sesión expirada. Sin permiso: al Menú.
    protected void Page_Load(object sender, EventArgs e) { SIAP.Seguridad.Requerir(this, "VerAdecuaciones"); }
</script>
<!DOCTYPE html>
<html xmlns="http://www.w3.org/1999/xhtml" lang="es">
<head runat="server">
    <meta http-equiv="Content-Type" content="text/html; charset=utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, shrink-to-fit=no" />
    <title>Afectaciones por adecuación | SIAP</title>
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
        .sec-titulo { color: var(--color-guinda, #9F2241); font-weight: 700; font-size: .95rem; margin: 0; }
        .paso { display: inline-flex; width: 1.6rem; height: 1.6rem; border-radius: 50%; background: #9F2241; color: #fff; font-size: .8rem; font-weight: 700; align-items: center; justify-content: center; margin-right: .5rem; }
        .num { text-align: right; white-space: nowrap; font-variant-numeric: tabular-nums; }
        .mono { font-family: Consolas, monospace; font-size: .74rem; letter-spacing: .2px; word-break: break-all; }
        .lista-adec { max-height: calc(100vh - 290px); overflow-y: auto; }
        .item-adec { border: 1px solid #eee; border-left: 4px solid #A7AAAD; border-radius: .6rem; padding: .5rem .7rem; margin-bottom: .45rem; cursor: pointer; font-size: .78rem; background: #fff; }
        .item-adec:hover { background: #faf7f1; }
        .item-adec.activo { background: #f6ecee; border-color: #e7c9d1; border-left-color: #9F2241; }
        .item-adec.e1 { border-left-color: #A7AAAD; } .item-adec.e2 { border-left-color: #BC955C; } .item-adec.e3 { border-left-color: #235B4E; } .item-adec.e4 { border-left-color: #9F2241; opacity: .75; }
        .chip { display: inline-block; border-radius: .45rem; padding: .12rem .5rem; font-size: .68rem; font-weight: 700; }
        .chip.e1 { background: #eef0f2; color: #555; } .chip.e2 { background: #f6eddc; color: #8a6d3b; } .chip.e3 { background: #e3f1ec; color: #235B4E; } .chip.e4 { background: #f8e3e8; color: #9F2241; }
        .chip.tipo { background: #BC955C; color: #fff; }
        .chip.CEDE { background: #f8e3e8; color: #9F2241; } .chip.RECIBE, .chip.LIBERA { background: #e3f1ec; color: #235B4E; } .chip.CONTRAPARTE { background: #eef0f2; color: #666; }
        .chip.nueva { background: #fff3d6; color: #8a6d3b; }
        .dato b { display: block; font-size: .64rem; text-transform: uppercase; color: #888; letter-spacing: .3px; font-weight: 700; }
        .dato span { font-size: .85rem; font-weight: 600; color: #333; }
        .flujo { display: grid; grid-template-columns: 1fr 40px 1fr; gap: .5rem; align-items: start; }
        .flujo .flecha { text-align: center; color: #BC955C; font-size: 1.4rem; padding-top: 1.6rem; }
        .flujo-col h6 { font-size: .7rem; text-transform: uppercase; color: #888; font-weight: 700; margin-bottom: .3rem; }
        .od { border: 1px solid #eee; border-radius: .5rem; padding: .35rem .55rem; margin-bottom: .3rem; font-size: .74rem; display: flex; justify-content: space-between; gap: .6rem; }
        .od a { color: #10312B; }
        .tabla-k { width: 100%; font-size: .76rem; }
        .tabla-k th { font-size: .64rem; text-transform: uppercase; color: #777; font-weight: 700; padding: .3rem .4rem; border-bottom: 1px solid #e9ecef; text-align: right; white-space: nowrap; }
        .tabla-k th:first-child, .tabla-k td:first-child { text-align: left; }
        .tabla-k td { padding: .3rem .4rem; border-bottom: 1px solid #f3f3f3; text-align: right; white-space: nowrap; font-variant-numeric: tabular-nums; }
        .tabla-k tr.SALDO td { font-weight: 700; background: #f8f9fa; }
        .tabla-k tr.PROYECTADO td { font-style: italic; background: #fbf8f1; font-weight: 700; }
        .tabla-k tr.MOVIMIENTO td:first-child { padding-left: 1.1rem; }
        .tabla-k .neg { color: #9F2241; } .tabla-k .pos { color: #235B4E; } .tabla-k .cero { color: #c5c5c5; }
        .tabla-k tr.REVERTIDO td, .tabla-k tr.DESCARTADO td { text-decoration: line-through; color: #999 !important; }
        .tabla-k tr.REVERTIDO td:first-child, .tabla-k tr.DESCARTADO td:first-child { text-decoration: none; }
        .estado-mov { font-size: .62rem; font-weight: 700; border-radius: .35rem; padding: .05rem .35rem; margin-left: .35rem; background: #eef0f2; color: #555; text-decoration: none; display: inline-block; }
        .estado-mov.APLICADO { background: #e3f1ec; color: #235B4E; } .estado-mov.PENDIENTE { background: #f6eddc; color: #8a6d3b; }
        .nota { font-size: .74rem; color: #666; background: #f8f9fa; border-radius: .5rem; padding: .35rem .6rem; }
        .vacio { color: #999; font-size: .85rem; text-align: center; padding: 3rem 1rem; }
    </style>
    <script src="assets/js/SesionExpirada.js"></script>
</head>
<body>
    <nav class="navbar navbar-main navbar-expand-lg px-0 mx-4 shadow-none border-radius-xl mt-3 mx-3 bg-gradient-primary" id="navbarBlur" data-scroll="false">
      <div class="container-fluid py-1 px-3">
        <nav aria-label="breadcrumb">
          <ol class="breadcrumb bg-transparent mb-0 pb-0 pt-1 px-0 me-sm-6 me-5">
            <li class="breadcrumb-item text-sm"><a class="opacity-5 text-white" href="Menu.aspx">Menú</a></li>
            <li class="breadcrumb-item text-sm"><a class="opacity-5 text-white" href="Adecuaciones.aspx">Adecuaciones</a></li>
            <li class="breadcrumb-item text-sm text-white active" aria-current="page">Afectaciones</li>
          </ol>
          <h6 class="font-weight-bolder text-white mb-0">Afectaciones por adecuación</h6>
        </nav>
        <div class="collapse navbar-collapse mt-sm-0 mt-2 me-md-0 me-sm-4" id="navbar">
          <div class="ms-md-auto pe-md-3 d-flex align-items-center gap-2">
            <a href="ImportarAdecuaciones.aspx" class="btn btn-outline-white btn-sm mb-0 shadow-sm">Importar PDF</a>
            <a href="Adecuaciones.aspx" class="btn btn-outline-white btn-sm mb-0 shadow-sm"><i class="fa-solid fa-arrow-left me-2"></i> Regresar</a>
          </div>
        </div>
      </div>
    </nav>

    <main class="main-content mt-4">
        <div class="container-fluid py-3">
            <div class="row g-3">
                <div class="col-xl-3 col-lg-4">
                    <div class="glass-card p-3">
                        <h6 class="sec-titulo mb-2">Adecuaciones</h6>
                        <div class="row g-2 mb-2">
                            <div class="col-5"><select class="form-select form-select-sm" id="fEjercicio"></select></div>
                            <div class="col-7"><select class="form-select form-select-sm" id="fEstatus">
                                <option value="">Todos los estatus</option><option value="1">En formulación</option><option value="2">En trámite</option>
                                <option value="3">Registrada</option><option value="4">Cancelada</option></select></div>
                            <div class="col-5"><select class="form-select form-select-sm" id="fTipo">
                                <option value="">Todos</option><option value="ET">ET Traspaso</option><option value="EA">EA Ampliación</option>
                                <option value="ER">ER Reducción</option><option value="EL">EL Liberación</option><option value="EC">EC Recalend.</option></select></div>
                            <div class="col-7"><input class="form-control form-control-sm" id="fTexto" placeholder="Solicitud, oficio o clave" /></div>
                        </div>
                        <div class="text-xs text-muted mb-2" id="lblCuantas"></div>
                        <div class="lista-adec" id="lista"></div>
                    </div>
                </div>
                <div class="col-xl-9 col-lg-8">
                    <div id="detalle"><div class="glass-card vacio">Elija una adecuación de la lista para ver qué hizo en cada clave.</div></div>
                </div>
            </div>
        </div>
    </main>

    <script src="assets/js/core/popper.min.js"></script>
    <script src="assets/js/core/bootstrap.min.js"></script>
    <script src="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.all.min.js"></script>
    <script src="assets/js/DetalleAdecuacion.js?v=2"></script>
</body>
</html>
