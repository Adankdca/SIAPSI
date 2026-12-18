/* =====================================================================================
   SIAP · Lista de ministraciones
   - Indicadores del ejercicio (registradas, borradores, canceladas)
   - Ministraciones con filtros y acciones (ver/editar, volante, registrar, eliminar borrador, cancelar)
   - "Por ministrar en el mes": por enlace, lo calendarizado, lo ministrado y lo que falta
   ===================================================================================== */
(function () {
    'use strict';
    var API = 'api/ministraciones/motor/';
    var MESES = ['', 'Enero', 'Febrero', 'Marzo', 'Abril', 'Mayo', 'Junio', 'Julio', 'Agosto', 'Septiembre', 'Octubre', 'Noviembre', 'Diciembre'];
    var mx = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' });
    var datos = [], tab = 'lista', tTexto = null;

    function $id(id) { return document.getElementById(id); }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function dinero(v) { return mx.format(Number(v) || 0); }
    function alerta(tipo, titulo, html) { return Swal.fire({ type: tipo, title: titulo, html: html || '', confirmButtonColor: '#9F2241' }); }
    function confirmar(titulo, html, boton) {
        return Swal.fire({ type: 'question', title: titulo, html: html, showCancelButton: true, confirmButtonText: boton || 'Sí', cancelButtonText: 'Regresar', confirmButtonColor: '#235B4E' })
            .then(function (r) { return !!r.value; });
    }
    function esperando(t) { Swal.fire({ title: t, allowOutsideClick: false, showConfirmButton: false }); Swal.showLoading(); }
    function api(metodo, ruta, cuerpo) {
        var op = { method: metodo, credentials: 'same-origin', headers: {} };
        if (cuerpo !== undefined) { op.headers['Content-Type'] = 'application/json'; op.body = JSON.stringify(cuerpo); }
        return fetch(ruta, op).then(function (r) {
            return r.text().then(function (t) {
                var d = null; try { d = t ? JSON.parse(t) : null; } catch (e) { d = t; }
                if (!r.ok) { var e = new Error(r.status === 401 ? 'La sesión expiró. Vuelva a iniciar sesión.' : (d && (d.mensaje || d.Message || d.ExceptionMessage) || 'Error ' + r.status)); e.status = r.status; e.datos = d; throw e; }
                return d;
            });
        });
    }

    function cargarEjercicios() {
        return api('GET', 'api/presupuesto/ejercicios').then(function (l) {
            var anios = (l || []).map(function (x) { return x.Anio; }), hoy = new Date().getFullYear();
            if (anios.indexOf(hoy) < 0) anios.push(hoy);
            anios.sort(function (a, b) { return b - a; });
            $id('fEjercicio').innerHTML = anios.map(function (x) { return '<option' + (x === hoy ? ' selected' : '') + '>' + x + '</option>'; }).join('');
        }).catch(function () { $id('fEjercicio').innerHTML = '<option>' + new Date().getFullYear() + '</option>'; });
    }

    function consulta() {
        return 'ejercicio=' + $id('fEjercicio').value +
            ($id('fMes').value ? '&mes=' + $id('fMes').value : '') +
            ($id('fEstatus').value ? '&estatus=' + $id('fEstatus').value : '') +
            ($id('fTipo').value ? '&tipoFolio=' + $id('fTipo').value : '') +
            ($id('fTexto').value.trim() ? '&texto=' + encodeURIComponent($id('fTexto').value.trim()) : '');
    }

    function cargar() {
        if (tab === 'resumen') return cargarResumen();
        var tb = $id('tabla').tBodies[0];
        tb.innerHTML = '<tr><td class="vacio" colspan="9">Cargando…</td></tr>';
        return api('GET', API + 'lista?' + consulta()).then(function (l) {
            datos = l || []; pintarKpis(); pintarLista();
        }).catch(function (e) { tb.innerHTML = '<tr><td class="vacio" colspan="9">No se pudo cargar: ' + esc(e.message) + '</td></tr>'; });
    }

    function pintarKpis() {
        function k(et, n, imp, acento, det) {
            return '<div class="col-6 col-md-3"><div class="kpi" style="--acento:' + acento + '"><span class="et">' + et + '</span><span class="val">' + n + ' · ' + dinero(imp) + '</span>' + (det ? '<span class="det">' + det + '</span>' : '') + '</div></div>';
        }
        function s(f) { var r = datos.filter(f); return [r.length, r.reduce(function (t, x) { return t + x.Importe - x.Cancelado; }, 0)]; }
        var reg = s(function (x) { return x.EstatusId === 2; }), bor = s(function (x) { return x.EstatusId === 1; }), can = datos.filter(function (x) { return x.EstatusId === 3; });
        var parc = datos.filter(function (x) { return x.EstatusId === 2 && x.Cancelado > 0; });
        $id('kpis').innerHTML =
            k('Registradas', reg[0], reg[1], '#235B4E', 'Neto de cancelaciones parciales' + (parc.length ? ' (' + parc.length + ' con cancelación parcial)' : '')) +
            k('Borradores', bor[0], bor[1], '#A7AAAD', 'No cuentan hasta registrarse') +
            k('Canceladas', can.length, can.reduce(function (t, x) { return t + x.Importe; }, 0), '#9F2241', '') +
            k('Claves ministradas', datos.filter(function (x) { return x.EstatusId === 2; }).reduce(function (t, x) { return t + x.Claves; }, 0), reg[1], '#BC955C', 'Con los filtros actuales');
    }

    function pintarLista() {
        var tb = $id('tabla').tBodies[0];
        if (!datos.length) { tb.innerHTML = '<tr><td class="vacio" colspan="9">No hay ministraciones con estos filtros.</td></tr>'; $id('tabla').tFoot.innerHTML = ''; return; }
        tb.innerHTML = datos.map(function (x) {
            var tipo = ['MM', 'MD', 'MV'].indexOf(x.TipoFolio) >= 0 ? x.TipoFolio : 'otro';
            var acc = '<a class="btn btn-outline-primary" href="CapturaMinistracion.aspx?id=' + x.Id + '">' + (x.EstatusId === 1 ? 'Editar' : 'Ver') + '</a>';
            if (x.TieneVolante) acc += '<a class="btn btn-outline-secondary" target="_blank" href="' + API + x.Id + '/volante">Volante</a>';
            if (x.EstatusId === 1) acc += '<button type="button" class="btn btn-outline-danger" data-eliminar="' + x.Id + '">Eliminar</button>';
            return '<tr><td><span class="chip ' + tipo + '">' + esc(x.TipoFolio) + '</span> <span class="mono">' + esc(x.Folio) + '</span></td>' +
                '<td>' + MESES[x.Mes] + '</td>' +
                '<td>' + (x.TipoClave ? '<span class="mono">' + esc(x.TipoClave) + '</span> ' : '') + '<span class="text-xs">' + esc(x.TipoDescripcion || '') + '</span></td>' +
                '<td class="enlaces">' + esc(x.Enlaces || '').split(' · ').join('<br/>') + '</td>' +
                '<td class="text-xs">' + (x.FuenteTipo === 'INICIAL' ? 'Pres. inicial' : x.FuenteTipo === 'VARIOS' ? 'Varios oficios' : x.FuenteTipo ? 'Adecuaciones' : 'Sin oficio') + '<br/><span class="mono">' + esc(x.NumOficio || '') + '</span></td>' +
                '<td class="num">' + dinero(x.Importe) + (x.Cancelado > 0 && x.EstatusId === 2 ? '<br/><span class="text-xs" style="color:#9F2241;">−' + dinero(x.Cancelado) + ' cancelado</span>' : '') + '</td>' +
                '<td class="num">' + x.Claves + '</td>' +
                '<td><span class="chip e' + x.EstatusId + '">' + esc(x.Estatus) + '</span></td>' +
                '<td class="acc">' + acc + '</td></tr>';
        }).join('');
        var vivos = datos.filter(function (x) { return x.EstatusId !== 3; });
        $id('tabla').tFoot.innerHTML = '<tr><td colspan="5">Total sin canceladas · ' + vivos.length + ' ministraciones</td><td class="num">' +
            dinero(vivos.reduce(function (t, x) { return t + x.Importe - x.Cancelado; }, 0)) + '</td><td class="num">' + vivos.reduce(function (t, x) { return t + x.Claves; }, 0) + '</td><td colspan="2"></td></tr>';
    }

    function cargarResumen() {
        var mes = $id('fMes').value || (new Date().getFullYear() === parseInt($id('fEjercicio').value, 10) ? new Date().getMonth() + 1 : 1);
        if (!$id('fMes').value) $id('fMes').value = mes;
        $id('tituloResumen').textContent = 'Por ministrar en ' + MESES[mes] + ' ' + $id('fEjercicio').value;
        var tb = $id('tablaResumen').tBodies[0];
        tb.innerHTML = '<tr><td class="vacio" colspan="8">Cargando…</td></tr>';
        return api('GET', API + 'resumen-mes?ejercicio=' + $id('fEjercicio').value + '&mes=' + mes).then(function (l) {
            l = l || [];
            if (!l.length) { tb.innerHTML = '<tr><td class="vacio" colspan="8">Ninguna clave tiene recurso en ' + MESES[mes] + '.</td></tr>'; $id('tablaResumen').tFoot.innerHTML = ''; return; }
            tb.innerHTML = l.map(function (r) {
                var e = r.Enlace, pct = r.Calendarizado > 0 ? Math.min(100, r.Ministrado / r.Calendarizado * 100) : 0;
                var llave = [e.TR, e.FF, e.SFF, e.RA, e.PF, e.DM, e.GA].join('|');
                return '<tr class="' + (r.Ministrable ? '' : 'no-min') + '"><td class="enlaces">' + esc([e.TR, e.FF, e.SFF, e.RA, e.PF, e.DM, e.GA].join(' ')) +
                    (r.Ministrable ? '' : ' <span class="chip e1">DM 3 · No ministrable</span>') + '</td>' +
                    '<td class="num">' + r.Claves + '</td><td class="num">' + dinero(r.Calendarizado) + '</td><td class="num">' + dinero(r.Ministrado) + '</td>' +
                    '<td><div class="barra"><i style="width:' + pct.toFixed(1) + '%"></i></div></td>' +
                    '<td class="num"><b>' + dinero(r.PorMinistrar) + '</b></td><td class="num">' + (r.PorRecibir ? dinero(r.PorRecibir) : '') + '</td>' +
                    '<td>' + (r.Ministrable && r.PorMinistrar > 0 ? '<a class="btn btn-sm btn-outline-primary mb-0 py-0 px-2" href="CapturaMinistracion.aspx?mes=' + mes + '&enlace=' + encodeURIComponent(llave) + '">Capturar volante</a>' : '') + '</td></tr>';
            }).join('');
            function s(k) { return l.filter(function (r) { return r.Ministrable; }).reduce(function (t, r) { return t + r[k]; }, 0); }
            $id('tablaResumen').tFoot.innerHTML = '<tr><td>Total ministrable</td><td></td><td class="num">' + dinero(s('Calendarizado')) + '</td><td class="num">' + dinero(s('Ministrado')) +
                '</td><td></td><td class="num">' + dinero(s('PorMinistrar')) + '</td><td class="num">' + dinero(s('PorRecibir')) + '</td><td></td></tr>';
        }).catch(function (e) { tb.innerHTML = '<tr><td class="vacio" colspan="8">No se pudo cargar: ' + esc(e.message) + '</td></tr>'; });
    }

    function init() {
        $id('fMes').innerHTML = '<option value="">Todos</option>' + MESES.slice(1).map(function (x, i) { return '<option value="' + (i + 1) + '">' + x + '</option>'; }).join('');
        ['fEjercicio', 'fMes', 'fEstatus', 'fTipo'].forEach(function (id) { $id(id).addEventListener('change', cargar); });
        $id('fTexto').addEventListener('input', function () { clearTimeout(tTexto); tTexto = setTimeout(cargar, 300); });
        document.querySelectorAll('[data-tab]').forEach(function (a) {
            a.addEventListener('click', function (e) {
                e.preventDefault(); tab = a.getAttribute('data-tab');
                document.querySelectorAll('[data-tab]').forEach(function (x) { x.classList.toggle('active', x === a); });
                $id('tabLista').style.display = tab === 'lista' ? '' : 'none';
                $id('tabResumen').style.display = tab === 'resumen' ? '' : 'none';
                cargar();
            });
        });
        $id('tabla').addEventListener('click', function (e) {
            var b = e.target.closest('[data-eliminar]'); if (!b) return;
            var id = b.getAttribute('data-eliminar'), x = datos.filter(function (d) { return String(d.Id) === id; })[0];
            confirmar('¿Eliminar el borrador?', 'Folio <b>' + esc(x.Folio) + '</b>. No afecta a ninguna clave.', 'Eliminar').then(function (ok) {
                if (!ok) return;
                api('POST', API + id + '/eliminar').then(cargar).catch(function (er) { alerta('error', 'No se eliminó', esc(er.message)); });
            });
        });
        cargarEjercicios().then(cargar);
    }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init); else init();
})();
