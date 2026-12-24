<%@ Page Language="C#" AutoEventWireup="true" %>
<script runat="server">
    // Sin sesión: al Login con aviso de sesión expirada. Sin permiso: al Menú.
    protected void Page_Load(object sender, EventArgs e) { SIAP.Seguridad.Requerir(this, "VerMinistraciones"); }
</script>
<!DOCTYPE html>
<html xmlns="http://www.w3.org/1999/xhtml" lang="es">
<head runat="server">
    <meta http-equiv="Content-Type" content="text/html; charset=utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, shrink-to-fit=no" />
    <title>Ministración | SIAP</title>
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
        .paso { display: inline-flex; width: 1.6rem; height: 1.6rem; border-radius: 50%; background: #9F2241; color: #fff; font-size: .8rem; font-weight: 700; align-items: center; justify-content: center; margin-right: .5rem; }
        .num { text-align: right; white-space: nowrap; font-variant-numeric: tabular-nums; }
        .mono { font-family: Consolas, monospace; font-size: .74rem; letter-spacing: .2px; }
        .chip { border-radius: .5rem; padding: .2rem .55rem; font-size: .72rem; font-weight: 700; display: inline-block; }
        .chip.tipo { background: #10312B; color: #fff; }
        .chip.gris { background: #eef0f2; color: #555; }
        .chip.ok { background: #e3f1ec; color: #235B4E; }
        .chip.mal { background: #f8e3e8; color: #9F2241; }
        .chip.hecho { background: #235B4E; color: #fff; }
        .chip.cancelada { background: #6c757d; color: #fff; }
        .ayuda { font-size: .72rem; color: #6c757d; }
        table.renglones { width: 100%; }
        table.renglones th { font-size: .64rem; text-transform: uppercase; color: #777; font-weight: 700; padding: .3rem .25rem; border-bottom: 1px solid #e9ecef; text-align: center; }
        table.renglones td { padding: .25rem; vertical-align: middle; border-bottom: 1px solid #f3f3f3; }
        table.renglones input { font-size: .78rem; padding: .2rem .35rem; height: auto; text-align: center; font-family: Consolas, monospace; text-transform: uppercase; }
        table.renglones input.imp { text-align: right; font-family: inherit; }
        table.renglones input.desc { text-align: left; font-family: inherit; text-transform: none; }
        .seg-1 { width: 46px; } .seg-2 { width: 54px; } .seg-pf { width: 96px; }
        .contador { display: flex; flex-wrap: wrap; gap: 1.2rem; font-size: .8rem; padding: .5rem .8rem; background: #f6f7f8; border-radius: .6rem; }
        .contador b { display: block; font-size: .64rem; text-transform: uppercase; color: #777; letter-spacing: .3px; }
        .contador span { font-weight: 700; font-variant-numeric: tabular-nums; }
        .contador .mal span { color: #9F2241; } .contador .ok span { color: #235B4E; }
        .renglon-card { border: 1px solid #ececec; border-left: 5px solid #A7AAAD; border-radius: .8rem; padding: .7rem .9rem; margin-bottom: .8rem; }
        .renglon-card.cuadra { border-left-color: #235B4E; }
        .renglon-card.nocuadra { border-left-color: #9F2241; }
        .enlace { font-family: Consolas, monospace; font-weight: 700; color: #10312B; letter-spacing: .5px; }
        .fuentes { display: flex; flex-wrap: wrap; gap: .4rem; margin: .4rem 0; }
        .fuente { border: 1px solid #d8d2c4; border-radius: .6rem; padding: .25rem .6rem; font-size: .72rem; cursor: pointer; background: #fff; }
        .fuente:hover { background: #faf7f1; }
        .fuente.elegida { border-color: #9F2241; background: #fbeef1; }
        .fuente.coincide { box-shadow: 0 0 0 2px #235B4E inset; }
        .fuente b { font-variant-numeric: tabular-nums; }
        .fuente .fa-square-check { color: #9F2241; }
        .todos-oficios { cursor: pointer; text-decoration: underline; }
        .diag li.MOVIMIENTO, .diag li.SALE, .diag li.ENTRA { font-weight: 600; }
        details.rastreo { margin-top: .5rem; }
        details.rastreo summary { cursor: pointer; font-weight: 700; color: #9F2241; font-size: .78rem; }
        .rm { font-size: .72rem; padding: .1rem 0; border-bottom: 1px dashed #eee; white-space: normal; }
        .rm.neg b { color: #b3122f; } .rm.pos b { color: #235B4E; }
        .rm.sin-marcar { background: #fff6e5; }
        .rm-c { font-size: .66rem; color: #6c757d; font-family: Consolas, monospace; white-space: normal; }
        .etq-sm { font-size: .6rem; background: #BC955C; color: #fff; border-radius: .6rem; padding: .05rem .4rem; }
        table.claves { width: 100%; font-size: .74rem; }
        table.claves th { font-size: .62rem; text-transform: uppercase; color: #777; font-weight: 700; padding: .3rem; border-bottom: 1px solid #e9ecef; position: sticky; top: 0; background: #fff; }
        table.claves td { padding: .25rem .3rem; border-bottom: 1px solid #f5f5f5; }
        table.claves tr.fuera td { color: #aaa; text-decoration: line-through; }
        table.claves tr.editada td { background: #fdf8ec; }
        table.claves input { width: 120px; text-align: right; font-size: .74rem; padding: .1rem .3rem; height: auto; }
        .tabla-claves { max-height: 340px; overflow: auto; border: 1px solid #f0f0f0; border-radius: .5rem; }
        .diag { font-size: .76rem; border-radius: .5rem; padding: .45rem .7rem; margin-top: .45rem; background: #fdf5e6; color: #6b4a10; }
        .diag ul { margin: .2rem 0 0; padding-left: 1.1rem; }
        .diag li.TRAMITE, .diag li.FORMULACION { color: #7a1a33; font-weight: 600; }
        .msg { font-size: .78rem; border-radius: .5rem; padding: .4rem .7rem; margin-top: .4rem; }
        .msg ul { margin: 0; padding-left: 1.1rem; }
        .msg.error { background: #fbeef1; color: #7a1a33; }
        .msg.aviso { background: #fdf5e6; color: #7a5310; }
        .msg.bien { background: #e3f1ec; color: #1d4d42; }
        .pie-captura { position: sticky; bottom: 0; z-index: 6; background: rgba(255,255,255,.97); border-top: 1px solid #eee; }
        .solo-lectura input, .solo-lectura select, .solo-lectura textarea { pointer-events: none; background: #f6f6f6 !important; }
        .btn-mini { padding: .1rem .4rem; font-size: .7rem; margin: 0; }
        #filasRenglones .imp[data-auto="1"] { background: #f7f3ec; }
    </style>
    <script src="assets/js/SesionExpirada.js"></script>
</head>
<body>
    <nav class="navbar navbar-main navbar-expand-lg px-0 mx-4 shadow-none border-radius-xl mt-3 mx-3 bg-gradient-primary" id="navbarBlur" data-scroll="false">
      <div class="container-fluid py-1 px-3">
        <nav aria-label="breadcrumb">
          <ol class="breadcrumb bg-transparent mb-0 pb-0 pt-1 px-0 me-sm-6 me-5">
            <li class="breadcrumb-item text-sm"><a class="opacity-5 text-white" href="Menu.aspx">Menú</a></li>
            <li class="breadcrumb-item text-sm"><a class="opacity-5 text-white" href="Ministraciones.aspx">Ministraciones</a></li>
            <li class="breadcrumb-item text-sm text-white active" aria-current="page">Volante</li>
          </ol>
          <h6 class="font-weight-bolder text-white mb-0" id="titulo">Nueva ministración</h6>
        </nav>
        <div class="collapse navbar-collapse mt-sm-0 mt-2 me-md-0 me-sm-4" id="navbar">
          <div class="ms-md-auto pe-md-3 d-flex align-items-center gap-2">
            <a href="Ministraciones.aspx" class="btn btn-outline-white btn-sm mb-0 shadow-sm"><i class="fa-solid fa-arrow-left me-2"></i> Regresar</a>
          </div>
        </div>
      </div>
    </nav>

    <main class="main-content mt-4">
        <div class="container-fluid py-3">
            <!-- 1. Datos del volante -->
            <div class="glass-card p-3 mb-3" id="cardVolante">
                <div class="d-flex flex-wrap gap-2 align-items-center mb-2">
                    <h6 class="sec-titulo mb-0"><span class="paso">1</span>Datos del volante</h6>
                    <span class="chip gris" id="chipEstatus">Nueva</span>
                    <span class="chip tipo" id="chipTipo" style="display:none;"></span>
                    <span class="ayuda" id="lblTipoFolio"></span>
                </div>
                <div class="row g-2">
                    <div class="col-md-1"><label class="form-label text-xs mb-0">Ejercicio</label><select class="form-select form-select-sm" id="cEjercicio"></select></div>
                    <div class="col-md-2"><label class="form-label text-xs mb-0">Folio (No. de ministración) *</label><input class="form-control form-control-sm mono" id="cFolio" placeholder="202601-MM00047" maxlength="30" /></div>
                    <div class="col-md-2"><label class="form-label text-xs mb-0">Mes *</label><select class="form-select form-select-sm" id="cMes"></select></div>
                    <div class="col-md-1"><label class="form-label text-xs mb-0">Tipo</label><input class="form-control form-control-sm mono" id="cTipoClave" placeholder="0001" list="lstTipos" maxlength="10" /><datalist id="lstTipos"></datalist></div>
                    <div class="col-md-4"><label class="form-label text-xs mb-0">Tipo de ministración (descripción)</label><input class="form-control form-control-sm" id="cTipoDesc" placeholder="PROYECTO INSTITUCIONAL: GASTOS DE OPERACIÓN RECURSOS DEL EJERCICIO (LD)" maxlength="300" /></div>
                    <div class="col-md-2"><label class="form-label text-xs mb-0">Importe del volante *</label><input type="number" step="0.01" min="0" class="form-control form-control-sm text-end" id="cImporte" /></div>
                    <div class="col-md-2"><label class="form-label text-xs mb-0">Fecha del volante</label><input type="date" class="form-control form-control-sm" id="cFecha" /></div>
                    <div class="col-md-6"><label class="form-label text-xs mb-0">Concepto</label><input class="form-control form-control-sm" id="cConcepto" placeholder="Ministración Mes de ENERO 2026" maxlength="500" /></div>
                    <div class="col-md-4"><label class="form-label text-xs mb-0">Volante escaneado (PDF)</label>
                        <div class="d-flex gap-1"><input type="file" accept="application/pdf,.pdf" class="form-control form-control-sm" id="cPdf" />
                        <a class="btn btn-sm btn-outline-secondary mb-0 text-nowrap" id="btnVerVolante" target="_blank" style="display:none;">Ver volante</a></div>
                        <div class="ayuda" id="lblPdf">Se sube al guardar.</div></div>
                </div>
            </div>

            <!-- 2. Renglones del volante -->
            <div class="glass-card p-3 mb-3" id="cardRenglones">
                <div class="d-flex flex-wrap gap-2 align-items-center mb-1">
                    <h6 class="sec-titulo mb-0"><span class="paso">2</span>Renglones del volante (enlace con las claves)</h6>
                </div>
                <div class="ayuda mb-2">Capture cada renglón como viene en el volante: <b>TR FTE SFTE RM PF DM PROY</b> e importe. P. ej. <span class="mono">1 5 S 28 C001-00 2 A</span> por 14,680,906.39.</div>
                <div class="table-responsive"><table class="renglones"><thead><tr>
                    <th>#</th><th>TR</th><th>FTE</th><th>SFTE</th><th>RM</th><th>PF</th><th>DM</th><th>PROY</th><th>Importe</th><th class="text-start">Fondo y/o financiamiento (opcional)</th><th></th>
                </tr></thead><tbody id="filasRenglones"></tbody></table></div>
                <div class="d-flex flex-wrap gap-2 align-items-center mt-2">
                    <button type="button" class="btn btn-sm btn-link mb-0 px-0" id="btnAgregarRenglon"><i class="fa-solid fa-plus me-1"></i>Agregar renglón</button>
                    <span class="ms-auto contador" id="contRenglones"></span>
                </div>
            </div>

            <!-- 3. Oficio y búsqueda -->
            <div class="glass-card p-3 mb-3" id="cardBuscar">
                <div class="d-flex flex-wrap gap-2 align-items-center mb-2">
                    <h6 class="sec-titulo mb-0"><span class="paso">3</span>Oficio(s) y claves que reciben</h6>
                </div>
                <div class="row g-2 align-items-end">
                    <div class="col-md-6"><label class="form-label text-xs mb-0">Oficio(s) con los que se ministra</label>
                        <select class="form-select form-select-sm" id="cFuente"><option value="">Automático: el oficio o los oficios que cuadran con el volante</option></select></div>
                    <div class="col-md-6 d-flex gap-2">
                        <button type="button" class="btn btn-sm text-white mb-0" style="background:#9F2241;" id="btnBuscar"><i class="fa-solid fa-magnifying-glass me-1"></i>Buscar claves</button>
                        <span class="ayuda align-self-center">Trae todas las claves de cada enlace con lo <b>por ministrar del mes</b> de cada oficio. Un volante puede juntar varios oficios: en cada renglón se marcan uno o varios.</span>
                    </div>
                </div>
                <div id="mensajes"></div>
                <div id="resultado" class="mt-3"></div>
            </div>
        </div>
        <div id="historial" class="px-3 pb-3" style="display:none;"></div>
        <div class="pie-captura p-2 px-3 d-flex flex-wrap justify-content-end gap-2 align-items-center" id="pie">
            <span class="contador me-auto" id="contTotal"></span>
            <button type="button" class="btn btn-sm btn-outline-secondary mb-0" id="btnCorregirFolio" style="display:none;" title="Solo Administrador: corrige el número de ministración sin tocar nada más">Corregir folio</button>
            <button type="button" class="btn btn-sm btn-outline-danger mb-0" id="btnEliminar" style="display:none;">Eliminar borrador</button>
            <button type="button" class="btn btn-sm btn-outline-danger mb-0" id="btnCancelar" style="display:none;">Cancelar ministración</button>
            <button type="button" class="btn btn-sm btn-outline-primary mb-0" id="btnGuardar">Guardar borrador</button>
            <button type="button" class="btn btn-sm text-white mb-0" style="background:#235B4E;" id="btnRegistrar" disabled>Registrar ministración</button>
        </div>
    </main>

    <script src="assets/js/core/popper.min.js"></script>
    <script src="assets/js/core/bootstrap.min.js"></script>
    <script src="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.all.min.js"></script>
    <script>var ES_ADMIN = <%= (Session["UsuarioRol"] != null && Session["UsuarioRol"].ToString() == "Administrador") ? "true" : "false" %>;</script>
    <script src="assets/js/Historial.js?v=2"></script>
    <script src="assets/js/CapturaMinistracion.js?v=8"></script>
</body>
</html>
