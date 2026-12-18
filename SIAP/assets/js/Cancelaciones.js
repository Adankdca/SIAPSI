/* SIAP · Cancelaciones de ministración: lista */
(function () {
    'use strict';
    var API = 'api/cancelaciones/';
    var mx = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' });
    var ESTATUS = { 1: 'En formulación', 2: 'En trámite', 3: 'Registrada', 4: 'Cancelada' };
    function $id(id) { return document.getElementById(id); }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function fecha(f) { if (!f) return ''; var d = new Date(f); return isNaN(d) ? '' : d.toLocaleDateString('es-MX', { day: '2-digit', month: '2-digit', year: 'numeric' }); }
    function api(ruta) {
        return fetch(ruta, { credentials: 'same-origin' }).then(function (r) {
            return r.text().then(function (t) {
                var d = null; try { d = t ? JSON.parse(t) : null; } catch (e) { d = t; }
                if (!r.ok) throw new Error(r.status === 401 ? 'La sesión expiró.' : (d && (d.mensaje || d.Message)) || 'Error ' + r.status);
                return d;
            });
        });
    }
    var tmr = null;
    function cargar() {
        var tb = $id('tabla').tBodies[0];
        tb.innerHTML = '<tr><td colspan="9" class="vacio">Cargando…</td></tr>';
        var q = 'lista?ejercicio=' + $id('fEjercicio').value + ($id('fEstatus').value ? '&estatus=' + $id('fEstatus').value : '') +
                ($id('fTexto').value.trim() ? '&texto=' + encodeURIComponent($id('fTexto').value.trim()) : '');
        api(API + q).then(function (l) {
            l = l || [];
            var vig = l.filter(function (x) { return x.EstatusId === 2 || x.EstatusId === 3; });
            var sum = function (a) { return a.reduce(function (t, x) { return t + x.Importe; }, 0); };
            $id('kTotal').textContent = mx.format(sum(vig));
            $id('kLibre').textContent = mx.format(sum(vig.filter(function (x) { return !x.AdecuacionId; })));
            $id('kUsado').textContent = mx.format(sum(vig.filter(function (x) { return x.AdecuacionId; })));
            $id('kDocs').textContent = l.length;
            tb.innerHTML = l.map(function (x) {
                var uso = x.AdecuacionId
                    ? '<a href="CapturaAdecuacion.aspx?id=' + x.AdecuacionId + '">' + esc(x.AdecuacionTipo === 'ER' ? 'Reducción líquida ' : 'Traspaso compensado ') + esc(x.AdecuacionSolicitud || '') + '</a><div class="ayuda">' + esc(x.AdecuacionEstatus || '') + '</div>'
                    : (x.EstatusId === 2 || x.EstatusId === 3 ? '<span class="chip e2">Disponible para adecuación</span>' : '<span class="ayuda">—</span>');
                return '<tr><td class="mono"><a href="CapturaCancelacion.aspx?id=' + x.Id + '">' + esc(x.NumDocumento) + '</a>' + (x.TienePdf ? ' <i class="fa-regular fa-file-pdf text-danger" title="Tiene PDF"></i>' : '') +
                    '<div class="ayuda">' + esc(x.Concepto || '') + '</div></td><td>' + fecha(x.Fecha) + '</td><td>' + esc(x.Meses || '') + '</td>' +
                    '<td class="mono">' + esc(x.Folios || '') + '</td><td class="num">' + mx.format(x.Importe) + '</td><td class="num">' + x.Renglones + '</td>' +
                    '<td><span class="chip e' + x.EstatusId + '">' + ESTATUS[x.EstatusId] + '</span></td><td>' + uso + '</td>' +
                    '<td><a class="btn btn-xs btn-outline-primary mb-0 py-0 px-2" href="CapturaCancelacion.aspx?id=' + x.Id + '">Ver</a></td></tr>';
            }).join('') || '<tr><td colspan="9" class="vacio">No hay cancelaciones con estos filtros.</td></tr>';
        }).catch(function (e) { tb.innerHTML = '<tr><td colspan="9" class="vacio text-danger">' + esc(e.message) + '</td></tr>'; });
    }
    document.addEventListener('DOMContentLoaded', function () {
        var hoy = new Date().getFullYear();
        api('api/presupuesto/ejercicios').then(function (l) { return (l || []).map(function (x) { return x.Anio; }); }).catch(function () { return []; }).then(function (a) {
            if (a.indexOf(hoy) < 0) a.unshift(hoy);
            a.sort(function (x, y) { return y - x; });
            $id('fEjercicio').innerHTML = a.map(function (x) { return '<option' + (x === hoy ? ' selected' : '') + '>' + x + '</option>'; }).join('');
            cargar();
        });
        $id('fEjercicio').onchange = cargar; $id('fEstatus').onchange = cargar;
        $id('fTexto').oninput = function () { clearTimeout(tmr); tmr = setTimeout(cargar, 350); };
    });
})();
