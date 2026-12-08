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
    <title>Importar adecuaciones | SIAP</title>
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
            <li class="breadcrumb-item text-sm text-white active" aria-current="page">Importar PDF de SIAHE</li>
          </ol>
          <h6 class="font-weight-bolder text-white mb-0">Importar adecuaciones</h6>
        </nav>
        <div class="collapse navbar-collapse mt-sm-0 mt-2 me-md-0 me-sm-4" id="navbar">
          <div class="ms-md-auto pe-md-3 d-flex align-items-center">
            <a href="DetalleAdecuacion.aspx" class="btn btn-outline-white btn-sm mb-0 me-2 shadow-sm">Afectaciones</a>
            <a href="Adecuaciones.aspx" class="btn btn-outline-white btn-sm mb-0 shadow-sm"><i class="fa-solid fa-arrow-left me-2"></i> Regresar</a>
          </div>
        </div>
      </div>
    </nav>

    <main class="main-content mt-4">
        <div class="container-fluid py-3">
            <div class="row g-3 mb-3">
                <!-- 1. Oficio -->
                <div class="col-lg-6">
                    <div class="glass-card p-3 h-100">
                        <h6 class="sec-titulo mb-2"><span class="paso">1</span>Oficio de autorización</h6>
                        <div class="row g-2 align-items-end">
                            <div class="col-3">
                                <label class="form-label text-xs mb-1">Ejercicio</label>
                                <select class="form-select form-select-sm" id="selEjercicio"></select>
                            </div>
                            <div class="col-9">
                                <label class="form-label text-xs mb-1">Oficio para las que no traigan uno propio</label>
                                <div class="d-flex gap-2">
                                    <select class="form-select form-select-sm" id="selOficio"></select>
                                    <button type="button" class="btn btn-sm btn-outline-primary mb-0 text-nowrap" id="btnNuevoOficio"><i class="fa-solid fa-plus me-1"></i>Nuevo</button>
                                </div>
                            </div>
                        </div>
                        <div class="d-flex flex-wrap gap-2 align-items-center mt-2">
                            <button type="button" class="btn btn-sm btn-outline-secondary mb-0" id="btnRelacion"><i class="fa-regular fa-clipboard me-1"></i>Pegar relación de oficios</button>
                            <span class="text-xs text-muted" id="lblRelacion">Copie de Excel las columnas de adecuación, oficio y fecha: cada tarjeta toma su oficio.</span>
                        </div>
                        <div class="text-xs text-muted mt-2" id="lblOficio">Si todavía no llega el oficio de Hacienda, se puede dejar sin oficio y asignarlo después.</div>
                    </div>
                </div>
                <!-- 2. Archivos -->
                <div class="col-lg-6">
                    <div class="glass-card p-3 h-100">
                        <h6 class="sec-titulo mb-2"><span class="paso">2</span>PDF de adecuación (SIAHE)</h6>
                        <label class="zona-pdf w-100 mb-0" id="zonaPdf">
                            <i class="fa-solid fa-file-pdf"></i>
                            <div class="text-sm mt-1"><b>Arrastre aquí los PDF</b> o haga clic para elegirlos</div>
                            <div class="text-xs text-muted">Puede subir varios a la vez; se ordenan por fecha. Los documentos escaneados se capturan a mano.</div>
                            <input type="file" id="inPdf" accept="application/pdf,.pdf" multiple style="display:none;" />
                        </label>
                    </div>
                </div>
            </div>

            <!-- 3. Revisión -->
            <div class="glass-card p-3 mb-3" id="cardRevision" style="display:none;">
                <div class="d-flex justify-content-between flex-wrap gap-2 align-items-center mb-2">
                    <h6 class="sec-titulo"><span class="paso">3</span>Revisión <span class="text-xs text-muted fw-normal ms-2">Corrija lo que haga falta: se vuelve a validar al momento, en orden de fecha.</span></h6>
                    <div class="text-sm" id="resumen"></div>
                </div>
                <div id="lista"></div>
            </div>
            <div class="barra-acciones p-2 px-3 d-flex justify-content-end gap-2 align-items-center" id="barra" style="display:none !important;">
                <span class="text-xs text-muted me-auto" id="lblBarra"></span>
                <button type="button" class="btn btn-sm btn-outline-secondary mb-0" id="btnLimpiar">Quitar todo</button>
                <button type="button" class="btn btn-sm text-white mb-0" style="background:#235B4E;" id="btnImportarTodo"><i class="fa-solid fa-file-import me-2"></i>Importar en orden de fecha</button>
            </div>
        </div>
    </main>

    <!-- Nuevo oficio -->
    <div class="modal fade" id="modalOficio" tabindex="-1" aria-hidden="true">
        <div class="modal-dialog">
            <div class="modal-content">
                <div class="modal-header" style="background:#9F2241;">
                    <h6 class="modal-title text-white">Nuevo oficio de autorización</h6>
                    <button type="button" class="btn-close btn-close-white" data-bs-dismiss="modal" aria-label="Cerrar"></button>
                </div>
                <div class="modal-body">
                    <div class="row g-2">
                        <div class="col-8"><label class="form-label text-xs mb-1">Número de oficio *</label><input class="form-control form-control-sm" id="ofNum" placeholder="SH/SUBE/0000/2026" /></div>
                        <div class="col-4"><label class="form-label text-xs mb-1">Fecha</label><input type="date" class="form-control form-control-sm" id="ofFecha" /></div>
                        <div class="col-12"><label class="form-label text-xs mb-1">Observaciones</label><textarea class="form-control form-control-sm" rows="2" id="ofObs"></textarea></div>
                        <div class="col-12"><label class="form-label text-xs mb-1">Carátula escaneada (PDF, opcional)</label><input type="file" accept="application/pdf,.pdf" class="form-control form-control-sm" id="ofArchivo" /></div>
                    </div>
                </div>
                <div class="modal-footer">
                    <button type="button" class="btn btn-sm btn-outline-secondary mb-0" data-bs-dismiss="modal">Cancelar</button>
                    <button type="button" class="btn btn-sm text-white mb-0" style="background:#9F2241;" id="btnGuardarOficio">Guardar oficio</button>
                </div>
            </div>
        </div>
    </div>

    <!-- Relación de oficios pegada desde Excel -->
    <div class="modal fade" id="modalRelacion" tabindex="-1" aria-hidden="true">
        <div class="modal-dialog modal-lg">
            <div class="modal-content">
                <div class="modal-header" style="background:#9F2241;">
                    <h6 class="modal-title text-white">Relación de adecuaciones y oficios</h6>
                    <button type="button" class="btn-close btn-close-white" data-bs-dismiss="modal" aria-label="Cerrar"></button>
                </div>
                <div class="modal-body">
                    <div class="text-sm mb-2">En Excel seleccione las columnas <b>ADECUACION</b>, <b>OFICIO DE AUTORIZACION</b> y <b>FECHA DE OFICIO</b> (con o sin títulos), copie y pegue aquí. Se aceptan también otras columnas: se toman la solicitud, el oficio y la fecha de cada renglón.</div>
                    <textarea class="form-control mono" rows="12" id="txtRelacion" placeholder="21111206EA10002&#9;SF/SUBE/0050/2026&#9;22/01/2026"></textarea>
                    <div class="text-xs text-muted mt-2" id="lblRelacionPrev"></div>
                </div>
                <div class="modal-footer">
                    <button type="button" class="btn btn-sm btn-outline-secondary mb-0" data-bs-dismiss="modal">Cancelar</button>
                    <button type="button" class="btn btn-sm text-white mb-0" style="background:#9F2241;" id="btnAplicarRelacion">Aplicar</button>
                </div>
            </div>
        </div>
    </div>

    <script src="assets/js/core/popper.min.js"></script>
    <script src="assets/js/core/bootstrap.min.js"></script>
    <script src="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.all.min.js"></script>
    <script src="assets/js/ImportarAdecuaciones.js?v=5"></script>
</body>
</html>
