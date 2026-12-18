<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="ReporteAnaliticoMinistraciones.aspx.cs" Inherits="SIAP.ReporteAnaliticoMinistraciones" %>
<!DOCTYPE html>
<html xmlns="http://www.w3.org/1999/xhtml" lang="es">
<head runat="server">
    <meta http-equiv="Content-Type" content="text/html; charset=utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, shrink-to-fit=no" />
    <link rel="icon" type="image/png" href="assets/img/favicon.png" />
    <title>Analítico de ministraciones y claves | SIAP</title>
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
        :root { --guinda: #9F2241; --guinda-osc: #621132; --verde: #235B4E; --dorado: #BC955C; --tinta: #1f2a2e; --tinta2: #5f6b70; --linea: #ebe7e0; }
        .glass-card { background: #fff; border-radius: 1rem; box-shadow: 0 10px 30px rgba(0,0,0,0.05); border: 1px solid rgba(0,0,0,0.05); }
        .sec-titulo { color: var(--tinta); font-weight: 700; font-size: .9rem; margin: 0; }
        .sec-sub { color: var(--tinta2); font-size: .72rem; }
        .corte { font-size: .72rem; color: rgba(255,255,255,.85); }
        .kpi { background: #fff; border-radius: .9rem; border: 1px solid var(--linea); padding: .6rem .85rem; height: 100%; border-left: 4px solid var(--acento, #A7AAAD); }
        .kpi .et { display: block; font-size: .62rem; text-transform: uppercase; color: var(--tinta2); letter-spacing: .35px; font-weight: 700; }
        .kpi .val { display: block; font-size: 1.05rem; font-weight: 700; color: var(--tinta); font-variant-numeric: tabular-nums; }
        .btn-guinda { background: var(--guinda); color: #fff; } .btn-guinda:hover { background: var(--guinda-osc); color: #fff; }
        .btn-verde { background: #235B4E; color: #fff; } .btn-verde:hover { background: #10312B; color: #fff; }
        .btn-xs { padding: .15rem .5rem; font-size: .68rem; }
        /* Panel de campos */
        .td-sec { font-size: .64rem; text-transform: uppercase; letter-spacing: .35px; color: var(--tinta2); font-weight: 700; margin: .6rem 0 .25rem; }
        .td-ayuda { text-transform: none; letter-spacing: 0; font-weight: 400; }
        .td-campos { list-style: none; padding: 0; margin: 0; }
        .td-campos li { display: flex; align-items: center; justify-content: space-between; gap: .3rem; padding: .22rem .4rem; border-radius: .45rem; font-size: .76rem; color: var(--tinta); }
        .td-campos li.on { background: #f8f2e6; }
        .td-campos li label { margin: 0; cursor: pointer; display: flex; align-items: center; gap: .35rem; font-size: .76rem; }
        .td-n { display: inline-block; min-width: 1.1rem; height: 1.1rem; line-height: 1.1rem; text-align: center; border-radius: 50%; background: var(--guinda); color: #fff; font-size: .6rem; }
        .td-acc { display: flex; gap: .15rem; }
        .td-acc button, .td-emb { border: 1px solid var(--linea); background: #fff; color: var(--tinta2); border-radius: .35rem; font-size: .6rem; padding: .05rem .3rem; line-height: 1.2; }
        .td-acc button:disabled { opacity: .35; }
        .td-emb.activo { background: var(--guinda); border-color: var(--guinda); color: #fff; }
        .td-emb sup { margin-left: .1rem; }
        /* Filtro tipo Excel */
        .td-pop { position: absolute; z-index: 2000; width: 290px; background: #fff; border: 1px solid var(--linea); border-radius: .7rem; box-shadow: 0 12px 30px rgba(0,0,0,.15); padding: .6rem; }
        .td-pop-t { font-weight: 700; font-size: .78rem; color: var(--tinta); margin-bottom: .3rem; }
        .td-pop label { display: flex; gap: .35rem; align-items: center; font-size: .74rem; margin: 0; padding: .1rem .2rem; cursor: pointer; }
        .td-lista { max-height: 240px; overflow: auto; border: 1px solid var(--linea); border-radius: .4rem; padding: .2rem; }
        .td-todo { font-weight: 700; }
        /* Tabla */
        .tabla-wrap { overflow: auto; max-height: 70vh; border: 1px solid var(--linea); border-radius: .8rem; }
        table.td { border-collapse: separate; border-spacing: 0; width: 100%; font-size: .74rem; }
        table.td th { position: sticky; top: 0; z-index: 2; background: #fbf9f5; color: var(--tinta2); font-size: .62rem; text-transform: uppercase; letter-spacing: .3px; font-weight: 700;
                      padding: .5rem .55rem; border-bottom: 2px solid var(--linea); white-space: nowrap; }
        table.td td { padding: .32rem .55rem; border-bottom: 1px solid #f3f1ed; white-space: nowrap; color: var(--tinta); }
        table.td td.num, table.td th.num { text-align: right; font-variant-numeric: tabular-nums; }
        table.td td.neg { color: #b3122f; font-weight: 700; }
        table.td td.cero { color: #b9b9b9; }
        table.td td.mono { font-family: Consolas, monospace; font-size: .7rem; }
        table.td td { vertical-align: top; }
        table.td td.txt { white-space: normal; max-width: 240px; min-width: 70px; }
        table.td tr.td-st td.txt, table.td tr.td-tg td.txt { white-space: nowrap; }
        table.td td.txt.mono { white-space: nowrap; max-width: none; }
        .td-sig { font-weight: 700; }
        .td-sig.activo { background: #235B4E !important; border-color: #235B4E !important; color: #fff !important; }
        table.td tr.td-st td { background: #eef4f2; font-weight: 700; }
        table.td tr.td-st.n0 td { background: #e3eeea; }
        table.td tr.td-tg td { position: sticky; bottom: 0; background: #f6f1e7; font-weight: 700; border-top: 2px solid var(--dorado); }
        .td-mas { border: 1px solid var(--linea); background: #fff; color: var(--guinda); border-radius: .3rem; width: 1.1rem; height: 1.1rem; line-height: .9rem; font-size: .75rem; padding: 0; margin-right: .3rem; font-weight: 700; }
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
            <li class="breadcrumb-item text-sm"><a class="opacity-5 text-white" href="Reportes.aspx">Reportes</a></li>
            <li class="breadcrumb-item text-sm text-white active" aria-current="page">Analítico de ministraciones</li>
          </ol>
          <h6 class="font-weight-bolder text-white mb-0">Analítico de ministraciones y claves</h6>
          <div class="corte" id="corte"></div>
        </nav>
        <div class="collapse navbar-collapse mt-sm-0 mt-2 me-md-0 me-sm-4" id="navbar">
          <div class="ms-md-auto pe-md-3 d-flex align-items-center gap-2">
            <button type="button" class="btn btn-white btn-sm mb-0 shadow-sm" id="btnActualizar"><i class="fa-solid fa-rotate me-1"></i> Actualizar</button>
            <a href="Reportes.aspx" class="btn btn-outline-white btn-sm mb-0 shadow-sm"><i class="fa-solid fa-arrow-left me-2"></i> Reportes</a>
          </div>
        </div>
      </div>
    </nav>

    <main class="main-content mt-4">
        <div class="container-fluid py-3">
            <div class="row g-2 mb-3 align-items-stretch">
                <div class="col-6 col-md-2"><div class="kpi" style="--acento:#9F2241"><span class="et">Ejercicio</span><select class="form-select form-select-sm mt-1" id="fEjercicio"></select></div></div>
                <div class="col-6 col-md"><div class="kpi" style="--acento:#235B4E"><span class="et">Ministrado</span><span class="val" id="kMin">$0.00</span></div></div>
                <div class="col-6 col-md"><div class="kpi" style="--acento:#BC955C"><span class="et">Por ministrar (orden en blanco)</span><span class="val" id="kPor">$0.00</span></div></div>
                <div class="col-6 col-md"><div class="kpi" style="--acento:#621132"><span class="et">Calendarizado</span><span class="val" id="kCal">$0.00</span></div></div>
                <div class="col-12 col-md"><div class="kpi"><span class="et">Con los filtros</span><span class="val" id="kOrd" style="font-size:.9rem">—</span></div></div>
            </div>
            <div class="row g-3">
                <div class="col-lg-3">
                    <div class="glass-card p-3">
                        <p class="sec-titulo">Campos de la tabla</p>
                        <span class="sec-sub">Como en una tabla dinámica de Excel: active, ordene y filtre los campos.</span>
                        <div id="panel"></div>
                        <button type="button" class="btn btn-xs btn-outline-secondary mb-0 mt-3 w-100" id="btnRestablecer"><i class="fa-solid fa-arrow-rotate-left me-1"></i>Restablecer como el analítico original</button>
                    </div>
                </div>
                <div class="col-lg-9">
                    <div class="glass-card p-3">
                        <div class="d-flex flex-wrap justify-content-between align-items-center gap-2 mb-2">
                            <div><p class="sec-titulo">Analítico de ministraciones y claves</p><span class="sec-sub"><i class="fa-solid fa-filter me-1"></i><span id="lblFiltros">Sin filtros</span></span></div>
                            <div class="d-flex gap-2">
                                <button type="button" class="btn btn-sm btn-verde mb-0" id="btnExcel"><i class="fa-solid fa-file-excel me-1"></i> Excel</button>
                                <button type="button" class="btn btn-sm btn-guinda mb-0" id="btnPdf"><i class="fa-solid fa-file-pdf me-1"></i> PDF</button>
                            </div>
                        </div>
                        <div class="tabla-wrap"><table class="td" id="tabla"></table></div>
                        <div class="sec-sub mt-2">
                            <b>Orden en blanco</b>: lo que el oficio puso en el mes y todavía no se ministra. Ministrado + por ministrar = calendarizado del mes.
                            Use los botones <b>−</b>/<b>+</b> para contraer o expandir un grupo. Excel y PDF salen tal como se ve la tabla.
                        </div>
                    </div>
                </div>
            </div>
        </div>
    </main>

    <script src="assets/js/core/popper.min.js"></script>
    <script src="assets/js/core/bootstrap.min.js"></script>
    <script src="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.all.min.js"></script>
    <script src="assets/js/plugins/jspdf/jspdf.umd.min.js"></script>
    <script src="assets/js/plugins/jspdf/jspdf.plugin.autotable.min.js"></script>
    <script src="assets/js/TablaDinamica.js?v=2"></script>
    <script src="assets/js/ReporteAnaliticoMinistraciones.js?v=2"></script>
</body>
</html>
