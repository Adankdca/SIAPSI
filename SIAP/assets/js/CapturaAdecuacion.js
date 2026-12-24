/* =====================================================================================
   SIAP · Captura manual de una adecuación
   1. Encabezado: oficio de autorización (se busca o se da de alta), tipo, solicitud, fecha, monto,
      concepto y PDF. Al guardarlo queda En formulación y el tipo ya no se cambia.
   2. Movimientos: clave con búsqueda dinámica, T/O según el tipo, calendario DE–AL, contador de
      cuánto falta y disponible acumulado. Se valida al momento con api/adecuaciones/motor/validar-lote.
   3. Guardar, Enviar a trámite, Registrar o Cancelar (el mismo motor que la importación).
   CapturaAdecuacion.aspx?id=123 abre una adecuación existente (en formulación se puede editar).
   ===================================================================================== */
(function () {
    'use strict';
    var API = 'api/adecuaciones/motor/';
    var MESES = ['Por liberar', 'Ene', 'Feb', 'Mar', 'Abr', 'May', 'Jun', 'Jul', 'Ago', 'Sep', 'Oct', 'Nov', 'Dic'];
    var TIPOS = { ET: 'Traspaso', EA: 'Ampliación', ER: 'Reducción', EL: 'Liberación', EC: 'Recalendarización' };
    // T/O que admite cada tipo y su papel (igual que cat_adecuacion_regla)
    var REGLAS = {
        ET: [[2, 'Decremento', 'CEDE'], [1, 'Incremento', 'RECIBE']],
        EC: [[2, 'Decremento', 'CEDE'], [1, 'Incremento', 'RECIBE']],
        EA: [[3, 'Ampliación', 'RECIBE'], [4, 'Reducción', 'CONTRAPARTE']],
        ER: [[4, 'Reducción', 'CEDE'], [3, 'Ampliación', 'CONTRAPARTE']],
        EL: [[5, 'Liberación', 'LIBERA']]
    };
    var AYUDA = {
        ET: 'Traspaso: las claves que ceden usan T/O 2 y las que reciben T/O 1. Lo cedido debe ser igual a lo recibido y al monto.',
        EC: 'Recalendarización: misma clave; T/O 2 en los meses que bajan y T/O 1 en los que suben. Debe sumar cero.',
        EA: 'Ampliación: las claves que reciben usan T/O 3. La contraparte de Hacienda (T/O 4) es informativa.',
        ER: 'Reducción: las claves que ceden usan T/O 4. La contraparte de Hacienda (T/O 3) es informativa.',
        EL: 'Liberación: T/O 5; pasa del por liberar a los meses de la misma clave.'
    };
    var PAPEL = { CEDE: 'Cede', RECIBE: 'Recibe', LIBERA: 'Libera', CONTRAPARTE: 'Contraparte (informativa)' };
    var mx = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' });

    var a = null;            // la adecuación en pantalla
    var claves = {};         // información de cada clave (validar-lote)
    var val = null;          // última validación
    var oficios = [];
    var saldoAcumulado = true;
    var cambios = false, tValidar = null, tBuscar = null, ocupado = false;

    // ------------------------------------------------------------------ utilidades
    function $id(id) { return document.getElementById(id); }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function dinero(v) { return mx.format(Number(v) || 0); }
    function num(v) { var n = parseFloat(String(v == null ? '' : v).replace(/[$,\s]/g, '')); return isNaN(n) ? 0 : Math.round(n * 100) / 100; }
    function fechaInput(f) { return f && String(f).substring(0, 4) !== '0001' ? String(f).substring(0, 10) : ''; }
    function editable() { return a && (a.Id === 0 || a.EstatusId === 1); }
    function alerta(tipo, titulo, html) { return Swal.fire({ type: tipo, title: titulo, html: html || '', confirmButtonColor: '#9F2241' }); }
    function confirmar(titulo, html, boton) {
        return Swal.fire({ type: 'question', title: titulo, html: html, showCancelButton: true, confirmButtonText: boton || 'Sí', cancelButtonText: 'Cancelar', confirmButtonColor: '#235B4E' })
            .then(function (r) { return !!r.value; });
    }
    function esperando(t) { Swal.fire({ title: t, allowOutsideClick: false, showConfirmButton: false }); Swal.showLoading(); }
    function aviso(t) { Swal.fire({ type: 'success', title: t, timer: 1400, showConfirmButton: false }); }

    function api(metodo, ruta, cuerpo) {
        var op = { method: metodo, credentials: 'same-origin', headers: {} };
        if (cuerpo instanceof FormData) op.body = cuerpo;
        else if (cuerpo !== undefined) { op.headers['Content-Type'] = 'application/json'; op.body = JSON.stringify(cuerpo); }
        return fetch(ruta, op).then(function (r) {
            return r.text().then(function (t) {
                var d = null; try { d = t ? JSON.parse(t) : null; } catch (e) { d = t; }
                if (!r.ok) { var e = new Error(d && (d.mensaje || d.ExceptionMessage || d.Message) || (typeof d === 'string' ? d : 'Error ' + r.status)); e.status = r.status; e.datos = d; throw e; }
                if (metodo !== 'GET' && window.Historial) setTimeout(Historial.refrescar, 400);   // el movimiento ya quedó en el historial
                return d;
            });
        });
    }
    function listaErrores(e) {
        var v = e.datos && e.datos.validacion;
        if (!v || !v.Errores) return esc(e.message);
        return esc(e.message) + '<ul class="text-start text-sm mt-2">' + v.Errores.map(function (x) { return '<li>' + (x.Secuencia ? 'Mov. ' + x.Secuencia + ': ' : '') + esc(x.Mensaje) + '</li>'; }).join('') + '</ul>';
    }

    function papel(tipo, to) {
        var r = (REGLAS[tipo] || []).filter(function (x) { return x[0] === to; })[0];
        return r ? r[2] : null;
    }

    // ------------------------------------------------------------------ carga
    function cargarEjercicios() {
        return api('GET', 'api/presupuesto/ejercicios').then(function (l) {
            var hoy = new Date().getFullYear();
            var anios = (l || []).filter(function (e) { return e.TieneEstructura; }).map(function (e) { return e.Anio; });
            if (!anios.length) anios.push(hoy);
            anios.sort(function (x, y) { return y - x; });
            $id('cEjercicio').innerHTML = anios.map(function (x) { return '<option' + (x === hoy ? ' selected' : '') + '>' + x + '</option>'; }).join('');
        }).catch(function () { $id('cEjercicio').innerHTML = '<option>' + new Date().getFullYear() + '</option>'; });
    }

    function cargarOficios() {
        return api('GET', API + 'oficios?ejercicio=' + $id('cEjercicio').value).then(function (l) {
            oficios = l || [];
            $id('lstOficios').innerHTML = oficios.map(function (o) {
                return '<option value="' + esc(o.NumOficio) + '">' + (o.Fecha ? fechaInput(o.Fecha).split('-').reverse().join('/') : '') + ' · ' + o.Adecuaciones + ' adecuación(es)</option>';
            }).join('');
            pintarOficio();
        }).catch(function () { oficios = []; });
    }

    function pintarOficio() {
        var n = $id('cOficio').value.trim().toUpperCase();
        var o = oficios.filter(function (x) { return x.NumOficio === n; })[0];
        var lbl = $id('lblOficio');
        if (!n) lbl.textContent = 'Si el oficio de autorización todavía no llega, déjelo vacío y asígnelo después.';
        else if (o) {
            lbl.innerHTML = 'Oficio existente: <b>' + o.Adecuaciones + '</b> adecuación(es) por <b>' + dinero(o.MontoAdecuaciones) + '</b>.';
            if (o.Fecha && !$id('cFechaOficio').value) $id('cFechaOficio').value = fechaInput(o.Fecha);
        } else lbl.textContent = 'Oficio nuevo: se dará de alta al guardar.';
    }

    function nueva() {
        a = { Id: 0, Ejercicio: parseInt($id('cEjercicio').value, 10), TipoClave: '', NumSolicitud: '', Fecha: '', Total: 0, Concepto: '', Origen: 'MANUAL', EstatusId: 1, Movimientos: [] };
        prorr = []; prorrAuto = false; origenes = []; origenesDe = null;
        pintarEncabezado(); pintarFilas(); pintarEstado();
    }

    function abrir(id) {
        esperando('Abriendo la adecuación…');
        return api('GET', API + id).then(function (d) {
            Swal.close();
            a = d;
            a.Movimientos = (a.Movimientos || []).map(function (m) {
                return { Secuencia: m.Secuencia, Clave: m.Clave, Operacion: m.Operacion, Importe: m.Importe, Calendario: (m.Calendario || []).map(function (l) { return { MesDe: l.MesDe, MesAl: l.MesAl, ImporteMes: l.ImporteMes }; }) };
            });
            prorr = (d.Prorrateo || []).map(function (p) {
                return { m: a.Movimientos.filter(function (x) { return x.Secuencia === p.Secuencia; })[0], det: p.CancelacionDetId, imp: num(p.Importe) };
            }).filter(function (p) { return p.m; });
            prorrAuto = false; origenes = []; origenesDe = null;
            if (String(a.Ejercicio) !== $id('cEjercicio').value) {
                $id('cEjercicio').innerHTML += '<option>' + a.Ejercicio + '</option>'; $id('cEjercicio').value = String(a.Ejercicio);
            }
            return cargarOficios().then(function () {
                pintarEncabezado(); pintarFilas(); pintarEstado(); validar();
            });
        }).catch(function (e) { Swal.close(); alerta('error', 'No se pudo abrir la adecuación', esc(e.message)); nueva(); });
    }

    // ------------------------------------------------------------------ encabezado
    function pintarEncabezado() {
        $id('cOficio').value = a.NumOficio || '';
        $id('cFechaOficio').value = fechaInput(a.FechaOficio);
        $id('cTipo').value = a.TipoClave || '';
        $id('cSolicitud').value = a.NumSolicitud || '';
        $id('cFecha').value = fechaInput(a.Fecha);
        $id('cTotal').value = a.Id || a.Total ? num(a.Total).toFixed(2) : '';
        $id('cConcepto').value = a.Concepto || '';
        pintarCancelacion();
        $id('titulo').textContent = a.Id ? (a.NumSolicitud || 'Adecuación ' + a.Id) : 'Nueva adecuación';
        $id('lblOrigen').textContent = a.Id ? (a.Origen === 'PDF' ? 'Importada del PDF de SIAHE' : 'Captura manual') : '';
        var vp = $id('btnVerPdf');
        vp.style.display = a.Id && a.TienePdf ? '' : 'none';
        if (a.Id) vp.href = API + a.Id + '/pdf';
        pintarOficio();
    }

    // ------------------------------------------------------------------ recurso de una cancelación de ministración
    var cancelaciones = [];
    /** Cancelaciones (en trámite o registradas) cuyo recurso no usa otra adecuación, para traspaso compensado o reducción líquida. */
    function cargarCancelaciones() {
        if (!a) return Promise.resolve();
        return api('GET', API + 'cancelaciones-disponibles?ejercicio=' + (a.Ejercicio || $id('cEjercicio').value) + (a.Id ? '&adecuacionId=' + a.Id : ''))
            .then(function (l) { cancelaciones = l || []; }).catch(function () { cancelaciones = []; }).then(pintarCancelacion);
    }
    function pintarCancelacion() {
        if (!a) return;
        var tipo = a.TipoClave || $id('cTipo').value, aplica = tipo === 'ET' || tipo === 'ER';
        $id('boxCancelacion').style.display = aplica || a.CancelacionId ? '' : 'none';
        $id('boxCancelacionAyuda').style.setProperty('display', aplica || a.CancelacionId ? 'flex' : 'none', 'important');
        var sel = $id('cCancelacion'), lista = cancelaciones.slice();
        if (a.CancelacionId && !lista.some(function (c) { return c.Id === a.CancelacionId; }))
            lista.unshift({ Id: a.CancelacionId, NumDocumento: a.NumCancelacion || ('Id ' + a.CancelacionId), Importe: a.ImporteCancelacion || 0, Folios: '' });
        sel.innerHTML = '<option value="">Las claves que ceden (normal)</option>' + lista.map(function (c) {
            return '<option value="' + c.Id + '">Cancelación ' + esc(c.NumDocumento) + ' · ' + dinero(c.Importe) + (c.Folios ? ' · ' + esc(c.Folios) : '') + '</option>';
        }).join('');
        sel.value = a.CancelacionId ? String(a.CancelacionId) : '';
        sel.disabled = !editable();
        var c = lista.filter(function (x) { return x.Id === a.CancelacionId; })[0];
        $id('lblCancelacion').innerHTML = a.CancelacionId
            ? (tipo === 'ER' ? '<b>Reducción líquida</b>: el recurso cancelado regresa a Hacienda.' : '<b>Traspaso compensado</b>: lo que cede ya salió con la cancelación (es virtual): <b>capture solo las claves que reciben (T/O 1)</b>, en el mes actual o después.') +
              ' La adecuación debe ser por el total' + (c ? ' (' + dinero(c.Importe) + ')' : '') + '.'
            : (cancelaciones.length ? cancelaciones.length + ' cancelación(es) con recurso sin usar.' : 'No hay cancelaciones con recurso sin usar.');
        cargarOrigenes();
    }

    // ------------------------------------------------------------------ prorrateo del recurso de la cancelación
    // En un traspaso compensado con cancelación: cuánto recibe cada clave de cada ministración cancelada (folio, clave y mes de origen).
    // Es el control para las ministraciones virtuales (MV). Uno a uno y muchos a uno se llenan solos; muchos a muchos se propone y se ajusta.
    var origenes = [], origenesDe = null, prorr = [], prorrAuto = false;
    function usaProrrateo() { return !!(a && a.CancelacionId && a.TipoClave === 'ET'); }
    function cargarOrigenes() {
        if (!usaProrrateo()) { origenes = []; origenesDe = null; return Promise.resolve(); }
        if (origenesDe === a.CancelacionId) return Promise.resolve();
        var id = a.CancelacionId; origenesDe = id;
        return api('GET', API + 'cancelacion/' + id + '/origenes').then(function (l) {
            if (!a || a.CancelacionId !== id) return;
            origenes = l || [];
            prorr = prorr.filter(function (p) { return origenes.some(function (o) { return o.DetalleId === p.det; }); });
            pintarValidacion();
        }).catch(function () { origenes = []; origenesDe = null; });
    }
    function r2(v) { return Math.round(v * 100) / 100; }
    function receptores() { return a.Movimientos.filter(function (m) { return papel('ET', parseInt(m.Operacion, 10)) === 'RECIBE' && num(m.Importe) > 0; }); }
    function limpiarProrr() { prorr = prorr.filter(function (p) { return a.Movimientos.indexOf(p.m) >= 0 && p.imp > 0; }); }
    function asignadoA(m) { return r2(prorr.filter(function (p) { return p.m === m; }).reduce(function (t, p) { return t + p.imp; }, 0)); }
    function repartidoDe(det, salvo) { return r2(prorr.filter(function (p) { return p.det === det && p.m !== salvo; }).reduce(function (t, p) { return t + p.imp; }, 0)); }
    function celda(m, det) { var p = prorr.filter(function (x) { return x.m === m && x.det === det; })[0]; return p ? p.imp : 0; }
    function ordenOrigenes() { return origenes.slice().sort(function (x, y) { return x.Mes - y.Mes || x.Renglon - y.Renglon; }); }
    /** Propuesta: del mes más antiguo al más reciente, llena las claves que reciben en su orden (una ministración se parte solo si hace falta). */
    function proponerProrr() {
        prorr = [];
        var os = ordenOrigenes(), resto = os.map(function (o) { return num(o.Importe); }), i = 0;
        receptores().forEach(function (m) {
            var falta = num(m.Importe);
            while (falta > 0.004 && i < os.length) {
                var toma = r2(Math.min(falta, resto[i]));
                if (toma > 0) prorr.push({ m: m, det: os[i].DetalleId, imp: toma });
                falta = r2(falta - toma); resto[i] = r2(resto[i] - toma);
                if (resto[i] <= 0.004) i++;
            }
        });
    }
    function totalOrigenes() { return r2(origenes.reduce(function (t, o) { return t + num(o.Importe); }, 0)); }
    function totalReceptores() { return r2(receptores().reduce(function (t, m) { return t + num(m.Importe); }, 0)); }
    /** Problemas del prorrateo (vacío = cuadra por clave y por ministración). */
    function problemasProrr() {
        var l = [];
        receptores().forEach(function (m) {
            var s = asignadoA(m);
            if (Math.abs(s - num(m.Importe)) > 0.004) l.push('Mov. ' + (a.Movimientos.indexOf(m) + 1) + ' recibe ' + dinero(m.Importe) + ' y tiene prorrateado ' + dinero(s) + '.');
        });
        ordenOrigenes().forEach(function (o) {
            var s = repartidoDe(o.DetalleId, null);
            if (Math.abs(s - num(o.Importe)) > 0.004) l.push('La ministración ' + o.Folio + ' (' + MESES[o.Mes] + ') se canceló por ' + dinero(o.Importe) + ' y se reparte ' + dinero(s) + '.');
        });
        return l;
    }
    function cortaClave(c) { c = c || ''; return c.length > 14 ? '…' + c.substring(c.length - 14) : c; }

    function pintarProrrateo() {
        var box = $id('boxProrrateo');
        if (!box) return;
        if (!usaProrrateo() || !origenes.length) {
            box.style.display = 'none'; box.innerHTML = '';
            document.querySelectorAll('#filas [data-r="prorr"]').forEach(function (d) { d.innerHTML = ''; });
            return;
        }
        limpiarProrr();
        var rec = receptores(), ed = editable();
        // Uno a uno / muchos a uno / muchos a muchos: se propone solo mientras el usuario no lo ajuste a mano
        if (ed && rec.length && Math.abs(totalReceptores() - totalOrigenes()) <= 0.004 && (!prorr.length || (prorrAuto && problemasProrr().length))) { proponerProrr(); prorrAuto = true; }
        document.querySelectorAll('#filas tr[data-k]').forEach(function (tr) {
            var m = a.Movimientos[parseInt(tr.dataset.k, 10)], d = tr.querySelector('[data-r="prorr"]');
            if (!d) return;
            if (rec.indexOf(m) < 0) { d.innerHTML = ''; return; }
            var s = asignadoA(m), ok = Math.abs(s - num(m.Importe)) <= 0.004, n = prorr.filter(function (p) { return p.m === m; }).length;
            d.innerHTML = '<button type="button" class="btn btn-mini btn-prorr ' + (ok ? 'ok' : 'mal') + '" data-c="prorratear" title="De qué ministraciones canceladas sale lo que recibe esta clave">' +
                '<i class="fa-solid fa-scale-balanced me-1"></i>Prorrateo</button>' +
                '<div class="text-xs mt-1 ' + (ok ? 'text-success' : 'text-danger') + '">' + (ok ? n + ' ministración(es) ✓' : 'asignado ' + dinero(s)) + '</div>';
        });
        var os = ordenOrigenes(), probs = problemasProrr();
        var h = '<div class="prorr-card"><div class="d-flex flex-wrap align-items-center gap-2 mb-2">' +
            '<b><i class="fa-solid fa-scale-balanced me-1"></i>Prorrateo de la cancelación ' + esc(a.NumCancelacion || '') + '</b>' +
            '<span class="text-xs text-muted">De qué ministración cancelada (folio, clave y mes) sale lo que recibe cada clave. ' +
            (os.length === 1 ? 'Un solo origen: se asigna solo.' : rec.length === 1 ? 'Una sola clave recibe: recibe cada ministración completa.' : 'Varias ministraciones y varias claves: el sistema propone y usted ajusta con el botón Prorrateo de cada clave.') + '</span>' +
            (ed && rec.length ? '<button type="button" class="btn btn-mini btn-outline-secondary ms-auto" id="btnProponerProrr">Volver a proponer</button>' : '') + '</div>' +
            '<div class="table-responsive"><table class="prorr"><thead><tr><th>Ministración cancelada</th><th>Clave de origen</th><th>Mes</th><th class="num">Cancelado</th>' +
            rec.map(function (m) { return '<th class="num"><a href="#" data-prorr="' + a.Movimientos.indexOf(m) + '">Mov. ' + (a.Movimientos.indexOf(m) + 1) + '</a><div class="mono">' + esc(cortaClave(m.Clave)) + '</div></th>'; }).join('') +
            '<th class="num">Por asignar</th></tr></thead><tbody>' +
            os.map(function (o) {
                var falta = r2(num(o.Importe) - repartidoDe(o.DetalleId, null));
                return '<tr><td class="mono">' + esc(o.Folio) + '</td><td class="mono" title="' + esc(o.Clave) + '">' + esc(cortaClave(o.Clave)) + '</td><td>' + MESES[o.Mes] + '</td><td class="num">' + dinero(o.Importe) + '</td>' +
                    rec.map(function (m) { var v = celda(m, o.DetalleId); return '<td class="num">' + (v ? dinero(v) : '<span class="text-muted">—</span>') + '</td>'; }).join('') +
                    '<td class="num ' + (Math.abs(falta) > 0.004 ? 'text-danger fw-bold' : 'text-success') + '">' + (Math.abs(falta) > 0.004 ? dinero(falta) : '✓') + '</td></tr>';
            }).join('') +
            '</tbody><tfoot><tr><td colspan="3">Recibe cada clave</td><td class="num">' + dinero(totalOrigenes()) + '</td>' +
            rec.map(function (m) { var s = asignadoA(m), ok = Math.abs(s - num(m.Importe)) <= 0.004; return '<td class="num ' + (ok ? 'text-success' : 'text-danger') + '">' + dinero(s) + (ok ? ' ✓' : '<div class="text-xs">de ' + dinero(m.Importe) + '</div>') + '</td>'; }).join('') +
            '<td></td></tr></tfoot></table></div>' +
            (!rec.length ? '<div class="msg aviso mt-2">Capture las claves que reciben (T/O 1) para prorratear.</div>' :
             probs.length ? '<div class="msg aviso mt-2"><ul>' + probs.map(function (x) { return '<li>' + esc(x) + '</li>'; }).join('') + '</ul></div>' :
             '<div class="text-xs text-success mt-2">El prorrateo cuadra por clave y por ministración.</div>') + '</div>';
        box.innerHTML = h; box.style.display = '';
        var b = $id('btnProponerProrr');
        if (b) b.onclick = function () { proponerProrr(); prorrAuto = true; cambios = true; pintarProrrateo(); };
        box.querySelectorAll('[data-prorr]').forEach(function (x) { x.onclick = function (ev) { ev.preventDefault(); abrirProrrateo(a.Movimientos[parseInt(x.dataset.prorr, 10)]); }; });
    }

    /** Ventana para una clave que recibe: cuánto toma de cada ministración cancelada. */
    function abrirProrrateo(m) {
        if (!origenes.length) return;
        var ed = editable(), os = ordenOrigenes(), sec = a.Movimientos.indexOf(m) + 1;
        var filas = os.map(function (o) {
            var otras = repartidoDe(o.DetalleId, m), disp = r2(num(o.Importe) - otras), v = celda(m, o.DetalleId);
            return '<tr><td class="mono">' + esc(o.Folio) + '</td><td class="mono" title="' + esc(o.Clave) + '">' + esc(cortaClave(o.Clave)) + '</td><td>' + MESES[o.Mes] + '</td>' +
                '<td class="num">' + dinero(o.Importe) + '</td><td class="num">' + dinero(otras) + '</td><td class="num' + (disp < 0 ? ' text-danger' : '') + '">' + dinero(disp) + '</td>' +
                '<td><input type="number" step="0.01" min="0" class="form-control form-control-sm text-end pr-in" data-det="' + o.DetalleId + '" data-disp="' + Math.max(0, disp) + '" data-max="' + num(o.Importe) + '" value="' + (v ? v.toFixed(2) : '') + '"' + (ed ? '' : ' disabled') + ' /></td></tr>';
        }).join('');
        Swal.fire({
            title: 'Prorrateo · Mov. ' + sec, width: 980,
            html: '<div class="text-start text-sm"><div class="mb-2">Clave que recibe: <span class="mono">' + esc(m.Clave) + '</span> · recibe <b>' + dinero(m.Importe) + '</b></div>' +
                '<table class="prorr w-100"><thead><tr><th>Ministración</th><th>Clave de origen</th><th>Mes</th><th class="num">Cancelado</th><th class="num">En otras claves</th><th class="num">Disponible</th><th style="width:150px;">Para esta clave</th></tr></thead>' +
                '<tbody>' + filas + '</tbody></table>' +
                '<div class="text-xs text-muted mt-1">Puede tomar de una ministración lo que hoy tiene otra clave; después ajuste esa clave (el resumen avisa qué no cuadra).</div>' +
                '<div class="d-flex align-items-center mt-2 gap-2"><span id="prTot" class="fw-bold"></span>' +
                (ed ? '<button type="button" class="btn btn-mini btn-outline-secondary ms-auto" id="prLlenar">Llenar con lo disponible</button>' : '') + '</div></div>',
            showCancelButton: ed, confirmButtonText: ed ? 'Aplicar' : 'Cerrar', cancelButtonText: 'Cancelar',
            onOpen: function () {
                var ins = Swal.getContent().querySelectorAll('.pr-in');
                var tot = function () {
                    var s = 0; ins.forEach(function (i) { s += num(i.value); }); s = r2(s);
                    var f = r2(num(m.Importe) - s);
                    $id('prTot').innerHTML = 'Asignado ' + dinero(s) + ' de ' + dinero(m.Importe) + ' · ' +
                        (Math.abs(f) <= 0.004 ? '<span class="text-success">cuadra ✓</span>' : '<span class="text-danger">' + (f > 0 ? 'falta ' : 'sobra ') + dinero(Math.abs(f)) + '</span>');
                };
                ins.forEach(function (i) { i.addEventListener('input', tot); });
                var ll = $id('prLlenar');
                if (ll) ll.onclick = function () {
                    var falta = num(m.Importe);
                    ins.forEach(function (i) { var t = r2(Math.max(0, Math.min(falta, num(i.dataset.disp)))); i.value = t ? t.toFixed(2) : ''; falta = r2(falta - t); });
                    tot();
                };
                tot();
            },
            preConfirm: function () {
                if (!ed) return true;
                var mal = null, l = [];
                Swal.getContent().querySelectorAll('.pr-in').forEach(function (i) {
                    var v = num(i.value);
                    if (v < 0) mal = 'No se permiten importes negativos.';
                    else if (v > num(i.dataset.max) + 0.004) mal = 'Una ministración no puede dar más de lo que se le canceló.';
                    l.push({ det: parseInt(i.dataset.det, 10), imp: v });
                });
                if (mal) { Swal.showValidationMessage(mal); return false; }
                return l;
            }
        }).then(function (r) {
            if (!ed || !r.value || r.value === true) return;
            prorr = prorr.filter(function (p) { return p.m !== m; }).concat(r.value.filter(function (x) { return x.imp > 0; }).map(function (x) { return { m: m, det: x.det, imp: x.imp }; }));
            prorrAuto = false; cambios = true;
            pintarProrrateo();
        });
    }

    function leerEncabezado() {
        a.Ejercicio = parseInt($id('cEjercicio').value, 10);
        a.NumOficio = $id('cOficio').value.trim().toUpperCase();
        a.FechaOficio = $id('cFechaOficio').value || null;
        if (!a.Id) a.TipoClave = $id('cTipo').value;
        a.NumSolicitud = $id('cSolicitud').value.trim().toUpperCase();
        a.Fecha = $id('cFecha').value;
        a.Total = num($id('cTotal').value);
        a.Concepto = $id('cConcepto').value.trim();
    }

    function revisarEncabezado() {
        leerEncabezado();
        var f = [];
        if (!a.TipoClave) f.push('el tipo de adecuación');
        if (!a.NumSolicitud) f.push('el número de solicitud');
        if (!a.Fecha) f.push('la fecha de la adecuación');
        if (!(a.Total > 0)) f.push('el monto');
        if (f.length) { alerta('warning', 'Falta información', 'Capture ' + f.join(', ') + '.'); return false; }
        var m = /^\d{8}([A-Z]{2})\d+$/.exec(a.NumSolicitud);
        if (m && m[1] !== a.TipoClave) { alerta('warning', 'Revise la solicitud', 'La solicitud ' + esc(a.NumSolicitud) + ' es de tipo <b>' + m[1] + '</b> y eligió <b>' + esc(a.TipoClave) + '</b>.'); return false; }
        if (parseInt(a.Fecha.substring(0, 4), 10) !== a.Ejercicio) { alerta('warning', 'Revise la fecha', 'La fecha no corresponde al ejercicio ' + a.Ejercicio + '.'); return false; }
        return true;
    }

    function dto() {
        return {
            Id: a.Id || 0, Ejercicio: a.Ejercicio, TipoClave: a.TipoClave, NumSolicitud: a.NumSolicitud, Fecha: a.Fecha || '0001-01-01',
            Total: num(a.Total), Concepto: a.Concepto, Origen: a.Id ? a.Origen : 'MANUAL', CancelacionId: a.CancelacionId || null,
            OficioId: null, NumOficio: a.NumOficio || null, FechaOficio: a.NumOficio && a.FechaOficio ? a.FechaOficio : null,
            Movimientos: a.Movimientos.map(function (m, k) {
                return {
                    Secuencia: k + 1, Clave: (m.Clave || '').trim().toUpperCase(), Operacion: parseInt(m.Operacion, 10) || 0, Importe: num(m.Importe),
                    Calendario: (m.Calendario || []).map(function (l) { return { MesDe: l.MesDe, MesAl: l.MesAl, ImporteMes: num(l.ImporteMes) }; })
                };
            }),
            // Prorrateo del recurso de la cancelación: Secuencia del movimiento que recibe y renglón de la cancelación
            Prorrateo: usaProrrateo() ? prorr.filter(function (p) { return a.Movimientos.indexOf(p.m) >= 0 && p.imp > 0; }).map(function (p) {
                return { Secuencia: a.Movimientos.indexOf(p.m) + 1, CancelacionDetId: p.det, Importe: num(p.imp) };
            }) : []
        };
    }

    /** Guarda (crea o actualiza en formulación) y sube el PDF si se eligió uno. */
    function guardar(silencioso) {
        if (!revisarEncabezado()) return Promise.reject(new Error('encabezado'));
        ocupado = true;
        if (!silencioso) esperando('Guardando…');
        return api('POST', API + 'guardar', dto()).then(function (r) {
            var nuevo = !a.Id;
            a.Id = r.Id; a.EstatusId = r.EstatusId; cambios = false;
            if (nuevo) history.replaceState(null, '', 'CapturaAdecuacion.aspx?id=' + a.Id);
            return subirPdf().then(function () { return r; });
        }).then(function (r) {
            ocupado = false;
            if (!silencioso) aviso('Guardado');
            return api('GET', API + a.Id).then(function (d) { a.TienePdf = d.TienePdf; a.NumOficio = d.NumOficio; a.FechaOficio = d.FechaOficio; pintarEncabezado(); pintarEstado(); cargarOficios(); validar(); return r; });
        }).catch(function (e) {
            ocupado = false;
            if (e.message !== 'encabezado') { Swal.close(); alerta('error', 'No se guardó', listaErrores(e)); }
            throw e;
        });
    }

    function subirPdf() {
        var f = $id('cPdf').files[0];
        if (!f || !a.Id) return Promise.resolve();
        var fd = new FormData(); fd.append('archivo', f, f.name);
        return api('POST', API + a.Id + '/pdf', fd).then(function () { $id('cPdf').value = ''; a.TienePdf = true; })
            .catch(function (e) { alerta('warning', 'La adecuación se guardó, pero el PDF no', esc(e.message)); });
    }

    // ------------------------------------------------------------------ movimientos
    function opcionesMes(sel, desde) {
        var h = '';
        for (var k = desde; k <= 12; k++) h += '<option value="' + k + '"' + (k === sel ? ' selected' : '') + '>' + (k === 0 ? 'P. lib.' : MESES[k]) + '</option>';
        return h;
    }
    function mesMinimo() { var f = fechaInput(a.Fecha); return f ? parseInt(f.substring(5, 7), 10) : 1; }

    function pintarFilas() {
        var ro = !editable(), tipo = a.TipoClave;
        $id('filas').innerHTML = a.Movimientos.map(function (m, k) {
            var ops = (REGLAS[tipo] || []).map(function (r) { return '<option value="' + r[0] + '"' + (m.Operacion === r[0] ? ' selected' : '') + '>' + r[0] + ' ' + r[1] + '</option>'; }).join('');
            if (!(REGLAS[tipo] || []).some(function (r) { return r[0] === m.Operacion; })) ops = '<option value="0" selected>Elija…</option>' + ops;
            var cal = (m.Calendario || []).map(function (l, j) {
                return '<div class="linea-cal">' +
                    '<select class="form-select" data-c="de" data-l="' + j + '">' + opcionesMes(l.MesDe, 0) + '</select>' +
                    '<select class="form-select" data-c="al" data-l="' + j + '"' + (l.MesDe === 0 ? ' disabled' : '') + '>' + opcionesMes(l.MesDe === 0 ? 0 : l.MesAl, l.MesDe === 0 ? 0 : Math.max(1, l.MesDe)) + '</select>' +
                    '<input type="number" step="0.01" class="form-control" data-c="imes" data-l="' + j + '" value="' + (l.ImporteMes ? num(l.ImporteMes).toFixed(2) : '') + '" placeholder="por mes" />' +
                    '<button type="button" class="btn btn-mini btn-outline-secondary" data-c="quitarlinea" data-l="' + j + '" title="Quitar línea">&times;</button></div>';
            }).join('');
            return '<tr data-k="' + k + '">' +
                '<td class="mono">' + (k + 1) + '</td>' +
                '<td class="celda-clave"><input class="form-control mono in-clave" data-c="clave" value="' + esc(m.Clave) + '" spellcheck="false" autocomplete="off" placeholder="Escriba parte de la clave (3 o más caracteres)" />' +
                '<div class="sugerencias" data-r="sug" style="display:none;"></div><div class="info-clave" data-r="info"></div><div class="err-fila" data-r="err"></div></td>' +
                '<td><select class="form-select" data-c="to">' + ops + '</select><div class="mt-1" data-r="papel"></div><div class="mt-1" data-r="prorr"></div></td>' +
                '<td class="num"><input type="number" step="0.01" class="form-control in-importe" data-c="importe" value="' + (m.Importe ? num(m.Importe).toFixed(2) : '') + '" />' +
                '<div class="text-xs mt-1" data-r="sumacal"></div></td>' +
                '<td>' + cal + '<button type="button" class="btn btn-mini btn-link px-0" data-c="agregarlinea">+ línea</button>' +
                ' <button type="button" class="btn btn-mini btn-link px-0 ms-2" data-c="repartir" title="Reparte el importe en partes iguales entre los meses de la primera línea">Repartir importe</button></td>' +
                '<td data-r="disp"></td>' +
                '<td><button type="button" class="btn btn-mini btn-outline-danger" data-c="quitarmov" title="Quitar movimiento">&times;</button></td></tr>';
        }).join('') || '<tr><td colspan="7" class="text-center text-xs text-muted py-3">Sin movimientos. Use "Agregar movimiento".</td></tr>';
        document.querySelectorAll('#filas input, #filas select, #filas button').forEach(function (el) { el.disabled = ro || el.disabled; });
        $id('btnAgregar').style.display = ro ? 'none' : '';
        pintarValidacion();
    }

    function pintarValidacion() {
        var tipo = a.TipoClave, cede = 0, recibe = 0;
        a.Movimientos.forEach(function (m) {
            var p = papel(tipo, parseInt(m.Operacion, 10));
            if (p === 'CEDE') cede += num(m.Importe);
            if (p === 'RECIBE' || p === 'LIBERA') recibe += num(m.Importe);
        });
        var cedeCancel = !!(a.CancelacionId && (tipo === 'ET' || tipo === 'ER') && cede === 0);
        if (cedeCancel) cede = num(a.Total);    // con cancelación, lo que cede es la cancelación (virtual)
        var cuenta = (tipo === 'EA' || tipo === 'EL') ? recibe : cede;
        var falta = Math.round((num(a.Total) - cuenta) * 100) / 100;
        var cuadre = (tipo === 'ET' || tipo === 'EC') ? Math.round((cede - recibe) * 100) / 100 : 0;
        $id('contador').innerHTML =
            (tipo !== 'EA' && tipo !== 'EL' ? '<div><b>' + (cedeCancel ? 'Cede (cancelación)' : 'Cede') + '</b><span>' + dinero(cede) + '</span></div>' : '') +
            (tipo !== 'ER' ? '<div><b>' + (tipo === 'EL' ? 'Libera' : 'Recibe') + '</b><span>' + dinero(recibe) + '</span></div>' : '') +
            '<div><b>Monto de la adecuación</b><span>' + dinero(a.Total) + '</span></div>' +
            '<div class="falta ' + (falta === 0 ? 'ok' : 'mal') + '"><b>' + (falta >= 0 ? 'Falta' : 'Sobra') + '</b><span>' + dinero(Math.abs(falta)) + (falta === 0 ? ' ✓' : '') + '</span></div>' +
            (cuadre !== 0 ? '<div class="falta mal"><b>Cedido − recibido</b><span>' + dinero(cuadre) + '</span></div>' : '');

        var h = '';
        if (val && editable()) {
            var g = val.Errores.filter(function (e) { return !e.Secuencia; }), av = val.Avisos.filter(function (e) { return !e.Secuencia; });
            if (g.length) h += '<div class="msg error"><ul>' + g.map(function (e) { return '<li>' + esc(e.Mensaje) + '</li>'; }).join('') + '</ul></div>';
            if (av.length) h += '<div class="msg aviso"><ul>' + av.map(function (e) { return '<li>' + esc(e.Mensaje) + '</li>'; }).join('') + '</ul></div>';
            if (!g.length && !val.Errores.length && a.Movimientos.length) h += '<div class="msg" style="background:#e3f1ec;color:#235B4E;">Sin observaciones: se puede enviar a trámite o registrar.</div>';
        }
        $id('mensajes').innerHTML = h;

        document.querySelectorAll('#filas tr[data-k]').forEach(function (tr) {
            var k = parseInt(tr.dataset.k, 10), m = a.Movimientos[k], sec = k + 1;
            var clave = (m.Clave || '').toUpperCase(), info = claves[clave], p = papel(tipo, parseInt(m.Operacion, 10));
            var errs = val && editable() ? val.Errores.filter(function (e) { return e.Secuencia === sec; }) : [];
            var avs = val && editable() ? val.Avisos.filter(function (e) { return e.Secuencia === sec && !/clave nueva/.test(e.Mensaje); }) : [];
            tr.classList.toggle('con-error', errs.length > 0);
            tr.classList.toggle('contraparte', p === 'CONTRAPARTE');
            tr.querySelector('[data-r="papel"]').innerHTML = p ? '<span class="papel ' + p + '">' + PAPEL[p] + '</span>' : '';
            var ih = '';
            if (p === 'CONTRAPARTE') ih = '<span class="text-muted">Contraparte de Hacienda: se guarda como informativa, no se aplica.</span>';
            else if (info && info.LargoCorrecto && !info.Existe && p !== 'CEDE') {
                ih = '<span class="nueva">Clave nueva</span>' + (info.ObraSicofin ? ' · <span class="obra">BDSICOFIN: ' + esc(info.ObraSicofin) + '</span>' : info.AvisoSicofin ? ' · <span class="text-muted">' + esc(info.AvisoSicofin) + '</span>' : '');
            }
            tr.querySelector('[data-r="info"]').innerHTML = ih;
            tr.querySelector('[data-r="err"]').innerHTML = errs.concat(avs).map(function (e) { return '<div>' + esc(e.Mensaje) + '</div>'; }).join('');
            var sc = (m.Calendario || []).reduce(function (s, l) { return s + (l.MesDe === 0 ? num(l.ImporteMes) : num(l.ImporteMes) * (l.MesAl - l.MesDe + 1)); }, 0);
            sc = Math.round(sc * 100) / 100;
            tr.querySelector('[data-r="sumacal"]').innerHTML = !m.Importe ? '' : sc === num(m.Importe) ? '<span class="text-success">calendario ✓</span>' : '<span class="text-danger">calendario ' + dinero(sc) + '</span>';
            var dh = '';
            if (info && info.Existe && p && p !== 'CONTRAPARTE') {
                var meses = [];
                (m.Calendario || []).forEach(function (l) { for (var x = l.MesDe; x <= (l.MesDe === 0 ? 0 : l.MesAl); x++) if (meses.indexOf(x) < 0) meses.push(x); });
                if (p === 'LIBERA' && meses.indexOf(0) < 0) meses.unshift(0);
                meses.sort(function (x, y) { return x - y; });
                dh = (saldoAcumulado ? '<div class="disp text-muted">acumulado</div>' : '') + meses.slice(0, 6).map(function (x) {
                    var d = info.Disponible[x];
                    if (saldoAcumulado && x > 0) { d = 0; for (var q = 1; q <= x; q++) d += info.Disponible[q]; }
                    return '<div class="disp">' + MESES[x] + ': ' + dinero(d) + '</div>';
                }).join('');
            }
            tr.querySelector('[data-r="disp"]').innerHTML = dh;
        });
        pintarProrrateo();
    }

    function programarValidacion() { clearTimeout(tValidar); tValidar = setTimeout(validar, 450); }

    function validar() {
        if (!a || !a.TipoClave || !editable()) { val = null; pintarValidacion(); return Promise.resolve(); }
        leerEncabezado();
        var d = dto(); d.EstatusDestino = 3;
        return api('POST', API + 'validar-lote', [d]).then(function (r) {
            Object.keys(r.Claves || {}).forEach(function (k) { claves[k.toUpperCase()] = r.Claves[k]; });
            saldoAcumulado = r.SaldoAcumulado !== false;
            val = r.Resultados && r.Resultados[0] ? r.Resultados[0].Validacion : null;
            pintarValidacion();
        }).catch(function (e) { if (e.status !== 401) console.warn(e); });
    }

    // ------------------------------------------------------------------ búsqueda dinámica de claves
    function buscarClave(input) {
        var td = input.closest('td'), caja = td.querySelector('[data-r="sug"]');
        var texto = input.value.trim();
        clearTimeout(tBuscar);
        if (texto.length < 3 || texto.length >= 58) { caja.style.display = 'none'; return; }
        tBuscar = setTimeout(function () {
            api('GET', API + 'claves?ejercicio=' + a.Ejercicio + '&texto=' + encodeURIComponent(texto)).then(function (l) {
                if (!l || !l.length) {
                    caja.innerHTML = '<div class="text-muted">Ninguna clave del presupuesto contiene "' + esc(texto) + '". Si es una clave nueva, escríbala completa (58 caracteres).</div>';
                } else {
                    caja.innerHTML = l.map(function (c) {
                        return '<div data-clave="' + esc(c.Clave) + '"><span class="mono">' + esc(c.Clave) + '</span><small>Modificado ' + dinero(c.Modificado) + ' · por liberar ' + dinero(c.PorLiberar) + ' · meses ' + dinero(c.Meses) + '</small></div>';
                    }).join('');
                }
                caja.style.display = '';
            }).catch(function () { caja.style.display = 'none'; });
        }, 300);
    }

    // ------------------------------------------------------------------ eventos de la tabla
    function filaDe(el) { var tr = el.closest('tr[data-k]'); return tr ? a.Movimientos[parseInt(tr.dataset.k, 10)] : null; }

    function alCambiar(ev) {
        var el = ev.target, c = el.dataset && el.dataset.c;
        if (!c || !editable()) return;
        var m = filaDe(el), l = el.dataset.l != null && m ? m.Calendario[parseInt(el.dataset.l, 10)] : null;
        switch (c) {
            case 'clave': m.Clave = el.value.trim().toUpperCase(); if (ev.type === 'input') buscarClave(el); break;
            case 'to': m.Operacion = parseInt(el.value, 10); break;
            case 'importe': m.Importe = num(el.value); break;
            case 'imes': l.ImporteMes = num(el.value); break;
            case 'de':
                l.MesDe = parseInt(el.value, 10);
                if (l.MesDe === 0) l.MesAl = 0; else if (l.MesAl < l.MesDe) l.MesAl = l.MesDe;
                pintarFilas(); break;
            case 'al': l.MesAl = parseInt(el.value, 10); break;
            default: return;
        }
        cambios = true;
        pintarValidacion();
        programarValidacion();
    }

    function alClic(ev) {
        var s = ev.target.closest('[data-clave]');
        if (s) {
            var tr = s.closest('tr[data-k]'), m = a.Movimientos[parseInt(tr.dataset.k, 10)];
            m.Clave = s.dataset.clave; cambios = true;
            tr.querySelector('[data-c="clave"]').value = m.Clave;
            s.parentNode.style.display = 'none';
            programarValidacion();
            return;
        }
        var el = ev.target.closest('button[data-c]');
        if (el && el.dataset.c === 'prorratear') { abrirProrrateo(filaDe(el)); return; }
        if (!el || !editable()) return;
        var m2 = filaDe(el);
        switch (el.dataset.c) {
            case 'quitarmov': a.Movimientos.splice(a.Movimientos.indexOf(m2), 1); break;
            case 'agregarlinea': m2.Calendario.push({ MesDe: mesMinimo(), MesAl: mesMinimo(), ImporteMes: 0 }); break;
            case 'quitarlinea': m2.Calendario.splice(parseInt(el.dataset.l, 10), 1); break;
            case 'repartir': repartir(m2); break;
            default: return;
        }
        cambios = true;
        pintarFilas();
        programarValidacion();
    }

    /** Reparte el importe en partes iguales entre los meses de la primera línea; el centavo que sobra va en una línea aparte del último mes. */
    function repartir(m) {
        var imp = num(m.Importe);
        if (!(imp > 0)) { alerta('warning', 'Capture primero el importe del movimiento'); return; }
        var l = m.Calendario[0] || { MesDe: mesMinimo(), MesAl: 12 };
        if (l.MesDe === 0) { m.Calendario = [{ MesDe: 0, MesAl: 0, ImporteMes: imp }]; return; }
        var n = l.MesAl - l.MesDe + 1, cada = Math.floor(imp / n * 100) / 100, resto = Math.round((imp - cada * n) * 100) / 100;
        if (resto === 0 || n === 1) m.Calendario = [{ MesDe: l.MesDe, MesAl: l.MesAl, ImporteMes: n === 1 ? imp : cada }];
        else m.Calendario = [{ MesDe: l.MesDe, MesAl: l.MesAl - 1, ImporteMes: cada }, { MesDe: l.MesAl, MesAl: l.MesAl, ImporteMes: Math.round((cada + resto) * 100) / 100 }];
    }

    function agregarMovimiento() {
        var reglas = REGLAS[a.TipoClave] || [];
        // Sugiere el T/O: el primero que todavía no se usa (en traspaso: primero cede, luego recibe)
        var usados = a.Movimientos.map(function (m) { return m.Operacion; });
        var to = (reglas.filter(function (r) { return r[2] !== 'CONTRAPARTE' && usados.indexOf(r[0]) < 0; })[0] || reglas[0] || [0])[0];
        // Traspaso con cancelación: lo que cede ya es la cancelación; solo se capturan las claves que reciben
        if (a.TipoClave === 'ET' && a.CancelacionId) to = 1;
        var mes = a.TipoClave === 'EA' || a.TipoClave === 'EL' || to === 1 ? mesMinimo() : 0;
        a.Movimientos.push({ Clave: '', Operacion: to, Importe: 0, Calendario: [{ MesDe: mes, MesAl: mes === 0 ? 0 : 12, ImporteMes: 0 }] });
        cambios = true;
        pintarFilas();
        var ins = document.querySelectorAll('#filas [data-c="clave"]');
        if (ins.length) ins[ins.length - 1].focus();
    }

    // ------------------------------------------------------------------ estatus y acciones
    function pintarEstado() {
        var e = a.Id ? a.EstatusId : 0;
        if (window.Historial) Historial.pintar('historial', 'ADECUACION', a.Id);
        var chip = $id('chipEstatus');
        chip.className = 'estado ' + (e === 3 ? 'hecho' : e === 4 ? 'mal' : e === 2 ? 'ok' : 'leyendo');
        chip.textContent = !a.Id ? 'Nueva' : ['', 'En formulación', 'En trámite', 'Registrada', 'Cancelada'][e];
        var ed = editable();
        ['cSolicitud', 'cFecha', 'cTotal', 'cConcepto', 'cPdf', 'cEjercicio'].forEach(function (k) { $id(k).disabled = !ed; });
        // El oficio de autorización se puede asignar o corregir en cualquier estatus: no mueve el presupuesto
        $id('cOficio').disabled = false; $id('cFechaOficio').disabled = false;
        $id('btnGuardarOficio').style.display = a.Id && !ed ? '' : 'none';
        $id('cEjercicio').disabled = !!a.Id;
        $id('cTipo').disabled = !!a.Id;
        $id('cTipo').classList.toggle('bloqueado', !!a.Id);
        $id('lblTipo').textContent = a.Id ? 'El tipo ya no se puede cambiar.' : 'El tipo no se puede cambiar después de guardar el encabezado.';
        $id('lblReglas').textContent = AYUDA[a.TipoClave] || '';
        $id('barraEncabezado').style.setProperty('display', a.Id ? 'none' : 'flex', 'important');
        $id('cardMovs').classList.toggle('paso-off', !a.Id);
        var pie = $id('pie');
        pie.style.setProperty('display', a.Id ? 'flex' : 'none', 'important');
        $id('btnGuardar').style.display = e === 1 ? '' : 'none';
        $id('btnTramite').style.display = e === 1 ? '' : 'none';
        $id('btnRegistrar').style.display = e === 1 || e === 2 ? '' : 'none';
        // En formulación cancela cualquiera; en trámite o registrada solo el Administrador o quien tenga la facultad
        var puede = window.PUEDE_CANCELAR === true || window.ES_ADMIN === true;
        $id('btnCancelar').style.display = e === 1 || (e === 2 && puede) ? '' : 'none';
        $id('btnAnular').style.display = e === 3 && puede ? '' : 'none';
        $id('btnAfectaciones').href = 'DetalleAdecuacion.aspx?id=' + a.Id;
        $id('lblPie').textContent = e === 1 ? 'En formulación todavía no afecta las claves.' :
            e === 2 ? 'En trámite: ya salió lo que cede; lo que recibe se aplica al registrar.' + (puede ? '' : ' Solo el administrador (o quien tenga la facultad) la puede cancelar.') :
            e === 3 ? 'Registrada: ya no se modifica; ' + (puede ? 'puede cancelarla si ninguna ministración tiene asignado su recurso.' : 'solo el administrador (o quien tenga la facultad) la puede cancelar.') :
            e === 4 ? 'Cancelada' + (a.MotivoCancelacion ? ': ' + a.MotivoCancelacion : '.') : '';
        pintarFilas();
    }

    function accion(tipo) {
        var textos = {
            tramite: ['¿Enviar a trámite?', 'Lo que cede cada clave se aparta desde ahora. Lo que recibe se aplica al registrar. Se puede cancelar mientras esté en trámite.', 'Enviar a trámite'],
            registrar: ['¿Registrar la adecuación?', 'Se aplican todos los movimientos a las claves. <b>Una registrada ya no se cancela</b>: se revierte con otra adecuación.', 'Registrar']
        };
        var t = textos[tipo];
        confirmar(t[0], t[1], t[2]).then(function (ok) {
            if (!ok) return;
            var antes = a.EstatusId === 1 ? guardar(true) : Promise.resolve();
            antes.then(function () {
                esperando(tipo === 'tramite' ? 'Enviando a trámite…' : 'Registrando…');
                return api('POST', API + a.Id + '/' + tipo);
            }).then(function (r) {
                Swal.close();
                var nuevas = r.ClavesNuevas && r.ClavesNuevas.length ? '<br/>Claves nuevas dadas de alta: <b>' + r.ClavesNuevas.length + '</b>' : '';
                return abrir(a.Id).then(function () { alerta('success', r.Estatus, 'La adecuación quedó <b>' + esc(r.Estatus) + '</b>.' + nuevas); });
            }).catch(function (e) {
                if (e.message === 'encabezado') return;
                Swal.close(); alerta('error', 'No se pudo ' + (tipo === 'tramite' ? 'enviar a trámite' : 'registrar'), listaErrores(e));
                validar();
            });
        });
    }

    function cancelar() {
        Swal.fire({
            type: 'warning', title: '¿Cancelar la adecuación?', input: 'text', inputPlaceholder: 'Motivo de la cancelación',
            html: a.EstatusId === 2 ? 'Lo que se apartó se devuelve a las claves.<br/><span class="text-xs">No se cancela si alguna ministración ya tiene asignado recurso de esta adecuación.</span>' : '', showCancelButton: true,
            confirmButtonText: 'Cancelar adecuación', cancelButtonText: 'Regresar', confirmButtonColor: '#9F2241',
            inputValidator: function (v) { return !v || !v.trim() ? 'Capture el motivo' : null; }
        }).then(function (r) {
            if (!r.value) return;
            esperando('Cancelando…');
            api('POST', API + 'cancelar', { Id: a.Id, Motivo: r.value.trim() }).then(function () { return abrir(a.Id).then(function () { aviso('Cancelada'); }); })
                .catch(function (e) { Swal.close(); alerta('error', 'No se pudo cancelar', esc(e.message)); });
        });
    }

    /** Cancela (anula) una adecuación REGISTRADA (Administrador o facultad): devuelve el recurso a las claves en los mismos meses. */
    function anular() {
        Swal.fire({
            type: 'warning', title: '¿Cancelar la adecuación registrada?', input: 'text', inputPlaceholder: 'Motivo (p. ej. era la cancelación de ministración 21111206OM10008)',
            html: 'Cada clave recupera lo que esta adecuación le quitó o le dio, <b>en los mismos meses</b>, y la adecuación queda <b>cancelada</b>.<br/>' +
                  '<span class="text-xs">No se cancela si alguna ministración ya tiene asignado recurso de esta adecuación, o si una clave quedaría con menos calendario que lo ministrado.</span>',
            showCancelButton: true, confirmButtonText: 'Cancelar adecuación', cancelButtonText: 'Regresar', confirmButtonColor: '#9F2241',
            inputValidator: function (v) { return !v || !v.trim() ? 'Capture el motivo' : null; }
        }).then(function (r) {
            if (!r.value) return;
            esperando('Cancelando…');
            api('POST', API + 'anular', { Id: a.Id, Motivo: r.value.trim() }).then(function () { return abrir(a.Id).then(function () { aviso('Cancelada: el recurso regresó a las claves'); }); })
                .catch(function (e) { Swal.close(); alerta('error', 'No se pudo cancelar', esc(e.message)); });
        });
    }

    /** Asigna o corrige solo el oficio (adecuaciones en trámite, registradas o canceladas). */
    function guardarOficio() {
        var num = $id('cOficio').value.trim().toUpperCase(), fec = $id('cFechaOficio').value || null;
        var html = num ? 'La adecuación quedará ligada al oficio <b>' + esc(num) + '</b>' + (oficios.some(function (o) { return o.NumOficio === num; }) ? '.' : ' (es nuevo: se dará de alta).')
                       : 'La adecuación quedará <b>sin oficio</b> de autorización.';
        confirmar('¿Guardar el oficio de autorización?', html + '<br/><span class="text-xs">No cambia ningún importe.</span>', 'Guardar').then(function (ok) {
            if (!ok) return;
            api('POST', API + a.Id + '/oficio', { NumOficio: num, FechaOficio: fec }).then(function () {
                aviso('Oficio guardado');
                return api('GET', API + a.Id).then(function (d) { a.NumOficio = d.NumOficio; a.FechaOficio = d.FechaOficio; pintarEncabezado(); cargarOficios(); });
            }).catch(function (e) { alerta('error', 'No se guardó el oficio', esc(e.message)); });
        });
    }

    // ------------------------------------------------------------------ inicio
    document.addEventListener('DOMContentLoaded', function () {
        var filas = $id('filas');
        filas.addEventListener('input', alCambiar);
        filas.addEventListener('change', alCambiar);
        filas.addEventListener('click', alClic);
        document.addEventListener('click', function (e) { if (!e.target.closest('.celda-clave')) document.querySelectorAll('[data-r="sug"]').forEach(function (s) { s.style.display = 'none'; }); });
        $id('btnAgregar').addEventListener('click', agregarMovimiento);
        ['cOficio', 'cFechaOficio', 'cSolicitud', 'cFecha', 'cTotal', 'cConcepto'].forEach(function (k) {
            $id(k).addEventListener('input', function () { if (!a) return; cambios = true; leerEncabezado(); if (k === 'cOficio') pintarOficio(); pintarValidacion(); if (a.Id) programarValidacion(); });
        });
        $id('cTipo').addEventListener('change', function () {
            a.TipoClave = this.value; $id('lblReglas').textContent = AYUDA[a.TipoClave] || '';
            if (a.TipoClave !== 'ET' && a.TipoClave !== 'ER') a.CancelacionId = null;
            pintarCancelacion();
        });
        $id('cCancelacion').addEventListener('change', function () {
            a.CancelacionId = this.value ? parseInt(this.value, 10) : null;
            prorr = []; prorrAuto = false;
            var c = cancelaciones.filter(function (x) { return x.Id === a.CancelacionId; })[0];
            if (c) { $id('cTotal').value = num(c.Importe).toFixed(2); a.Total = num(c.Importe); a.NumCancelacion = c.NumDocumento; }
            cambios = true; pintarCancelacion(); pintarValidacion(); if (a.Id) programarValidacion();
        });
        $id('cEjercicio').addEventListener('change', function () { a.Ejercicio = parseInt(this.value, 10); cargarOficios(); cargarCancelaciones(); });
        $id('btnGuardarEncabezado').addEventListener('click', function () { guardar().then(function () { if (!a.Movimientos.length) agregarMovimiento(); }).catch(function () { }); });
        $id('btnGuardar').addEventListener('click', function () { guardar().catch(function () { }); });
        $id('btnTramite').addEventListener('click', function () { accion('tramite'); });
        $id('btnRegistrar').addEventListener('click', function () { accion('registrar'); });
        $id('btnCancelar').addEventListener('click', cancelar);
        $id('btnAnular').addEventListener('click', anular);
        $id('btnGuardarOficio').addEventListener('click', guardarOficio);
        window.addEventListener('beforeunload', function (e) { if (cambios && editable()) { e.preventDefault(); e.returnValue = ''; } });

        var id = parseInt(new URLSearchParams(location.search).get('id'), 10);
        var deCancelacion = parseInt(new URLSearchParams(location.search).get('cancelacion'), 10);
        cargarEjercicios().then(cargarOficios).then(function () { return id ? abrir(id) : nueva(); }).then(function () {
            return cargarCancelaciones().then(function () {
                // Viene de "Capturar adecuación" en una cancelación: traspaso compensado por el total
                if (!id && deCancelacion) {
                    var c = cancelaciones.filter(function (x) { return x.Id === deCancelacion; })[0];
                    if (c) {
                        $id('cTipo').value = 'ET'; a.TipoClave = 'ET'; $id('lblReglas').textContent = AYUDA.ET || '';
                        a.CancelacionId = c.Id; a.NumCancelacion = c.NumDocumento; a.Total = num(c.Importe); $id('cTotal').value = a.Total.toFixed(2);
                        pintarCancelacion();
                    }
                }
            });
        });
    });
})();
