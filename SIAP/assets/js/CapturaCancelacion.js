/* =====================================================================================
   SIAP · Captura de una cancelación de ministración (documento OM de Finanzas)
   - Se lee del PDF del documento o se captura: clave, mes, orden de ministración e importe.
   - Cada renglón va al MES DE LA MINISTRACIÓN; no puede pasar del saldo cancelable:
     ministrado − (cancelado + gastos + reintegro).
   - Formulación → En trámite (ya aplica) → Registrada. Su recurso lo usa una adecuación completa
     (traspaso compensado o reducción líquida).
   ===================================================================================== */
(function () {
    'use strict';
    var API = 'api/cancelaciones/';
    var MESES = ['', 'Enero', 'Febrero', 'Marzo', 'Abril', 'Mayo', 'Junio', 'Julio', 'Agosto', 'Septiembre', 'Octubre', 'Noviembre', 'Diciembre'];
    var ESTATUS = { 1: 'En formulación', 2: 'En trámite', 3: 'Registrada', 4: 'Cancelada' };
    var mx = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' });
    var c = null;              // la cancelación abierta
    var saldos = {};           // clave → [ { Mes, Folio, Cancelable, ... } ]
    var archivoTmp = null;     // PDF leído y todavía no guardado

    function $id(id) { return document.getElementById(id); }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (x) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[x]; }); }
    function dinero(v) { return mx.format(Number(v) || 0); }
    function num(v) { var n = parseFloat(String(v == null ? '' : v).replace(/[$,\s]/g, '')); return isNaN(n) ? 0 : Math.round(n * 100) / 100; }
    function alerta(tipo, titulo, html) { return Swal.fire({ type: tipo, title: titulo, html: html || '', confirmButtonColor: '#9F2241' }); }
    function confirmar(titulo, html, boton) {
        return Swal.fire({ type: 'question', title: titulo, html: html, showCancelButton: true, confirmButtonText: boton, cancelButtonText: 'Regresar', confirmButtonColor: '#9F2241' })
            .then(function (r) { return !!r.value; });
    }
    function esperando(t) { Swal.fire({ title: t, allowOutsideClick: false, showConfirmButton: false }); Swal.showLoading(); }
    function aviso(t) { Swal.fire({ type: 'success', title: t, timer: 1500, showConfirmButton: false }); }
    function api(metodo, ruta, cuerpo) {
        var op = { method: metodo, credentials: 'same-origin', headers: {} };
        if (cuerpo instanceof FormData) op.body = cuerpo;
        else if (cuerpo !== undefined) { op.headers['Content-Type'] = 'application/json'; op.body = JSON.stringify(cuerpo); }
        return fetch(ruta, op).then(function (r) {
            return r.text().then(function (t) {
                var d = null; try { d = t ? JSON.parse(t) : null; } catch (e) { d = t; }
                if (!r.ok) { var e = new Error(r.status === 401 ? 'La sesión expiró. Vuelva a iniciar sesión.' : (d && (d.mensaje || d.Message || d.ExceptionMessage)) || 'Error ' + r.status); e.datos = d; throw e; }
                if (metodo !== 'GET' && window.Historial) setTimeout(Historial.refrescar, 400);   // el movimiento ya quedó en el historial
                return d;
            });
        });
    }
    function lista(items) { return '<ul class="text-start text-sm mt-2">' + items.map(function (x) { return '<li>' + esc(x).replace(/\n/g, '<br/>') + '</li>'; }).join('') + '</ul>'; }
    function fechaInput(f) { if (!f) return ''; var s = String(f); return s.length >= 10 ? s.substring(0, 10) : ''; }
    function editable() { return !c || !c.EstatusId || c.EstatusId === 1; }

    // ------------------------------------------------------------------ renglones
    function filaHtml(r, i) {
        var s = saldos[r.Clave] || null;
        var meses = s ? s.reduce(function (a, x) { if (a.indexOf(x.Mes) < 0) a.push(x.Mes); return a; }, []) : [];
        if (r.Mes && meses.indexOf(r.Mes) < 0) meses.push(r.Mes);
        meses.sort(function (a, b) { return a - b; });
        var optMes = '<option value="">—</option>' + (meses.length ? meses : [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]).map(function (m) {
            return '<option value="' + m + '"' + (m === r.Mes ? ' selected' : '') + '>' + MESES[m] + '</option>';
        }).join('');
        var folios = s ? s.filter(function (x) { return !r.Mes || x.Mes === r.Mes; }) : [];
        var optFol = '<option value="">—</option>' + folios.map(function (x) {
            return '<option value="' + esc(x.Folio) + '"' + (x.Folio === r.Folio ? ' selected' : '') + '>' + esc(x.Folio) + ' · cancelable ' + dinero(x.Cancelable) + '</option>';
        }).join('') + (r.Folio && !folios.some(function (x) { return x.Folio === r.Folio; }) ? '<option selected value="' + esc(r.Folio) + '">' + esc(r.Folio) + ' (no encontrada)</option>' : '');
        var sel = s ? s.filter(function (x) { return x.Folio === r.Folio && x.Mes === r.Mes; })[0] : null;
        var cancelable = sel ? sel.Cancelable : r.Cancelable;
        var resumen = s && s.length ? '<div class="saldos">Meses ministrados (del más antiguo): ' + s.map(function (x) {
            return MESES[x.Mes].substring(0, 3) + ' ' + esc(x.Folio) + ' <b>' + dinero(x.Cancelable) + '</b>';
        }).join(' · ') + '</div>' : (r.Clave && r.Clave.length >= 20 && s ? '<div class="saldos text-danger">La clave no tiene ministraciones registradas.</div>' : '');
        var errs = (r.Errores || []).map(function (e) { return '<div class="err">' + esc(e) + '</div>'; }).join('');
        return '<tr data-i="' + i + '" class="' + ((r.Errores || []).length ? 'con-error' : '') + '"><td>' + (i + 1) + '</td>' +
            '<td><input class="form-control mono in-clave" data-c="Clave" value="' + esc(r.Clave || '') + '" maxlength="70" spellcheck="false" placeholder="Clave presupuestal (58)" />' + resumen + errs + '</td>' +
            '<td><select class="form-select" data-c="Mes">' + optMes + '</select></td>' +
            '<td><select class="form-select mono" data-c="Folio">' + optFol + '</select></td>' +
            '<td><input type="number" step="0.01" class="form-control text-end" data-c="Importe" value="' + (r.Importe ? num(r.Importe).toFixed(2) : '') + '" /></td>' +
            '<td class="num">' + (r.SaldoMesDocumento != null ? dinero(r.SaldoMesDocumento) : '<span class="ayuda">—</span>') + '</td>' +
            '<td class="num' + (cancelable != null && num(r.Importe) > cancelable ? ' text-danger' : '') + '">' + (cancelable != null ? dinero(cancelable) : '') + '</td>' +
            '<td><button type="button" class="btn btn-link text-danger p-0 m-0 btn-quitar" title="Quitar">✕</button></td></tr>';
    }
    function pintarFilas() {
        $id('filas').innerHTML = c.Renglones.map(filaHtml).join('') || '<tr><td colspan="8" class="vacio">Lea el PDF del documento o agregue renglones.</td></tr>';
        var suma = c.Renglones.reduce(function (t, r) { return t + num(r.Importe); }, 0);
        $id('tSuma').textContent = dinero(suma);
        var dif = Math.round((num($id('cImporte').value) - suma) * 100) / 100;
        $id('tDif').innerHTML = dif === 0 ? '<span class="text-success">Cuadra con el ABONO</span>' : '<span class="text-danger">Diferencia con el ABONO: ' + dinero(dif) + '</span>';
    }
    function cargarSaldos(clave) {
        if (!clave || clave.length < 20 || saldos[clave]) return Promise.resolve();
        return api('GET', API + 'saldos?clave=' + encodeURIComponent(clave) + '&ejercicio=' + $id('cEjercicio').value)
            .then(function (s) { saldos[clave] = s || []; }).catch(function () { saldos[clave] = []; });
    }
    function cargarTodosLosSaldos() {
        return Promise.all(c.Renglones.map(function (r) { return cargarSaldos(r.Clave); })).then(pintarFilas);
    }

    // ------------------------------------------------------------------ pintar todo
    function leer() {
        return {
            Id: c.Id || 0, Ejercicio: parseInt($id('cEjercicio').value, 10), NumDocumento: $id('cDocumento').value.trim().toUpperCase(),
            Fecha: $id('cFecha').value || null, Importe: num($id('cImporte').value), Concepto: $id('cConcepto').value.trim(),
            Origen: c.Origen || 'MANUAL', ArchivoTemporal: archivoTmp,
            Renglones: c.Renglones.map(function (r, i) {
                return { Renglon: i + 1, Clave: (r.Clave || '').replace(/\s/g, '').toUpperCase(), Mes: r.Mes || 0, Folio: (r.Folio || '').toUpperCase(),
                         Importe: num(r.Importe), SaldoMesDocumento: r.SaldoMesDocumento };
            })
        };
    }
    function pintar() {
        if (window.Historial) Historial.pintar('historial', 'CANCELACION', c && c.Id);
        var e = c.EstatusId || 0;
        $id('titulo').textContent = c.Id ? 'Cancelación ' + c.NumDocumento : 'Nueva cancelación de ministración';
        $id('chipEstatus').className = 'chip e' + (e || 1);
        $id('chipEstatus').textContent = e ? ESTATUS[e] : 'Nueva';
        $id('lblOrigen').textContent = c.Origen === 'PDF' ? 'Leída del PDF del documento' : '';
        $id('cEjercicio').value = c.Ejercicio || $id('cEjercicio').value;
        $id('cDocumento').value = c.NumDocumento || '';
        $id('cFecha').value = fechaInput(c.Fecha);
        $id('cImporte').value = c.Importe ? num(c.Importe).toFixed(2) : '';
        $id('cConcepto').value = c.Concepto || '';
        $id('btnVerPdf').style.display = c.Id && c.TienePdf ? '' : 'none';
        // PDF: en formulación se lee y llena todo; ya guardada (cualquier estatus) se puede adjuntar o reemplazar sin leerlo
        $id('boxAdjuntar').style.display = c.Id && e !== 4 ? '' : 'none';
        $id('lblAdjuntar').textContent = c.TienePdf ? 'Reemplazar PDF del documento' : 'Adjuntar PDF del documento';
        $id('lblPdf').innerHTML = archivoTmp ? '<span class="text-warning">PDF leído: se guarda al pulsar Guardar.</span>' :
            c.Id ? (c.TienePdf ? '<span class="text-success">PDF guardado.</span>' : '<span class="text-danger">Sin PDF guardado.</span>') : '';
        $id('btnVerPdf').href = c.Id ? API + c.Id + '/pdf' : '#';
        $id('editable').disabled = !editable();
        $id('btnGuardar').style.display = editable() ? '' : 'none';
        $id('btnTramite').style.display = editable() ? '' : 'none';
        $id('btnRevisar').style.display = editable() ? '' : 'none';
        $id('btnRegistrar').style.display = e <= 2 && e !== 4 ? '' : 'none';
        $id('btnCancelar').style.display = c.Id && (e === 1 || e === 2 || (e === 3 && window.ES_ADMIN === true)) ? '' : 'none';
        $id('lblPie').textContent = e === 2 ? 'En trámite: ya se quitó lo cancelado de las ministraciones y del calendario de cada mes.' :
            e === 3 ? 'Registrada.' : e === 4 ? 'Cancelada' + (c.MotivoCancelacion ? ': ' + c.MotivoCancelacion : '.') :
            'En formulación todavía no afecta las ministraciones ni las claves.';
        pintarMensajes();
        pintarUso();
        pintarFilas();
    }
    function pintarMensajes() {
        var h = '';
        if ((c.Errores || []).length) h += '<div class="msg error"><b>Para enviar a trámite falta:</b>' + lista(c.Errores) + '</div>';
        if ((c.Avisos || []).length) h += '<div class="msg aviso"><b>Avisos:</b>' + lista(c.Avisos) + '</div>';
        if (c.Revisada && !(c.Errores || []).length && editable()) h += '<div class="msg bien"><i class="fa-solid fa-circle-check me-1"></i>Todo correcto: se puede enviar a trámite.</div>';
        $id('mensajes').innerHTML = h;
    }
    function pintarUso() {
        var e = c.EstatusId || 0;
        $id('cardUso').style.display = e === 2 || e === 3 ? '' : 'none';
        if (!(e === 2 || e === 3)) return;
        $id('uso').innerHTML = c.AdecuacionId
            ? 'El recurso (' + dinero(c.Importe) + ') lo usa la adecuación <a href="CapturaAdecuacion.aspx?id=' + c.AdecuacionId + '"><b>' + esc(c.AdecuacionSolicitud || ('Id ' + c.AdecuacionId)) + '</b></a> (' +
              (c.AdecuacionTipo === 'ER' ? 'reducción líquida: regresa a Hacienda' : 'traspaso compensado') + ' · ' + esc(c.AdecuacionEstatus || '') + ').'
            : '<b>' + dinero(c.Importe) + '</b> en posición virtual, sin usar. Capture una adecuación por el total: <b>traspaso compensado (ET)</b> para que otra clave lo reciba ' +
              '(en el mes actual o después) o <b>reducción líquida (ER)</b> para regresarlo a Hacienda, y elija esta cancelación como origen. ' +
              '<a class="btn btn-xs btn-guinda mb-0 ms-1" href="CapturaAdecuacion.aspx?cancelacion=' + c.Id + '">Capturar adecuación</a>';
    }

    // ------------------------------------------------------------------ acciones
    function revisar() {
        return api('POST', API + 'revisar', leer()).then(function (r) {
            mezclar(r); c.Revisada = true; pintar();
        }).catch(function (e) { alerta('error', 'No se pudo revisar', esc(e.message)); });
    }
    /** Toma del servidor errores y datos calculados sin perder lo capturado. */
    function mezclar(r) {
        c.Errores = r.Errores || []; c.Avisos = r.Avisos || [];
        (r.Renglones || []).forEach(function (x, i) {
            var y = c.Renglones[i]; if (!y) return;
            y.Errores = x.Errores || []; y.Cancelable = x.Cancelable; y.Ministrado = x.Ministrado; y.Clave = x.Clave;
        });
    }
    function guardar() {
        var d = leer();
        if (!d.NumDocumento) { alerta('warning', 'Falta el documento', 'Capture el número de documento de la cancelación.'); return Promise.reject(new Error('dato')); }
        esperando('Guardando…');
        return api('POST', API + 'guardar', d).then(function (r) {
            archivoTmp = null; Swal.close();
            if (!c.Id) history.replaceState(null, '', 'CapturaCancelacion.aspx?id=' + r.Id);
            c = r; c.Revisada = true; pintar(); return r;
        }).catch(function (e) { Swal.close(); if (e.message !== 'dato') alerta('error', 'No se guardó', esc(e.message)); throw e; });
    }
    function accion(tipo) {
        var t = {
            tramite: ['¿Enviar a trámite?', 'Desde ahora se quita lo cancelado de cada ministración y del calendario del <b>mes de la ministración</b>, para que no se vuelva a ministrar.', 'Enviar a trámite'],
            registrar: ['¿Registrar la cancelación?', (c.EstatusId === 2 ? '' : 'Primero se envía a trámite (se aplica). ') + 'Queda registrada y su recurso listo para una adecuación.', 'Registrar']
        }[tipo];
        confirmar(t[0], t[1], t[2]).then(function (ok) {
            if (!ok) return;
            var antes = editable() ? guardar() : Promise.resolve(c);
            antes.then(function (g) {
                if (editable() && g && (g.Errores || []).length) { alerta('warning', 'Revise los renglones', lista(g.Errores)); throw new Error('dato'); }
                esperando(tipo === 'tramite' ? 'Enviando a trámite…' : 'Registrando…');
                return api('POST', API + c.Id + '/' + tipo);
            }).then(function (r) {
                return abrir(r.Id).then(function () { aviso(ESTATUS[r.EstatusId]); });
            }).catch(function (e) { if (e.message === 'dato') return; Swal.close(); alerta('error', 'No se pudo', lista(String(e.message).split('\n- ').filter(Boolean))); });
        });
    }
    function cancelar() {
        Swal.fire({
            type: 'warning', title: '¿Cancelar este documento?', input: 'text', inputPlaceholder: 'Motivo',
            html: c.EstatusId >= 2 ? 'Se devuelve lo cancelado a las ministraciones y al calendario de cada mes.' : '', showCancelButton: true,
            confirmButtonText: 'Cancelar documento', cancelButtonText: 'Regresar', confirmButtonColor: '#9F2241',
            inputValidator: function (v) { return !v || !v.trim() ? 'Capture el motivo' : null; }
        }).then(function (r) {
            if (!r.value) return;
            esperando('Cancelando…');
            api('POST', API + c.Id + '/cancelar', { Motivo: r.value.trim() }).then(function (x) { return abrir(x.Id).then(function () { aviso('Cancelada'); }); })
                .catch(function (e) { Swal.close(); alerta('error', 'No se pudo cancelar', esc(e.message)); });
        });
    }
    function leerPdf(file) {
        var fd = new FormData(); fd.append('archivo', file, file.name);
        esperando('Leyendo el PDF…');
        api('POST', API + 'leer-pdf', fd).then(function (r) {
            Swal.close();
            archivoTmp = r.ArchivoTemporal;
            var id = c.Id; c = r; c.Id = id || 0; c.EstatusId = 1; c.Revisada = true;
            if (r.Ejercicio) $id('cEjercicio').value = r.Ejercicio;
            saldos = {};
            return cargarTodosLosSaldos().then(pintar);
        }).catch(function (e) {
            Swal.close();
            // Si no se pudo leer pero la cancelación ya está guardada, se puede adjuntar tal cual
            if (c.Id) {
                Swal.fire({ type: 'warning', title: 'No se pudo leer el PDF', html: esc(e.message) + '<br/><br/>¿Lo adjunto a la cancelación sin leerlo?',
                    showCancelButton: true, confirmButtonText: 'Adjuntar', cancelButtonText: 'No', confirmButtonColor: '#9F2241' })
                    .then(function (r) { if (r.value) adjuntarPdf(file); });
            } else alerta('error', 'No se pudo leer el PDF', esc(e.message) + '<br/><br/>Capture los datos a mano, guarde, y después use "Adjuntar PDF".');
        });
    }
    /** Adjunta o reemplaza el PDF de una cancelación ya guardada (sin leerlo). */
    function adjuntarPdf(file) {
        if (!c.Id) { alerta('warning', 'Primero guarde la cancelación'); return; }
        var fd = new FormData(); fd.append('archivo', file, file.name);
        esperando('Guardando el PDF…');
        api('POST', API + c.Id + '/pdf', fd).then(function (r) {
            return abrir(c.Id).then(function () { alerta('success', 'PDF guardado', '<span class="text-sm">' + esc(r.ArchivoPdf) + '</span>'); });
        }).catch(function (e) { Swal.close(); alerta('error', 'No se guardó el PDF', esc(e.message)); });
    }
    function abrir(id) {
        return api('GET', API + id).then(function (r) { c = r; c.Revisada = true; saldos = {}; pintar(); return cargarTodosLosSaldos(); });
    }

    document.addEventListener('DOMContentLoaded', function () {
        var hoy = new Date().getFullYear();
        c = { Id: 0, EstatusId: 0, Renglones: [], Errores: [], Avisos: [] };
        api('GET', 'api/presupuesto/ejercicios').then(function (l) { return (l || []).map(function (x) { return x.Anio; }); }).catch(function () { return []; }).then(function (a) {
            if (a.indexOf(hoy) < 0) a.unshift(hoy);
            a.sort(function (x, y) { return y - x; });
            $id('cEjercicio').innerHTML = a.map(function (x) { return '<option' + (x === hoy ? ' selected' : '') + '>' + x + '</option>'; }).join('');
            var id = parseInt(new URLSearchParams(location.search).get('id') || '0', 10);
            if (id) { esperando('Abriendo…'); return abrir(id).then(function () { Swal.close(); }).catch(function (e) { Swal.close(); alerta('error', 'No se pudo abrir', esc(e.message)); }); }
            c.Renglones.push({}); pintar();
        });
        $id('cPdf').addEventListener('change', function () { if (this.files[0]) leerPdf(this.files[0]); this.value = ''; });
        $id('cPdfAdjuntar').addEventListener('change', function () { if (this.files[0]) adjuntarPdf(this.files[0]); this.value = ''; });
        $id('cImporte').addEventListener('input', pintarFilas);
        $id('btnAgregar').addEventListener('click', function () { c.Renglones.push({}); pintarFilas(); });
        $id('filas').addEventListener('click', function (e) {
            var b = e.target.closest('.btn-quitar'); if (!b) return;
            c.Renglones.splice(parseInt(b.closest('tr').getAttribute('data-i'), 10), 1); pintarFilas();
        });
        $id('filas').addEventListener('change', function (e) {
            var el = e.target, tr = el.closest('tr'); if (!tr || !el.getAttribute('data-c')) return;
            var r = c.Renglones[parseInt(tr.getAttribute('data-i'), 10)], k = el.getAttribute('data-c');
            if (k === 'Clave') { r.Clave = el.value.replace(/\s/g, '').toUpperCase(); r.Errores = []; cargarSaldos(r.Clave).then(function () {
                var s = saldos[r.Clave] || [];
                if (!r.Mes && s.length) { var p = s.filter(function (x) { return x.Cancelable > 0; })[0] || s[0]; r.Mes = p.Mes; r.Folio = p.Folio; }
                pintarFilas(); }); return; }
            if (k === 'Mes') { r.Mes = parseInt(el.value, 10) || 0; var f = (saldos[r.Clave] || []).filter(function (x) { return x.Mes === r.Mes; }); r.Folio = f.length === 1 ? f[0].Folio : ''; }
            if (k === 'Folio') r.Folio = el.value;
            if (k === 'Importe') r.Importe = num(el.value);
            pintarFilas();
        });
        $id('btnRevisar').addEventListener('click', revisar);
        $id('btnGuardar').addEventListener('click', function () { guardar().then(function () { aviso('Guardada'); }).catch(function () { }); });
        $id('btnTramite').addEventListener('click', function () { accion('tramite'); });
        $id('btnRegistrar').addEventListener('click', function () { accion('registrar'); });
        $id('btnCancelar').addEventListener('click', cancelar);
    });
})();
