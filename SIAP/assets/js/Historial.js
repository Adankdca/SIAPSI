/**
 * Historial de movimientos de un documento: quién hizo cada movimiento y cuándo.
 * Uso: Historial.pintar('historial', 'ADECUACION', id)  — el contenedor queda oculto mientras no haya Id.
 */
(function (w) {
    'use strict';
    var ACCIONES = {
        Guardar: ['Capturó', 'fa-floppy-disk', 'sec'], GuardarBorrador: ['Guardó borrador', 'fa-floppy-disk', 'sec'], Modificar: ['Modificó', 'fa-pen', 'sec'],
        Tramite: ['Envió a trámite', 'fa-paper-plane', 'tra'], Registrar: ['Registró', 'fa-circle-check', 'ok'],
        Cancelar: ['Canceló', 'fa-ban', 'mal'], CancelarParcial: ['Canceló parcial', 'fa-ban', 'mal'], Anular: ['Canceló (anuló registrada)', 'fa-rotate-left', 'mal'],
        EliminarBorrador: ['Eliminó borrador', 'fa-trash', 'mal'], SubirPdf: ['Subió PDF', 'fa-file-pdf', 'sec'], SubirVolante: ['Subió volante', 'fa-file-pdf', 'sec'],
        AsignarOficio: ['Asignó oficio', 'fa-link', 'sec'], CorregirFolio: ['Corrigió el folio', 'fa-pen-to-square', 'tra'], UsadaPorAdecuacion: ['Ligada a adecuación', 'fa-link', 'tra']
    };
    function esc(t) { return String(t == null ? '' : t).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function fecha(f) {
        var d = new Date(f); if (isNaN(d)) return esc(f);
        var p = function (n) { return (n < 10 ? '0' : '') + n; };
        return p(d.getDate()) + '/' + p(d.getMonth() + 1) + '/' + d.getFullYear() + ' ' + p(d.getHours()) + ':' + p(d.getMinutes());
    }
    function estilos() {
        if (document.getElementById('hist-css')) return;
        var st = document.createElement('style'); st.id = 'hist-css';
        st.textContent = '.hist-card{background:#fff;border-radius:.75rem;box-shadow:0 1px 3px rgba(0,0,0,.08);padding:1rem 1.25rem;margin-top:1rem}' +
            '.hist-t{display:flex;align-items:center;gap:.5rem;font-weight:700;color:#344767;font-size:.95rem;cursor:pointer;user-select:none}' +
            '.hist-t small{font-weight:400;color:#8392ab}.hist-t .fa-chevron-down{margin-left:auto;transition:transform .2s}.hist-card.cerrado .fa-chevron-down{transform:rotate(-90deg)}' +
            '.hist-card.cerrado .hist-l{display:none}.hist-l{list-style:none;margin:.75rem 0 0;padding:0}' +
            '.hist-l li{display:grid;grid-template-columns:130px 26px 1fr;gap:.5rem;align-items:start;padding:.45rem 0;border-top:1px solid #f0f2f5;font-size:.8rem}' +
            '.hist-f{color:#67748e;font-variant-numeric:tabular-nums}.hist-i{width:22px;height:22px;border-radius:50%;display:flex;align-items:center;justify-content:center;font-size:.65rem;color:#fff;background:#8392ab}' +
            '.hist-i.ok{background:#2dce89}.hist-i.tra{background:#b38e5d}.hist-i.mal{background:#9f2241}.hist-u{font-weight:700;color:#344767}.hist-d{color:#67748e;display:block;word-break:break-word}' +
            '.hist-vacio{color:#8392ab;font-size:.8rem;margin:.75rem 0 0}';
        document.head.appendChild(st);
    }
    var ultimo = null;
    /** Pinta el historial. Si es el mismo documento que ya está en pantalla no lo vuelve a pedir (salvo forzar). */
    function pintar(contenedor, entidad, id, forzar) {
        var c = typeof contenedor === 'string' ? document.getElementById(contenedor) : contenedor;
        if (!c) return;
        var k = entidad + ':' + (id || 0);
        if (!forzar && c.getAttribute('data-k') === k) return;
        c.setAttribute('data-k', k);
        ultimo = { c: c, entidad: entidad, id: id };
        if (!id) { c.style.display = 'none'; c.innerHTML = ''; return; }
        estilos();
        c.style.display = '';
        var cerrado = c.getAttribute('data-cerrado') === '1';
        c.innerHTML = '<div class="hist-card' + (cerrado ? ' cerrado' : '') + '"><div class="hist-t"><i class="fa-solid fa-clock-rotate-left"></i>Historial de movimientos <small>cargando…</small><i class="fa-solid fa-chevron-down"></i></div></div>';
        fetch('api/historial/' + encodeURIComponent(entidad) + '/' + id, { credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
            .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); })
            .then(function (l) {
                var lista = l.map(function (x) {
                    var a = ACCIONES[x.Accion] || [x.Accion, 'fa-circle', 'sec'];
                    return '<li><span class="hist-f">' + fecha(x.Fecha) + '</span><span class="hist-i ' + a[2] + '"><i class="fa-solid ' + a[1] + '"></i></span>' +
                        '<span><span class="hist-u">' + esc(x.Usuario) + '</span> · ' + esc(a[0]) + '<span class="hist-d">' + esc(x.Detalle) + (x.Ip ? ' · IP ' + esc(x.Ip) : '') + '</span></span></li>';
                }).join('');
                c.querySelector('small').textContent = l.length ? l.length + ' movimiento(s), del más reciente al más antiguo' : '';
                c.querySelector('.hist-card').insertAdjacentHTML('beforeend', l.length ? '<ul class="hist-l">' + lista + '</ul>' :
                    '<p class="hist-vacio hist-l">Sin movimientos registrados (los anteriores a esta versión no quedaron ligados al documento).</p>');
            })
            .catch(function () { c.querySelector('small').textContent = 'no se pudo cargar'; });
        c.querySelector('.hist-t').onclick = function () {
            var k = c.querySelector('.hist-card'); k.classList.toggle('cerrado'); c.setAttribute('data-cerrado', k.classList.contains('cerrado') ? '1' : '0');
        };
    }
    /** Vuelve a pedir el historial en pantalla (después de guardar, tramitar, registrar, cancelar...). */
    function refrescar() { if (ultimo && ultimo.id) pintar(ultimo.c, ultimo.entidad, ultimo.id, true); }
    w.Historial = { pintar: pintar, refrescar: refrescar };
})(window);
