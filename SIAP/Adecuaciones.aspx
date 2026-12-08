<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="Adecuaciones.aspx.cs" Inherits="SIAP.Adecuaciones" %>
<!DOCTYPE html>
<html xmlns="http://www.w3.org/1999/xhtml" lang="es">
<head runat="server">
    <meta http-equiv="Content-Type" content="text/html; charset=utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, shrink-to-fit=no" />
    <title>Adecuaciones | SIAP</title>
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
        .zona-pdf { border: 2px dashed #BC955C; border-radius: .9rem; background: #faf7f1; padding: 1.4rem; text-align: center; cursor: pointer; transition: background .15s; }
        .zona-pdf.encima { background: #f1e9d8; }
        .zona-pdf i { font-size: 1.8rem; color: #9F2241; }
        .num { text-align: right; white-space: nowrap; font-variant-numeric: tabular-nums; }
        .mono { font-family: Consolas, monospace; font-size: .74rem; letter-spacing: .2px; }
        .tarjeta { border-left: 5px solid #A7AAAD; }
        .tarjeta.lista { border-left-color: #235B4E; }
        .tarjeta.errores { border-left-color: #9F2241; }
        .tarjeta.importada { border-left-color: #235B4E; background: #f3f8f6; }
        .tarjeta.importada input, .tarjeta.importada select, .tarjeta.importada textarea { pointer-events: none; background: #f3f8f6; }
        .orden { background: #10312B; color: #fff; border-radius: .5rem; padding: .2rem .55rem; font-size: .72rem; font-weight: 700; }
        .tipo { background: #BC955C; color: #fff; border-radius: .5rem; padding: .2rem .55rem; font-size: .72rem; font-weight: 700; }
        .estado { border-radius: .5rem; padding: .2rem .55rem; font-size: .72rem; font-weight: 700; }
        .estado.ok { background: #e3f1ec; color: #235B4E; }
        .estado.mal { background: #f8e3e8; color: #9F2241; }
        .estado.hecho { background: #235B4E; color: #fff; }
        .estado.leyendo { background: #eef0f2; color: #555; }
        .contador { display: flex; flex-wrap: wrap; gap: 1.2rem; font-size: .8rem; padding: .5rem .8rem; background: #f6f7f8; border-radius: .6rem; }
        .contador b { display: block; font-size: .64rem; text-transform: uppercase; color: #777; letter-spacing: .3px; }
        .contador span { font-weight: 700; font-variant-numeric: tabular-nums; }
        .contador .falta.mal span { color: #9F2241; }
        .contador .falta.ok span { color: #235B4E; }
        .msg { font-size: .78rem; border-radius: .5rem; padding: .4rem .7rem; margin-top: .4rem; }
        .msg ul { margin: 0; padding-left: 1.1rem; }
        .msg.error { background: #fbeef1; color: #7a1a33; }
        .msg.aviso { background: #fdf5e6; color: #7a5310; }
        .msg.lectura { background: #eef0f2; color: #444; }
        table.movs { width: 100%; }
        table.movs th { font-size: .66rem; text-transform: uppercase; color: #777; font-weight: 700; padding: .35rem .3rem; border-bottom: 1px solid #e9ecef; }
        table.movs td { font-size: .78rem; padding: .35rem .3rem; vertical-align: top; border-bottom: 1px solid #f1f1f1; }
        table.movs tr.con-error td { background: #fdf3f5; }
        table.movs tr.contraparte td { color: #888; background: #fafafa; }
        table.movs input, table.movs select { font-size: .76rem; padding: .15rem .35rem; height: auto; }
        .in-clave { width: 100%; min-width: 300px; }
        .in-importe { width: 115px; text-align: right; }
        .linea-cal { display: flex; gap: .25rem; align-items: center; margin-bottom: .2rem; }
        .linea-cal select { width: 72px; }
        .linea-cal input { width: 105px; text-align: right; }
        .papel { font-size: .66rem; font-weight: 700; border-radius: .35rem; padding: .1rem .4rem; white-space: nowrap; }
        .papel.CEDE { background: #f8e3e8; color: #9F2241; }
        .papel.RECIBE, .papel.LIBERA { background: #e3f1ec; color: #235B4E; }
        .papel.CONTRAPARTE { background: #eef0f2; color: #666; }
        .papel.NO { background: #9F2241; color: #fff; }
        .info-clave { font-size: .7rem; margin-top: .2rem; }
        .info-clave .nueva { color: #8a6d3b; font-weight: 700; }
        .info-clave .obra { color: #235B4E; }
        .err-fila { font-size: .7rem; color: #9F2241; margin-top: .2rem; }
        .btn-mini { padding: .1rem .4rem; font-size: .7rem; margin: 0; }
        .disp { font-size: .7rem; color: #555; white-space: nowrap; }
        .disp .poco { color: #9F2241; font-weight: 700; }
        .barra-acciones { position: sticky; bottom: 0; z-index: 5; background: rgba(255,255,255,.96); border-top: 1px solid #eee; }
        .kpi { background: #fff; border-radius: .9rem; border: 1px solid #eee; padding: .6rem .9rem; }
        .kpi b { display: block; font-size: .64rem; text-transform: uppercase; color: #888; letter-spacing: .3px; }
        .kpi span { font-size: 1.05rem; font-weight: 700; color: #10312B; font-variant-numeric: tabular-nums; }
        .kpi small { color: #777; font-size: .7rem; }
        .grupo { border: 1px solid #eee; border-radius: .9rem; margin-bottom: .9rem; overflow: hidden; background: #fff; }
        .grupo-cab { background: #f8f5ef; padding: .55rem .9rem; display: flex; flex-wrap: wrap; gap: .6rem; align-items: center; border-bottom: 1px solid #eee; }
        .grupo-cab .ofi { font-weight: 700; color: #9F2241; font-family: Consolas, monospace; }
        .grupo.sin .grupo-cab .ofi { color: #888; font-family: inherit; font-style: italic; }
        table.lista { width: 100%; font-size: .78rem; }
        table.lista th { font-size: .64rem; text-transform: uppercase; color: #888; font-weight: 700; padding: .4rem .6rem; border-bottom: 1px solid #eee; }
        table.lista td { padding: .45rem .6rem; border-bottom: 1px solid #f4f4f4; vertical-align: middle; }
        table.lista tr:last-child td { border-bottom: 0; }
        table.lista tr:hover td { background: #fcfbf8; }
        .chip { display: inline-block; border-radius: .45rem; padding: .12rem .5rem; font-size: .68rem; font-weight: 700; }
        .chip.e1 { background: #eef0f2; color: #555; } .chip.e2 { background: #f6eddc; color: #8a6d3b; } .chip.e3 { background: #e3f1ec; color: #235B4E; } .chip.e4 { background: #f8e3e8; color: #9F2241; }
        .chip.tipo { background: #BC955C; color: #fff; }
        .acc .btn { padding: .2rem .5rem; font-size: .68rem; margin: 0 .1rem .1rem 0; }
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
            <li class="breadcrumb-item text-sm text-white active" aria-current="page">Adecuaciones</li>
          </ol>
          <h6 class="font-weight-bolder text-white mb-0">Gestión de adecuaciones</h6>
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
            <div class="d-flex flex-wrap gap-2 align-items-center mb-3">
                <a href="CapturaAdecuacion.aspx" class="btn btn-sm text-white mb-0" style="background:#9F2241;"><i class="fa-solid fa-plus me-1"></i>Nueva adecuación (captura)</a>
                <a href="ImportarAdecuaciones.aspx" class="btn btn-sm text-white mb-0" style="background:#621132;"><i class="fa-solid fa-file-import me-1"></i>Importar PDF de SIAHE</a>
                <a href="DetalleAdecuacion.aspx" class="btn btn-sm btn-outline-primary mb-0"><i class="fa-solid fa-stream me-1"></i>Afectaciones</a>
                <button type="button" id="btnExcel" class="btn btn-sm text-white mb-0" style="background:#235B4E;" title="Reporte para comparar con su control en Excel (con los filtros de abajo)"><i class="fa-solid fa-file-excel me-1"></i>Reporte en Excel</button>
            </div>
            <div class="row g-2 mb-3" id="kpis"></div>
            <div class="glass-card p-3">
                <div class="row g-2 mb-3 align-items-end">
                    <div class="col-md-1"><label class="form-label text-xs mb-0">Ejercicio</label><select class="form-select form-select-sm" id="fEjercicio"></select></div>
                    <div class="col-md-2"><label class="form-label text-xs mb-0">Estatus</label><select class="form-select form-select-sm" id="fEstatus">
                        <option value="">Todos</option><option value="1">En formulación</option><option value="2">En trámite</option><option value="3">Registrada</option><option value="4">Cancelada</option></select></div>
                    <div class="col-md-2"><label class="form-label text-xs mb-0">Tipo</label><select class="form-select form-select-sm" id="fTipo">
                        <option value="">Todos</option><option value="ET">ET Traspaso</option><option value="EA">EA Ampliación</option><option value="ER">ER Reducción</option>
                        <option value="EL">EL Liberación</option><option value="EC">EC Recalendarización</option></select></div>
                    <div class="col-md-2"><label class="form-label text-xs mb-0">Desde</label><input type="date" class="form-control form-control-sm" id="fDesde" /></div>
                    <div class="col-md-2"><label class="form-label text-xs mb-0">Hasta</label><input type="date" class="form-control form-control-sm" id="fHasta" /></div>
                    <div class="col-md-3"><label class="form-label text-xs mb-0">Buscar</label><input class="form-control form-control-sm" id="fTexto" placeholder="Solicitud, oficio, concepto o clave" /></div>
                </div>
                <div id="lista"><div class="vacio">Cargando…</div></div>
            </div>
        </div>
    </main>

    <!-- Oficio de autorización -->
    <div class="modal fade" id="modalOficio" tabindex="-1" aria-hidden="true">
        <div class="modal-dialog">
            <div class="modal-content">
                <div class="modal-header" style="background:#9F2241;">
                    <h6 class="modal-title text-white" id="ofTitulo">Oficio de autorización</h6>
                    <button type="button" class="btn-close btn-close-white" data-bs-dismiss="modal" aria-label="Cerrar"></button>
                </div>
                <div class="modal-body">
                    <input type="hidden" id="ofId" />
                    <div class="row g-2">
                        <div class="col-8"><label class="form-label text-xs mb-1">Número de oficio *</label><input class="form-control form-control-sm mono" id="ofNum" /></div>
                        <div class="col-4"><label class="form-label text-xs mb-1">Fecha</label><input type="date" class="form-control form-control-sm" id="ofFecha" /></div>
                        <div class="col-12"><label class="form-label text-xs mb-1">Observaciones</label><textarea class="form-control form-control-sm" rows="2" id="ofObs"></textarea></div>
                        <div class="col-12"><label class="form-label text-xs mb-1">Carátula escaneada (PDF)</label>
                            <div class="d-flex gap-2"><input type="file" accept="application/pdf,.pdf" class="form-control form-control-sm" id="ofArchivo" />
                            <a class="btn btn-sm btn-outline-secondary mb-0 text-nowrap" id="ofVer" target="_blank" style="display:none;">Ver carátula</a></div>
                            <div class="text-xs text-muted mt-1">Si ya tiene una, la nueva la reemplaza.</div></div>
                    </div>
                    <div class="text-xs text-muted mt-2" id="ofResumen"></div>
                </div>
                <div class="modal-footer">
                    <button type="button" class="btn btn-sm btn-outline-secondary mb-0" data-bs-dismiss="modal">Cerrar</button>
                    <button type="button" class="btn btn-sm text-white mb-0" style="background:#9F2241;" id="btnGuardarOficio">Guardar</button>
                </div>
            </div>
        </div>
    </div>

    <script src="assets/js/core/popper.min.js"></script>
    <script src="assets/js/core/bootstrap.min.js"></script>
    <script src="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.all.min.js"></script>
    <script src="assets/js/AdecuacionesLista.js?v=3"></script>
</body>
</html>
