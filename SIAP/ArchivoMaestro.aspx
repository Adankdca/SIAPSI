<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="ArchivoMaestro.aspx.cs" Inherits="SIAP.ArchivoMaestro" %>
<!DOCTYPE html>
<html xmlns="http://www.w3.org/1999/xhtml" lang="es">
<head runat="server">
    <meta http-equiv="Content-Type" content="text/html; charset=utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, shrink-to-fit=no" />
    <title>Archivo maestro | SIAP</title>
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
        :root { --guinda: #9F2241; --guinda-osc: #621132; --verde: #235B4E; --verde-osc: #10312B; --dorado: #BC955C; --tinta: #1f2a2e; --tinta2: #5f6b70; --linea: #ebe7e0; }
        .glass-card { background: #fff; border-radius: 1rem; box-shadow: 0 10px 30px rgba(0,0,0,0.05); border: 1px solid rgba(0,0,0,0.05); }
        .sec-titulo { color: var(--tinta); font-weight: 700; font-size: .9rem; margin: 0; }
        .sec-sub { color: var(--tinta2); font-size: .72rem; }
        .num { text-align: right; white-space: nowrap; font-variant-numeric: tabular-nums; }
        .mono { font-family: Consolas, monospace; font-size: .72rem; letter-spacing: .2px; }

        /* Filtros */
        .filtros label { font-size: .64rem; text-transform: uppercase; letter-spacing: .3px; color: var(--tinta2); font-weight: 700; margin-bottom: .1rem; }
        .filtros .form-select, .filtros .form-control { font-size: .78rem; }
        .chips-filtro { display: flex; flex-wrap: wrap; gap: .35rem; min-height: 0; }
        .chip-f { background: #f6eddc; color: #6b4f1d; border-radius: 1rem; padding: .15rem .6rem; font-size: .7rem; font-weight: 700; cursor: pointer; }
        .chip-f:hover { background: #efdfc0; }

        /* KPIs */
        .kpi { background: #fff; border-radius: .9rem; border: 1px solid var(--linea); padding: .75rem .9rem; height: 100%; position: relative; overflow: hidden; }
        .kpi::before { content: ''; position: absolute; left: 0; top: 0; bottom: 0; width: 4px; background: var(--acento, #A7AAAD); }
        .kpi .et { display: block; font-size: .62rem; text-transform: uppercase; color: var(--tinta2); letter-spacing: .35px; font-weight: 700; }
        .kpi .val { display: block; font-size: 1.12rem; font-weight: 700; color: var(--tinta); font-variant-numeric: tabular-nums; line-height: 1.35; white-space: nowrap; }
        .kpi .det { font-size: .7rem; color: var(--tinta2); }
        .kpi .det .mas { color: var(--verde); font-weight: 700; } .kpi .det .menos { color: var(--guinda); font-weight: 700; }
        .kpi.hero { background: linear-gradient(135deg, #621132, #9F2241); border: 0; }
        .kpi.hero::before { display: none; }
        .kpi.hero .et, .kpi.hero .det { color: rgba(255,255,255,.8); } .kpi.hero .val { color: #fff; font-size: 1.35rem; }
        .kpi.hero .det .mas, .kpi.hero .det .menos { color: #fff; }
        .medidor { height: 6px; border-radius: 3px; background: #f0ede8; margin-top: .4rem; overflow: hidden; }
        .medidor i { display: block; height: 100%; border-radius: 3px; background: var(--acento, #9F2241); }
        .kpi .pct { float: right; font-size: .72rem; font-weight: 700; color: var(--tinta); }

        /* Gráficas */
        .graf-cont { position: relative; height: 270px; }
        .seg-tabs { display: flex; flex-wrap: wrap; gap: .25rem; }
        .seg-tabs button { border: 1px solid var(--linea); background: #fff; color: var(--tinta2); font-size: .68rem; font-weight: 700; border-radius: .5rem; padding: .18rem .55rem; }
        .seg-tabs button.activo { background: var(--guinda); border-color: var(--guinda); color: #fff; }
        .nota-graf { font-size: .68rem; color: var(--tinta2); }

        /* Tabla */
        .barra-tabla { display: flex; flex-wrap: wrap; gap: .5rem; align-items: center; justify-content: space-between; }
        .tabla-wrap { overflow: auto; max-height: 64vh; border: 1px solid var(--linea); border-radius: .8rem; }
        table.maestro { border-collapse: separate; border-spacing: 0; width: 100%; font-size: .74rem; }
        table.maestro th { position: sticky; top: 0; z-index: 2; background: #fbf9f5; color: var(--tinta2); font-size: .62rem; text-transform: uppercase; letter-spacing: .3px; font-weight: 700;
                           padding: .5rem .55rem; border-bottom: 2px solid var(--linea); white-space: nowrap; cursor: pointer; user-select: none; }
        table.maestro th.g-mes { background: #f8f2e6; } table.maestro th.g-ejer { background: #eef4f2; }
        table.maestro th:hover { color: var(--guinda); }
        table.maestro th .flecha { font-size: .6rem; margin-left: .2rem; color: var(--guinda); }
        table.maestro td { padding: .38rem .55rem; border-bottom: 1px solid #f3f1ed; white-space: nowrap; }
        table.maestro tbody tr:hover td { background: #fcfaf6; }
        table.maestro td.clave, table.maestro th.clave { position: sticky; left: 0; z-index: 1; background: #fff; border-right: 1px solid var(--linea); }
        table.maestro th.clave { z-index: 3; background: #fbf9f5; }
        table.maestro tbody tr:hover td.clave { background: #fcfaf6; }
        table.maestro td.clave a { color: var(--guinda-osc); text-decoration: none; }
        table.maestro td.clave a:hover { text-decoration: underline; }
        table.maestro td.neg { color: #b3122f; font-weight: 700; }
        table.maestro td.cero { color: #b9b9b9; }
        table.maestro td.fuerte { font-weight: 700; color: var(--tinta); }
        table.maestro tfoot td { position: sticky; bottom: 0; background: #f6f1e7; font-weight: 700; border-top: 2px solid var(--dorado); color: var(--tinta); z-index: 1; }
        table.maestro tfoot td.clave { z-index: 2; background: #f6f1e7; }
        table.maestro .min-mes { display: block; font-size: .62rem; color: #235B4E; font-weight: 600; }
        table.maestro .min-mes.completo { color: #10312B; }
        table.maestro .min-mes.completo::before { content: '✓ '; }
        table.maestro .oculta-mes { display: none; }
        table.maestro.con-meses .oculta-mes { display: table-cell; }
        .etq { display: inline-block; border-radius: .35rem; padding: 0 .35rem; font-size: .6rem; font-weight: 700; margin-left: .3rem; vertical-align: 1px; }
        .etq.nueva { background: #f6eddc; color: #6b4f1d; } .etq.tram { background: #e3f1ec; color: var(--verde); }
        .paginador { display: flex; gap: .3rem; align-items: center; font-size: .74rem; color: var(--tinta2); flex-wrap: wrap; }
        .paginador .btn { padding: .15rem .55rem; font-size: .72rem; margin: 0; }
        .vacio { color: #999; font-size: .85rem; text-align: center; padding: 3rem 1rem; }
        .leyenda-tabla { font-size: .68rem; color: var(--tinta2); display: flex; gap: .9rem; flex-wrap: wrap; }
        .leyenda-tabla .neg { color: #b3122f; font-weight: 700; }
        .btn-guinda { background: var(--guinda); color: #fff; } .btn-guinda:hover { background: var(--guinda-osc); color: #fff; }
        .btn-verde { background: var(--verde); color: #fff; } .btn-verde:hover { background: var(--verde-osc); color: #fff; }
        .corte { font-size: .72rem; color: rgba(255,255,255,.85); }
    </style>
    <script src="assets/js/SesionExpirada.js"></script>
</head>
<body>
    <nav class="navbar navbar-main navbar-expand-lg px-0 mx-4 shadow-none border-radius-xl mt-3 mx-3 bg-gradient-primary" id="navbarBlur" data-scroll="false">
      <div class="container-fluid py-1 px-3">
        <nav aria-label="breadcrumb">
          <ol class="breadcrumb bg-transparent mb-0 pb-0 pt-1 px-0 me-sm-6 me-5">
            <li class="breadcrumb-item text-sm"><a class="opacity-5 text-white" href="Menu.aspx">Menú</a></li>
            <li class="breadcrumb-item text-sm text-white active" aria-current="page">Archivo maestro</li>
          </ol>
          <h6 class="font-weight-bolder text-white mb-0">Archivo maestro del presupuesto</h6>
          <div class="corte" id="corte"></div>
        </nav>
        <div class="collapse navbar-collapse mt-sm-0 mt-2 me-md-0 me-sm-4" id="navbar">
          <div class="ms-md-auto pe-md-3 d-flex align-items-center gap-2">
            <button type="button" class="btn btn-white btn-sm mb-0 shadow-sm" id="btnActualizar" title="Volver a leer los datos"><i class="fa-solid fa-rotate me-1"></i> Actualizar</button>
            <a href="Menu.aspx" class="btn btn-outline-white btn-sm mb-0 shadow-sm"><i class="fa-solid fa-arrow-left me-2"></i> Menú</a>
          </div>
        </div>
      </div>
    </nav>

    <main class="main-content mt-4">
        <div class="container-fluid py-3">

            <!-- Filtros: todo el tablero (indicadores, gráficas, tabla y Excel) obedece a estos filtros -->
            <div class="glass-card p-3 mb-3 filtros">
                <div class="row g-2 align-items-end">
                    <div class="col-6 col-md-1"><label>Ejercicio</label><select class="form-select form-select-sm" id="fEjercicio"></select></div>
                    <div class="col-6 col-md-2"><label id="lUR">Unidad resp.</label><select class="form-select form-select-sm f-seg" data-seg="UR"></select></div>
                    <div class="col-6 col-md-2"><label id="lPP">Programa</label><select class="form-select form-select-sm f-seg" data-seg="PP"></select></div>
                    <div class="col-6 col-md-1"><label id="lPF">Prog. fondo</label><select class="form-select form-select-sm f-seg" data-seg="PF"></select></div>
                    <div class="col-6 col-md-1"><label id="lFF">Fuente</label><select class="form-select form-select-sm f-seg" data-seg="FF"></select></div>
                    <div class="col-6 col-md-1"><label id="lOG">Obj. gasto</label><select class="form-select form-select-sm f-seg" data-seg="OG"></select></div>
                    <div class="col-6 col-md-1"><label id="lMPIO">Municipio</label><select class="form-select form-select-sm f-seg" data-seg="MPIO"></select></div>
                    <div class="col-6 col-md-2"><label>Buscar clave</label><input class="form-control form-control-sm" id="fTexto" placeholder="Parte de la clave" /></div>
                    <div class="col-12 col-md-1 d-flex gap-1">
                        <button type="button" class="btn btn-sm btn-outline-secondary mb-0 w-100" id="btnLimpiar" title="Quitar todos los filtros"><i class="fa-solid fa-eraser me-1"></i>Limpiar</button>
                    </div>
                </div>
                <div class="d-flex flex-wrap gap-3 mt-2 align-items-center">
                    <div class="form-check form-switch mb-0"><input class="form-check-input" type="checkbox" id="fConMovs" /><label class="form-check-label text-xs" for="fConMovs">Solo con adecuaciones (aumentos o disminuciones)</label></div>
                    <div class="form-check form-switch mb-0"><input class="form-check-input" type="checkbox" id="fNegativos" /><label class="form-check-label text-xs" for="fNegativos">Solo con algún mes negativo</label></div>
                    <div class="form-check form-switch mb-0"><input class="form-check-input" type="checkbox" id="fSinCero" checked /><label class="form-check-label text-xs" for="fSinCero">Ocultar claves en cero</label></div>
                    <div class="chips-filtro ms-auto" id="chips"></div>
                </div>
            </div>

            <!-- Indicadores -->
            <div class="row g-2 mb-3" id="kpis"></div>

            <!-- Gráficas -->
            <div class="row g-3 mb-3">
                <div class="col-lg-7">
                    <div class="glass-card p-3 h-100">
                        <div class="d-flex justify-content-between align-items-start mb-2">
                            <div><p class="sec-titulo">Calendario del recurso</p><span class="sec-sub">Importe calendarizado por mes (modificado). El mes actual va resaltado.</span></div>
                            <span class="nota-graf" id="notaCal"></span>
                        </div>
                        <div class="graf-cont"><canvas id="grafMeses" role="img" aria-label="Importe calendarizado por mes"></canvas></div>
                    </div>
                </div>
                <div class="col-lg-5">
                    <div class="glass-card p-3 h-100">
                        <div class="d-flex justify-content-between align-items-start mb-2 gap-2 flex-wrap">
                            <div><p class="sec-titulo">Dónde está el recurso</p><span class="sec-sub">Los 10 con mayor modificado. Clic en una barra para filtrar.</span></div>
                            <div class="seg-tabs" id="segTabs"></div>
                        </div>
                        <div class="graf-cont"><canvas id="grafTop" role="img" aria-label="Modificado por segmento"></canvas></div>
                    </div>
                </div>
            </div>

            <!-- Tabla -->
            <div class="glass-card p-3">
                <div class="barra-tabla mb-2">
                    <div><p class="sec-titulo">Detalle por clave</p><span class="sec-sub" id="cuenta"></span></div>
                    <div class="d-flex flex-wrap gap-2 align-items-center">
                        <div class="form-check form-switch mb-0" title="Cada mes muestra lo calendarizado y, debajo, lo ministrado"><input class="form-check-input" type="checkbox" id="verMeses" /><label class="form-check-label text-xs" for="verMeses">Ver meses (con lo ministrado)</label></div>
                        <select class="form-select form-select-sm" id="porPagina" style="width:auto;">
                            <option value="25">25 por página</option><option value="50" selected>50 por página</option><option value="100">100 por página</option><option value="0">Todas</option>
                        </select>
                        <button type="button" class="btn btn-sm btn-verde mb-0" id="btnExcel"><i class="fa-solid fa-file-excel me-1"></i> Exportar a Excel</button>
                    </div>
                </div>
                <div class="tabla-wrap"><table class="maestro" id="tabla"><thead></thead><tbody><tr><td class="vacio" colspan="20">Cargando…</td></tr></tbody><tfoot></tfoot></table></div>
                <div class="d-flex justify-content-between align-items-center mt-2 flex-wrap gap-2">
                    <div class="leyenda-tabla">
                        <span><span class="neg">−1,234.00</span> importe negativo</span>
                        <span><span style="color:#235B4E;font-weight:600;">min 1,234.00</span> ministrado del mes (con "Ver meses"; ✓ = todo lo del mes)</span>
                        <span><span class="etq nueva">NUEVA</span> clave creada por adecuación</span>
                        <span><span class="etq tram">POR RECIBIR</span> tiene adecuaciones en trámite</span>
                        <span>El total del pie es de las claves filtradas, no solo de la página.</span>
                    </div>
                    <div class="paginador" id="paginador"></div>
                </div>
            </div>
        </div>
    </main>

    <script src="assets/js/core/popper.min.js"></script>
    <script src="assets/js/core/bootstrap.min.js"></script>
    <script src="assets/js/plugins/chartjs.min.js"></script>
    <script src="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.all.min.js"></script>
    <script src="assets/js/ArchivoMaestro.js?v=3"></script>
</body>
</html>
