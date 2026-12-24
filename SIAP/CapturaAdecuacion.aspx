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
    <title>Captura de adecuación | SIAP</title>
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
        .bloqueado { background: #f3f3f3 !important; }
        .sugerencias { position: absolute; z-index: 30; background: #fff; border: 1px solid #ddd; border-radius: .5rem; box-shadow: 0 8px 20px rgba(0,0,0,.12); max-height: 280px; overflow-y: auto; width: 100%; }
        .sugerencias div { padding: .35rem .6rem; cursor: pointer; font-size: .72rem; border-bottom: 1px solid #f3f3f3; }
        .sugerencias div:hover, .sugerencias div.activa { background: #faf7f1; }
        .sugerencias small { color: #777; display: block; }
        .celda-clave { position: relative; }
        .pie-captura { position: sticky; bottom: 0; z-index: 6; background: rgba(255,255,255,.97); border-top: 1px solid #eee; }
        .paso-off { opacity: .45; pointer-events: none; }
        .prorr-card { border: 1px solid #e9e1d3; background: #fcfaf6; border-radius: .6rem; padding: .75rem 1rem; }
        table.prorr { border-collapse: collapse; font-size: .78rem; }
        table.prorr th, table.prorr td { padding: .3rem .5rem; border-bottom: 1px solid #eee; white-space: nowrap; }
        table.prorr th { font-size: .68rem; text-transform: uppercase; color: #8392ab; font-weight: 700; }
        table.prorr .num { text-align: right; font-variant-numeric: tabular-nums; }
        table.prorr tfoot td { font-weight: 700; border-top: 2px solid #ddd; }
        .btn-prorr { border: 1px solid #b38e5d; color: #7a5c2e; background: #fff; }
        .btn-prorr.ok { border-color: #2dce89; color: #1a7a52; }
        .btn-prorr.mal { border-color: #9f2241; color: #9f2241; }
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
            <li class="breadcrumb-item text-sm text-white active" aria-current="page">Captura</li>
          </ol>
          <h6 class="font-weight-bolder text-white mb-0" id="titulo">Nueva adecuación</h6>
        </nav>
        <div class="collapse navbar-collapse mt-sm-0 mt-2 me-md-0 me-sm-4" id="navbar">
          <div class="ms-md-auto pe-md-3 d-flex align-items-center gap-2">
            <a href="Adecuaciones.aspx" class="btn btn-outline-white btn-sm mb-0 shadow-sm"><i class="fa-solid fa-arrow-left me-2"></i> Regresar</a>
          </div>
        </div>
      </div>
    </nav>

    <main class="main-content mt-4">
        <div class="container-fluid py-3">
            <!-- 1. Encabezado -->
            <div class="glass-card p-3 mb-3">
                <div class="d-flex flex-wrap gap-2 align-items-center mb-2">
                    <h6 class="sec-titulo mb-0"><span class="paso">1</span>Encabezado de la adecuación</h6>
                    <span class="estado leyendo" id="chipEstatus">Nueva</span>
                    <span class="text-xs text-muted" id="lblOrigen"></span>
                </div>
                <div class="row g-2">
                    <div class="col-md-2"><label class="form-label text-xs mb-0">Ejercicio</label><select class="form-select form-select-sm" id="cEjercicio"></select></div>
                    <div class="col-md-4"><label class="form-label text-xs mb-0">Oficio de autorización</label>
                        <input class="form-control form-control-sm mono" id="cOficio" list="lstOficios" placeholder="SF/SUBE/0000/2026 (si no ha llegado, déjelo vacío)" />
                        <datalist id="lstOficios"></datalist></div>
                    <div class="col-md-2"><label class="form-label text-xs mb-0">Fecha del oficio</label><input type="date" class="form-control form-control-sm" id="cFechaOficio" /></div>
                    <div class="col-md-4 d-flex align-items-end gap-2">
                        <button type="button" class="btn btn-sm btn-outline-primary mb-0 text-nowrap" id="btnGuardarOficio" style="display:none;">Guardar oficio</button>
                        <span class="text-xs text-muted" id="lblOficio">Un oficio puede tener varias adecuaciones. Si no existe, se da de alta al guardar.</span></div>

                    <div class="col-md-2"><label class="form-label text-xs mb-0">Tipo de adecuación *</label>
                        <select class="form-select form-select-sm" id="cTipo">
                            <option value="">Elija…</option><option value="ET">ET · Traspaso</option><option value="EA">EA · Ampliación</option>
                            <option value="ER">ER · Reducción</option><option value="EL">EL · Liberación</option><option value="EC">EC · Recalendarización</option>
                        </select></div>
                    <div class="col-md-3"><label class="form-label text-xs mb-0">No. de solicitud *</label><input class="form-control form-control-sm mono" id="cSolicitud" placeholder="21111206ET10001" /></div>
                    <div class="col-md-2"><label class="form-label text-xs mb-0">Fecha de la adecuación *</label><input type="date" class="form-control form-control-sm" id="cFecha" /></div>
                    <div class="col-md-2"><label class="form-label text-xs mb-0">Monto *</label><input type="number" step="0.01" min="0" class="form-control form-control-sm text-end" id="cTotal" /></div>
                    <div class="col-md-3"><label class="form-label text-xs mb-0">PDF de la adecuación</label>
                        <div class="d-flex gap-1"><input type="file" accept="application/pdf,.pdf" class="form-control form-control-sm" id="cPdf" />
                        <a class="btn btn-sm btn-outline-secondary mb-0 text-nowrap" id="btnVerPdf" target="_blank" style="display:none;">Ver PDF</a></div></div>
                    <div class="col-12"><label class="form-label text-xs mb-0">Concepto</label><textarea class="form-control form-control-sm" rows="2" id="cConcepto"></textarea></div>
                    <div class="col-md-6" id="boxCancelacion" style="display:none;"><label class="form-label text-xs mb-0">Origen del recurso</label>
                        <select class="form-select form-select-sm" id="cCancelacion"><option value="">Las claves que ceden (normal)</option></select></div>
                    <div class="col-md-6 d-flex align-items-end" id="boxCancelacionAyuda" style="display:none !important;">
                        <span class="text-xs text-muted" id="lblCancelacion"></span></div>
                </div>
                <div class="text-xs text-muted mt-2" id="lblTipo">El tipo no se puede cambiar después de guardar el encabezado.</div>
                <div class="d-flex justify-content-end mt-2" id="barraEncabezado">
                    <button type="button" class="btn btn-sm text-white mb-0" style="background:#9F2241;" id="btnGuardarEncabezado">Guardar encabezado y capturar movimientos</button>
                </div>
            </div>

            <!-- 2. Movimientos -->
            <div class="glass-card p-3 mb-3 paso-off" id="cardMovs">
                <div class="d-flex flex-wrap gap-2 align-items-center mb-2">
                    <h6 class="sec-titulo mb-0"><span class="paso">2</span>Movimientos</h6>
                    <span class="text-xs text-muted" id="lblReglas"></span>
                </div>
                <div class="contador mb-2" id="contador"></div>
                <div id="mensajes"></div>
                <div class="table-responsive mt-2"><table class="movs"><thead><tr>
                    <th style="width:38px;">Sec.</th><th>Clave presupuestal</th><th style="width:150px;">T/O</th><th style="width:150px;" class="num">Importe</th>
                    <th style="width:330px;">Calendario (DE – AL · importe por mes)</th><th style="width:160px;">Disponible</th><th style="width:30px;"></th>
                </tr></thead><tbody id="filas"></tbody></table></div>
                <button type="button" class="btn btn-sm btn-link mb-0 px-0" id="btnAgregar"><i class="fa-solid fa-plus me-1"></i>Agregar movimiento</button>
                <div id="boxProrrateo" class="mt-3" style="display:none;"></div>
            </div>
        </div>
        <div id="historial" class="px-3 pb-3" style="display:none;"></div>
        <div class="pie-captura p-2 px-3 d-flex flex-wrap justify-content-end gap-2 align-items-center" id="pie" style="display:none !important;">
            <span class="text-xs text-muted me-auto" id="lblPie"></span>
            <a class="btn btn-sm btn-outline-secondary mb-0" id="btnAfectaciones" target="_blank" rel="opener">Ver afectaciones</a>
            <button type="button" class="btn btn-sm btn-outline-danger mb-0" id="btnCancelar">Cancelar adecuación</button>
            <button type="button" class="btn btn-sm btn-outline-danger mb-0" id="btnAnular" style="display:none;" title="Administrador o usuario con la facultad: devuelve el recurso a las claves">Cancelar adecuación registrada</button>
            <button type="button" class="btn btn-sm btn-outline-primary mb-0" id="btnGuardar">Guardar</button>
            <button type="button" class="btn btn-sm text-white mb-0" style="background:#BC955C;" id="btnTramite">Enviar a trámite</button>
            <button type="button" class="btn btn-sm text-white mb-0" style="background:#235B4E;" id="btnRegistrar">Registrar</button>
        </div>
    </main>

    <script src="assets/js/core/popper.min.js"></script>
    <script src="assets/js/core/bootstrap.min.js"></script>
    <script src="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.all.min.js"></script>
    <script>var ES_ADMIN = <%= (Session["UsuarioRol"] != null && Session["UsuarioRol"].ToString() == "Administrador") ? "true" : "false" %>;
        // Cancelar adecuaciones en trámite o registradas: Administrador o usuario con esa facultad (Usuarios)
        var PUEDE_CANCELAR = <%= ((Session["UsuarioRol"] != null && Session["UsuarioRol"].ToString() == "Administrador") || (Session["CancelarAdecuaciones"] is bool && (bool)Session["CancelarAdecuaciones"])) ? "true" : "false" %>;</script>
    <script src="assets/js/Historial.js?v=1"></script>
    <script src="assets/js/CapturaAdecuacion.js?v=8"></script>
</body>
</html>
