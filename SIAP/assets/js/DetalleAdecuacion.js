/* =====================================================================================
   SIAP · Afectaciones por adecuación
   Lista de adecuaciones (api/adecuaciones/motor/lista) y, para la elegida, lo que hizo en cada
   clave mes por mes: antes, cada movimiento y después (api/adecuaciones/motor/{id}/afectaciones).
   DetalleAdecuacion.aspx?id=123 abre directo esa adecuación.
   ===================================================================================== */
(function () {
    'use strict';
    var API = 'api/adecuaciones/motor/';
    var MESES = ['Por liberar', 'Ene', 'Feb', 'Mar', 'Abr', 'May', 'Jun', 'Jul', 'Ago', 'Sep', 'Oct', 'Nov', 'Dic'];
    var TIPOS = { ET: 'Traspaso', EA: 'Ampliación', ER: 'Reducción', EL: 'Liberación', EC: 'Recalendarización' };
    var PAPEL = { CEDE: 'Cede', RECIBE: 'Recibe', LIBERA: 'Libera', CONTRAPARTE: 'Contraparte (Hacienda)' };
    var ESTADO_MOV = { APLICADO: 'aplicado', PENDIENTE: 'por recibir', REVERTIDO: 'devuelto', DESCARTADO: 'descartado', 'SIN APLICAR': 'sin aplicar' };
    var mx = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' });
    var seleccionado = null, temporizador = null;

    function $id(id) { return document.getElementById(id); }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function dinero(v) { return mx.format(Number(v) || 0); }
    function fecha(f, hora) {
        if (!f || f.substring(0, 4) === '0001') return '';
        var p = f.substring(0, 10).split('-'), t = p[2] + '/' + p[1] + '/' + p[0];
        return hora && f.length > 15 ? t + ' ' + f.substring(11, 16) : t;
    }
    function api(ruta) {
        return fetch(ruta, { credentials: 'same-origin' }).then(function (r) {
            return r.text().then(function (t) {
                var d = null; try { d = t ? JSON.parse(t) : null; } catch (e) { d = t; }
                if (!r.ok) { var e = new Error(d && (d.mensaje || d.Message) || 'Error ' + r.status); e.status = r.status; throw e; }
                return d;
            });
        });
    }
    function linkClave(c) { return '<a class="mono" href="DetalleClave.aspx?clave=' + encodeURIComponent(c) + '" title="Ver la clave">' + esc(c) + '</a>'; }

    // ------------------------------------------------------------------ lista
    function cargarEjercicios() {
        return api('api/presupuesto/ejercicios').then(function (lista) {
            var hoy = new Date().getFullYear();
            var anios = (lista || []).filter(function (e) { return e.TieneEstructura; }).map(function (e) { return e.Anio; });
            if (anios.length === 0) anios.push(hoy);
            anios.sort(function (a, b) { return b - a; });
            $id('fEjercicio').innerHTML = anios.map(function (a) { return '<option' + (a === hoy ? ' selected' : '') + '>' + a + '</option>'; }).join('');
        }).catch(function () { $id('fEjercicio').innerHTML = '<option>' + new Date().getFullYear() + '</option>'; });
    }

    function cargarLista() {
        var q = 'lista?ejercicio=' + $id('fEjercicio').value +
            ($id('fEstatus').value ? '&estatus=' + $id('fEstatus').value : '') +
            ($id('fTipo').value ? '&tipo=' + $id('fTipo').value : '') +
            ($id('fTexto').value.trim() ? '&texto=' + encodeURIComponent($id('fTexto').value.trim()) : '');
        $id('lista').innerHTML = '<div class="text-xs text-muted">Cargando…</div>';
        return api(API + q).then(function (lista) {
            lista = lista || [];
            $id('lblCuantas').textContent = lista.length + ' adecuación(es)' + (lista.length === 500 ? ' (se muestran las 500 más recientes)' : '');
            $id('lista').innerHTML = lista.length ? lista.map(function (a) {
                return '<div class="item-adec e' + a.EstatusId + (a.Id === seleccionado ? ' activo' : '') + '" data-id="' + a.Id + '">' +
                    '<div class="d-flex justify-content-between"><b class="mono">' + esc(a.NumSolicitud || '(sin solicitud)') + '</b><span class="chip e' + a.EstatusId + '">' + esc(a.Estatus) + '</span></div>' +
                    '<div class="d-flex justify-content-between mt-1"><span>' + esc(a.TipoClave) + ' · ' + esc(a.TipoNombre) + ' · ' + fecha(a.Fecha) + '</span><b>' + dinero(a.Total) + '</b></div>' +
                    '<div class="text-muted" style="font-size:.7rem;">' + (a.NumOficio ? esc(a.NumOficio) : 'Sin oficio') + ' · ' + a.Claves + ' clave(s)' + (a.Origen === 'PDF' ? ' · PDF' : '') + '</div>' +
                    '</div>';
            }).join('') : '<div class="text-xs text-muted">No hay adecuaciones con esos filtros.</div>';
        }).catch(function (e) { $id('lista').innerHTML = '<div class="text-xs text-danger">' + esc(e.message) + '</div>'; });
    }

    // ------------------------------------------------------------------ detalle
    function abrir(id) {
        seleccionado = id;
        document.querySelectorAll('.item-adec').forEach(function (el) { el.classList.toggle('activo', parseInt(el.dataset.id, 10) === id); });
        history.replaceState(null, '', 'DetalleAdecuacion.aspx?id=' + id);
        $id('detalle').innerHTML = '<div class="glass-card vacio">Cargando…</div>';
        api(API + id + '/afectaciones').then(pintar).catch(function (e) {
            $id('detalle').innerHTML = '<div class="glass-card vacio text-danger">' + esc(e.message) + '</div>';
        });
    }

    function pintar(d) {
        var a = d.Adecuacion;
        var h = '<div class="glass-card p-3 mb-3">' +
            '<div class="d-flex flex-wrap gap-2 align-items-center mb-2">' +
            '<span class="chip tipo">' + esc(a.TipoClave) + ' · ' + esc(TIPOS[a.TipoClave] || a.TipoNombre) + '</span>' +
            '<span class="chip e' + a.EstatusId + '">' + esc(a.Estatus) + '</span>' +
            '<h6 class="mb-0 ms-1 mono" style="font-size:.95rem;">' + esc(a.NumSolicitud) + '</h6>' +
            '<span class="ms-auto d-flex flex-wrap gap-1">' +
            (a.TienePdf ? '<a class="btn btn-sm btn-outline-secondary mb-0" target="_blank" href="' + API + a.Id + '/pdf">Ver PDF de la adecuación</a>' : '') +
            (a.OficioId && a.OficioTieneCaratula ? '<a class="btn btn-sm btn-outline-secondary mb-0" target="_blank" href="' + API + 'oficios/' + a.OficioId + '/caratula">Ver oficio</a>' : '') +
            '<a class="btn btn-sm btn-outline-primary mb-0" href="CapturaAdecuacion.aspx?id=' + a.Id + '">' + (a.EstatusId === 1 ? 'Editar' : 'Ver captura') + '</a>' +
            '</span>' +
            '</div>' +
            '<div class="row g-3">' +
            dato('Oficio de autorización', (a.NumOficio || 'Sin oficio') + (a.FechaOficio ? ' · ' + fecha(a.FechaOficio) : '')) + dato('Fecha', fecha(a.Fecha)) + dato('Total', dinero(a.Total)) +
            dato('Origen', a.Origen === 'PDF' ? 'PDF de SIAHE' : 'Captura') +
            (a.FechaTramite ? dato('En trámite', fecha(a.FechaTramite, true)) : '') +
            (a.FechaRegistro ? dato('Registrada', fecha(a.FechaRegistro, true)) : '') +
            (a.FechaCancelacion ? dato('Cancelada', fecha(a.FechaCancelacion, true)) : '') +
            '</div>' +
            (a.Concepto ? '<div class="text-xs text-muted mt-2">' + esc(a.Concepto) + '</div>' : '') +
            (a.MotivoCancelacion ? '<div class="nota mt-2"><b>Motivo de cancelación:</b> ' + esc(a.MotivoCancelacion) + '</div>' : '') +
            (d.EsProyeccion && a.EstatusId === 1 ? '<div class="nota mt-2">Está en formulación: todavía no afecta ninguna clave. Abajo se ve lo que haría con el saldo de hoy.</div>' : '') +
            '</div>';

        // Origen y destino
        h += '<div class="glass-card p-3 mb-3"><h6 class="sec-titulo mb-2">Origen y destino del recurso</h6>' +
            '<div class="flujo"><div class="flujo-col"><h6>' + (a.TipoClave === 'EL' ? 'Sale del por liberar de' : 'Origen (ceden)') + '</h6>' +
            (a.TipoClave === 'EL' ? d.Destino.map(od).join('') : (d.Origen.length ? d.Origen.map(od).join('') : '<div class="text-xs text-muted">' + (a.TipoClave === 'EA' ? 'Hacienda (ampliación)' : '—') + '</div>')) +
            '</div><div class="flecha">&rarr;</div><div class="flujo-col"><h6>' + (a.TipoClave === 'EL' ? 'Se libera a los meses' : 'Destino (reciben)') + '</h6>' +
            (d.Destino.length ? d.Destino.map(od).join('') : '<div class="text-xs text-muted">' + (a.TipoClave === 'ER' ? 'Regresa a Hacienda' : '—') + '</div>') +
            '</div></div>' +
            (d.Contraparte.length ? '<div class="mt-2"><div class="text-xs text-muted mb-1">Contraparte de Hacienda (informativa, no se aplica):</div>' + d.Contraparte.map(od).join('') + '</div>' : '') +
            (a.TipoClave === 'ET' && d.Origen.length > 1 && d.Destino.length > 1 ? '<div class="text-xs text-muted mt-1">Varias claves ceden y varias reciben: cuadra en total, sin emparejar quién le da a quién.</div>' : '') +
            '</div>';

        // Cada clave
        if (!d.Claves.length) h += '<div class="glass-card vacio">La adecuación no tiene movimientos que afecten claves.</div>';
        d.Claves.forEach(function (c) { h += tarjetaClave(c); });
        $id('detalle').innerHTML = h;
    }

    function dato(t, v) { return '<div class="col-auto dato"><b>' + esc(t) + '</b><span>' + esc(v) + '</span></div>'; }

    function od(x) {
        return '<div class="od"><div>' + linkClave(x.Clave) + '<div class="text-muted" style="font-size:.68rem;">Mov. ' + x.Secuencia + ' · T/O ' + x.Operacion + ' · ' + esc(x.Meses) + '</div></div>' +
            '<b class="num">' + dinero(x.Importe) + '</b></div>';
    }

    function tarjetaClave(c) {
        // Solo los meses que tienen algo en algún renglón
        var cols = [];
        for (var i = 0; i < 13; i++) if (c.Filas.some(function (f) { return Math.abs(f.Valores[i]) >= 0.005; })) cols.push(i);
        if (cols.length === 0) cols = [0];
        var h = '<div class="glass-card p-3 mb-3">' +
            '<div class="d-flex flex-wrap gap-2 align-items-center mb-2">' + (c.Existe ? linkClave(c.Clave) : '<span class="mono">' + esc(c.Clave) + '</span>') +
            c.Papeles.map(function (p) { return '<span class="chip ' + p + '">' + esc(PAPEL[p] || p) + '</span>'; }).join('') +
            (c.ClaveNueva ? '<span class="chip nueva">Clave nueva</span>' : '') +
            '<span class="ms-auto text-sm"><b>' + dinero(c.Importe) + '</b></span></div>' +
            '<div class="table-responsive"><table class="tabla-k"><thead><tr><th>Concepto</th>' +
            cols.map(function (i) { return '<th>' + MESES[i] + '</th>'; }).join('') + '<th>Total</th></tr></thead><tbody>';
        c.Filas.forEach(function (f) {
            var mov = f.Tipo === 'MOVIMIENTO';
            h += '<tr class="' + f.Tipo + ' ' + (f.Estado ? f.Estado.replace(' ', '_') : '') + '"><td>' + esc(f.Concepto) +
                (f.Estado ? '<span class="estado-mov ' + f.Estado.replace(' ', '_') + '">' + esc(ESTADO_MOV[f.Estado] || f.Estado) + '</span>' : '') +
                (f.Fecha && f.Tipo === 'SALDO' ? '<span class="text-muted ms-2" style="font-size:.64rem;font-weight:400;">' + fecha(f.Fecha, true) + '</span>' : '') + '</td>' +
                cols.map(function (i) { return celda(f.Valores[i], mov); }).join('') + celda(f.Total, mov) + '</tr>';
        });
        h += '</tbody></table></div>';
        var mod = '';
        if (c.ModificadoAntes != null) {
            mod = 'Modificado: <b>' + dinero(c.ModificadoAntes) + '</b>' + (c.ModificadoDespues != null && Math.abs(c.ModificadoDespues - c.ModificadoAntes) >= 0.005 ? ' &rarr; <b>' + dinero(c.ModificadoDespues) + '</b>' : ' (sin cambio)');
        }
        if (c.Aumentos) mod += ' · Aumentos <b class="text-success">+' + dinero(c.Aumentos) + '</b>';
        if (c.Disminuciones) mod += ' · Disminuciones <b class="text-danger">−' + dinero(c.Disminuciones) + '</b>';
        h += '<div class="d-flex flex-wrap gap-3 align-items-center mt-2 text-xs">' + (mod ? '<span>' + mod + '</span>' : '') + '</div>';
        if (c.Nota) h += '<div class="nota mt-2">' + esc(c.Nota) + '</div>';
        if (cols.length < 13) h += '<div class="text-muted mt-1" style="font-size:.66rem;">Solo se muestran los meses que tienen importe.</div>';
        return h + '</div>';
    }

    function celda(v, signo) {
        v = Number(v) || 0;
        if (Math.abs(v) < 0.005) return '<td class="cero">' + (signo ? '—' : dinero(0)) + '</td>';
        return '<td class="' + (signo ? (v < 0 ? 'neg' : 'pos') : '') + '">' + (signo && v > 0 ? '+' : '') + dinero(v) + '</td>';
    }

    // ------------------------------------------------------------------ inicio
    document.addEventListener('DOMContentLoaded', function () {
        $id('lista').addEventListener('click', function (e) {
            var it = e.target.closest('.item-adec');
            if (it) abrir(parseInt(it.dataset.id, 10));
        });
        ['fEjercicio', 'fEstatus', 'fTipo'].forEach(function (k) { $id(k).addEventListener('change', cargarLista); });
        $id('fTexto').addEventListener('input', function () { clearTimeout(temporizador); temporizador = setTimeout(cargarLista, 400); });
        var id = parseInt(new URLSearchParams(location.search).get('id'), 10);
        cargarEjercicios().then(cargarLista).then(function () { if (id) abrir(id); });
    });
})();
