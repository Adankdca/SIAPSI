<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="Cancelaciones.aspx.cs" Inherits="SIAP.Cancelaciones" %>
<!DOCTYPE html>
<html xmlns="http://www.w3.org/1999/xhtml" lang="es">
<head runat="server">
    <meta http-equiv="Content-Type" content="text/html; charset=utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, shrink-to-fit=no" />
    <link rel="icon" type="image/png" href="assets/img/favicon.png" />
    <title>Cancelaciones de ministración | SIAP</title>
    <link href="assets/css/googleapis.css" rel="stylesheet" />
    <link href="assets/css/nucleo-icons.css" rel="stylesheet" />
    <link rel="stylesheet" href="https://cdnjs.cloudflare.com/ajax/libs/font-awesome/6.4.0/css/all.min.css" />
    <link id="pagestyle" href="assets/css/argon-dashboard.css?v=2.0.0" rel="stylesheet" />
    <link href="assets/css/gobierno-theme.css" rel="stylesheet" />
    <link href="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.min.css" rel="stylesheet" />
    <script type="text/javascript">
        if (sessionStorage.getItem('name') == null) { window.location.href = "Login.aspx"; }
    </script>
    <style>
        :root { --guinda: #9F2241; --verde: #235B4E; --dorado: #BC955C; --tinta: #1f2a2e; --tinta2: #5f6b70; --linea: #ebe7e0; }
        .glass-card { background: #fff; border-radius: 1rem; box-shadow: 0 10px 30px rgba(0,0,0,0.05); border: 1px solid rgba(0,0,0,0.05); }
        .sec-titulo { color: #9F2241; font-weight: 700; font-size: .95rem; margin: 0; }
        .paso { display: inline-flex; width: 1.5rem; height: 1.5rem; border-radius: 50%; background: #9F2241; color: #fff; align-items: center; justify-content: center; font-size: .75rem; margin-right: .5rem; }
        .num { text-align: right; white-space: nowrap; font-variant-numeric: tabular-nums; }
        .mono { font-family: Consolas, monospace; font-size: .74rem; letter-spacing: .2px; }
        .ayuda { font-size: .7rem; color: #5f6b70; }
        .kpi { background: #fff; border-radius: .9rem; border: 1px solid #ebe7e0; padding: .7rem .9rem; height: 100%; border-left: 4px solid var(--acento, #A7AAAD); }
        .kpi .et { display: block; font-size: .62rem; text-transform: uppercase; color: #5f6b70; letter-spacing: .35px; font-weight: 700; }
        .kpi .val { display: block; font-size: 1.05rem; font-weight: 700; color: #1f2a2e; font-variant-numeric: tabular-nums; }
        .chip { border-radius: .5rem; padding: .15rem .5rem; font-size: .66rem; font-weight: 700; display: inline-block; white-space: nowrap; }
        .chip.e1 { background: #eef0f2; color: #555; } .chip.e2 { background: #fbf0dc; color: #8a6a35; } .chip.e3 { background: #e3f1ec; color: #235B4E; } .chip.e4 { background: #f8e3e8; color: #9F2241; }
        table.tb { width: 100%; border-collapse: separate; border-spacing: 0; font-size: .76rem; }
        table.tb th { background: #fbf9f5; color: #5f6b70; font-size: .62rem; text-transform: uppercase; letter-spacing: .3px; padding: .5rem .55rem; border-bottom: 2px solid #ebe7e0; white-space: nowrap; }
        table.tb td { padding: .45rem .55rem; border-bottom: 1px solid #f3f1ed; vertical-align: top; color: #1f2a2e; }
        table.tb tfoot td { font-weight: 700; background: #f6f1e7; }
        .btn-guinda { background: #9F2241; color: #fff; } .btn-guinda:hover { background: #621132; color: #fff; }
        .vacio { color: #999; font-size: .85rem; text-align: center; padding: 2rem 1rem; }
        .msg { border-radius: .7rem; padding: .55rem .8rem; font-size: .78rem; margin-bottom: .5rem; }
        .msg.error { background: #fbeaee; color: #7a1730; } .msg.aviso { background: #fff6e5; color: #6b4e14; } .msg.bien { background: #e7f3ee; color: #1d4d41; }
        .msg ul { margin: .2rem 0 0; padding-left: 1.1rem; }
    </style>
    <script src="assets/js/SesionExpirada.js"></script>
</head>
<body class="g-sidenav-show">
    <nav class="navbar navbar-main navbar-expand-lg px-0 mx-4 shadow-none border-radius-xl mt-3 mx-3 bg-gradient-primary" id="navbarBlur" data-scroll="false">
      <div class="container-fluid py-1 px-3">
        <nav aria-label="breadcrumb">
          <ol class="breadcrumb bg-transparent mb-0 pb-0 pt-1 px-0 me-sm-6 me-5">
            <li class="breadcrumb-item text-sm"><a class="opacity-5 text-white" href="Menu.aspx">Menú</a></li>
            <li class="breadcrumb-item text-sm"><a class="opacity-5 text-white" href="Ministraciones.aspx">Ministraciones</a></li>
            <li class="breadcrumb-item text-sm text-white active" aria-current="page">Cancelaciones</li>
          </ol>
          <h6 class="font-weight-bolder text-white mb-0" id="titulo">Cancelaciones de ministración</h6>
        </nav>
        <div class="collapse navbar-collapse mt-sm-0 mt-2 me-md-0 me-sm-4" id="navbar">
          <div class="ms-md-auto pe-md-3 d-flex align-items-center gap-2">
            <a href="CapturaCancelacion.aspx" class="btn btn-white btn-sm mb-0 shadow-sm"><i class="fa-solid fa-plus me-1"></i> Nueva cancelación</a>
            <a href="Menu.aspx" class="btn btn-outline-white btn-sm mb-0 shadow-sm"><i class="fa-solid fa-arrow-left me-2"></i> Menú</a>
          </div>
        </div>
      </div>
    </nav>

    <main class="main-content mt-4">
        <div class="container-fluid py-3">
            <div class="row g-2 mb-3">
                <div class="col-6 col-md-3"><div class="kpi" style="--acento:#9F2241"><span class="et">Cancelado (en trámite y registradas)</span><span class="val" id="kTotal">$0.00</span></div></div>
                <div class="col-6 col-md-3"><div class="kpi" style="--acento:#BC955C"><span class="et">Sin adecuación (recurso disponible)</span><span class="val" id="kLibre">$0.00</span></div></div>
                <div class="col-6 col-md-3"><div class="kpi" style="--acento:#235B4E"><span class="et">Ya usado en adecuación</span><span class="val" id="kUsado">$0.00</span></div></div>
                <div class="col-6 col-md-3"><div class="kpi"><span class="et">Documentos</span><span class="val" id="kDocs">0</span></div></div>
            </div>
            <div class="glass-card p-3">
                <div class="row g-2 mb-2">
                    <div class="col-6 col-md-2"><label class="form-label text-xs mb-0">Ejercicio</label><select class="form-select form-select-sm" id="fEjercicio"></select></div>
                    <div class="col-6 col-md-3"><label class="form-label text-xs mb-0">Estatus</label>
                        <select class="form-select form-select-sm" id="fEstatus"><option value="">Todos</option><option value="1">En formulación</option><option value="2">En trámite</option><option value="3">Registrada</option><option value="4">Cancelada</option></select></div>
                    <div class="col-12 col-md-7"><label class="form-label text-xs mb-0">Buscar</label><input class="form-control form-control-sm" id="fTexto" placeholder="Documento, orden de ministración, clave o concepto" /></div>
                </div>
                <div class="table-responsive"><table class="tb" id="tabla"><thead><tr>
                    <th>Documento</th><th>Fecha</th><th>Meses</th><th>Órdenes de ministración</th><th class="num">Importe</th><th class="num">Renglones</th><th>Estatus</th><th>Uso del recurso</th><th></th>
                </tr></thead><tbody></tbody></table></div>
                <div class="ayuda mt-2">Una cancelación quita lo ministrado en el mes de la ministración (no en el mes actual) desde que está en trámite. Su recurso se usa completo en una adecuación: traspaso compensado (otra clave lo recibe en el mes actual o después) o reducción líquida (regresa a Hacienda).</div>
            </div>
        </div>
    </main>
    <script src="assets/js/core/popper.min.js"></script>
    <script src="assets/js/core/bootstrap.min.js"></script>
    <script src="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.all.min.js"></script>
    <script src="assets/js/Cancelaciones.js?v=1"></script>
</body>
</html>
