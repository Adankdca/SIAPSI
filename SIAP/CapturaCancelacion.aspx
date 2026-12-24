<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="CapturaCancelacion.aspx.cs" Inherits="SIAP.CapturaCancelacion" %>
<!DOCTYPE html>
<html xmlns="http://www.w3.org/1999/xhtml" lang="es">
<head runat="server">
    <meta http-equiv="Content-Type" content="text/html; charset=utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, shrink-to-fit=no" />
    <link rel="icon" type="image/png" href="assets/img/favicon.png" />
    <title>Cancelación de ministración | SIAP</title>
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
        .renglones input, .renglones select { font-size: .74rem; padding: .25rem .4rem; }
        .renglones td { vertical-align: middle; }
        .renglones .in-clave { min-width: 420px; }
        .renglones tr.con-error td { background: #fdf3f5; }
        .renglones .err { font-size: .66rem; color: #9F2241; }
        .saldos { font-size: .66rem; color: #5f6b70; }
        .saldos b { color: #235B4E; }
        .pie-captura { position: sticky; bottom: 0; background: #fff; border-top: 1px solid #ebe7e0; z-index: 5; }
        fieldset:disabled .btn-quitar, fieldset:disabled #btnAgregar { display: none; }
    </style>
    <script src="assets/js/SesionExpirada.js"></script>
</head>
<body class="g-sidenav-show">
    <nav class="navbar navbar-main navbar-expand-lg px-0 mx-4 shadow-none border-radius-xl mt-3 mx-3 bg-gradient-primary" id="navbarBlur" data-scroll="false">
      <div class="container-fluid py-1 px-3">
        <nav aria-label="breadcrumb">
          <ol class="breadcrumb bg-transparent mb-0 pb-0 pt-1 px-0 me-sm-6 me-5">
            <li class="breadcrumb-item text-sm"><a class="opacity-5 text-white" href="Menu.aspx">Menú</a></li>
            <li class="breadcrumb-item text-sm"><a class="opacity-5 text-white" href="Cancelaciones.aspx">Cancelaciones</a></li>
            <li class="breadcrumb-item text-sm text-white active" aria-current="page">Documento</li>
          </ol>
          <h6 class="font-weight-bolder text-white mb-0" id="titulo">Nueva cancelación de ministración</h6>
        </nav>
        <div class="collapse navbar-collapse mt-sm-0 mt-2 me-md-0 me-sm-4" id="navbar">
          <div class="ms-md-auto pe-md-3 d-flex align-items-center gap-2">
            <a href="Cancelaciones.aspx" class="btn btn-outline-white btn-sm mb-0 shadow-sm"><i class="fa-solid fa-arrow-left me-2"></i> Regresar</a>
          </div>
        </div>
      </div>
    </nav>

    <main class="main-content mt-4">
        <div class="container-fluid py-3">
            <fieldset id="editable">
            <div class="glass-card p-3 mb-3">
                <div class="d-flex flex-wrap align-items-center gap-2 mb-2">
                    <h6 class="sec-titulo mb-0"><span class="paso">1</span>Documento de cancelación</h6>
                    <span class="chip e1" id="chipEstatus">Nueva</span>
                    <span class="ayuda" id="lblOrigen"></span>
                </div>
                <div class="row g-2">
                    <div class="col-6 col-md-1"><label class="form-label text-xs mb-0">Ejercicio</label><select class="form-select form-select-sm" id="cEjercicio"></select></div>
                    <div class="col-6 col-md-3"><label class="form-label text-xs mb-0">No. de documento *</label><input class="form-control form-control-sm mono" id="cDocumento" placeholder="21111206OM10008" maxlength="30" /></div>
                    <div class="col-6 col-md-2"><label class="form-label text-xs mb-0">Fecha</label><input type="date" class="form-control form-control-sm" id="cFecha" /></div>
                    <div class="col-6 col-md-2"><label class="form-label text-xs mb-0">ABONO (importe total) *</label><input type="number" step="0.01" class="form-control form-control-sm text-end" id="cImporte" /></div>
                    <div class="col-12 col-md-4"><label class="form-label text-xs mb-0">PDF del documento (lo lee y llena todo)</label>
                        <div class="d-flex gap-1"><input type="file" accept="application/pdf" class="form-control form-control-sm" id="cPdf" />
                        <a class="btn btn-sm btn-outline-secondary mb-0" id="btnVerPdf" target="_blank" style="display:none;">Ver PDF</a></div>
                        <div class="text-xs mt-1" id="lblPdf"></div></div>
                    <div class="col-12"><label class="form-label text-xs mb-0">Concepto</label><input class="form-control form-control-sm" id="cConcepto" placeholder="CANCELACIÓN PARCIAL DE LA MINISTRACIÓN" /></div>
                </div>
            </div>

            <div class="glass-card p-3 mb-3">
                <h6 class="sec-titulo mb-1"><span class="paso">2</span>Renglones: qué se cancela de cada ministración</h6>
                <div class="ayuda mb-2">Cada renglón va al <b>mes de la ministración</b> (no al mes actual). Se puede cancelar parcial o total, sin pasar del saldo cancelable:
                    ministrado − (cancelado + gastos + reintegro). Al escribir la clave aparecen sus meses ministrados, del más antiguo al más reciente.</div>
                <div class="table-responsive"><table class="tb renglones"><thead><tr>
                    <th>#</th><th>Clave presupuestal</th><th>Mes</th><th>Orden de ministración</th><th class="num">Importe a cancelar</th><th class="num">Saldo del mes (doc.)</th><th class="num">Cancelable</th><th></th>
                </tr></thead><tbody id="filas"></tbody>
                <tfoot><tr><td colspan="4" class="text-end">Suma de renglones</td><td class="num" id="tSuma">$0.00</td><td colspan="3" id="tDif"></td></tr></tfoot></table></div>
                <button type="button" class="btn btn-sm btn-link mb-0 px-0" id="btnAgregar"><i class="fa-solid fa-plus me-1"></i>Agregar renglón</button>
            </div>
            </fieldset>
            <div class="mt-2" id="boxAdjuntar" style="display:none;">
                <label class="btn btn-sm btn-outline-secondary mb-0" for="cPdfAdjuntar"><i class="fa-solid fa-paperclip me-1"></i><span id="lblAdjuntar">Adjuntar PDF del documento</span></label>
                <input type="file" accept="application/pdf" id="cPdfAdjuntar" style="display:none;" />
                <span class="text-xs text-muted ms-2">Solo guarda el archivo; no cambia los datos de la cancelación.</span>
            </div>

            <div id="mensajes"></div>

            <div class="glass-card p-3 mb-3" id="cardUso" style="display:none;">
                <h6 class="sec-titulo mb-1"><span class="paso">3</span>Uso del recurso cancelado</h6>
                <div id="uso" class="text-sm"></div>
            </div>
        </div>
        <div id="historial" class="px-3 pb-3" style="display:none;"></div>
        <div class="pie-captura p-2 px-3 d-flex flex-wrap justify-content-end gap-2 align-items-center">
            <span class="text-xs text-muted me-auto" id="lblPie">En formulación todavía no afecta las ministraciones ni las claves.</span>
            <button type="button" class="btn btn-sm btn-outline-secondary mb-0" id="btnRevisar">Revisar</button>
            <button type="button" class="btn btn-sm btn-outline-danger mb-0" id="btnCancelar" style="display:none;">Cancelar</button>
            <button type="button" class="btn btn-sm btn-outline-primary mb-0" id="btnGuardar">Guardar</button>
            <button type="button" class="btn btn-sm text-white mb-0" style="background:#BC955C;" id="btnTramite">Enviar a trámite</button>
            <button type="button" class="btn btn-sm text-white mb-0" style="background:#235B4E;" id="btnRegistrar">Registrar</button>
        </div>
    </main>
    <script src="assets/js/core/popper.min.js"></script>
    <script src="assets/js/core/bootstrap.min.js"></script>
    <script src="assets/js/SweetAlert2/plugins/sweetAlert2/sweetalert2.all.min.js"></script>
    <script>var ES_ADMIN = <%= (Session["UsuarioRol"] != null && Session["UsuarioRol"].ToString() == "Administrador") ? "true" : "false" %>;</script>
    <script src="assets/js/Historial.js?v=1"></script>
    <script src="assets/js/CapturaCancelacion.js?v=3"></script>
</body>
</html>
