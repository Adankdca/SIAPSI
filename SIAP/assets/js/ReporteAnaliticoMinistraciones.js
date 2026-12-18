/* =====================================================================================
   SIAP · Reporte: Analítico de ministraciones y claves
   Por clave, mes, oficio y adecuación: lo ministrado con cada orden de ministración y lo que el oficio
   puso en el mes y falta ministrar (orden en blanco). Tabla dinámica (TablaDinamica.js):
   campos activables y ordenables, filtros tipo Excel, subtotales; exporta a Excel y PDF.
   ===================================================================================== */
(function () {
    'use strict';
    var GUINDA = '#9F2241', CLAVE_ESTADO = 'siap.reporte.analiticoMinistraciones.v2';
    var mx = new Intl.NumberFormat('es-MX', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    var td = null, datos = [];
    function $id(id) { return document.getElementById(id); }
    function alerta(tipo, titulo, html) { return Swal.fire({ type: tipo, title: titulo, html: html || '', confirmButtonColor: GUINDA }); }
    function esperando(t) { Swal.fire({ title: t, allowOutsideClick: false, showConfirmButton: false }); Swal.showLoading(); }
    function api(metodo, ruta, cuerpo, binario) {
        var op = { method: metodo, credentials: 'same-origin', headers: {} };
        if (cuerpo !== undefined) { op.headers['Content-Type'] = 'application/json'; op.body = JSON.stringify(cuerpo); }
        return fetch(ruta, op).then(function (r) {
            if (r.ok && binario) return r.blob();
            return r.text().then(function (t) {
                var d = null; try { d = t ? JSON.parse(t) : null; } catch (e) { d = t; }
                if (!r.ok) { var e = new Error(d && (d.mensaje || d.ExceptionMessage || d.Message) || 'Error ' + r.status); e.status = r.status; throw e; }
                return d;
            });
        });
    }
    function guardarEstado() { try { localStorage.setItem(CLAVE_ESTADO, JSON.stringify(td.estado())); } catch (e) { } }
    function leerEstado() { try { return JSON.parse(localStorage.getItem(CLAVE_ESTADO) || 'null'); } catch (e) { return null; } }

    var CAMPOS = [
        { k: 'Enlace', t: 'Enlace (proceso OM)' },
        { k: 'Fondo', t: 'Programa fondo' },
        { k: 'MesNombre', t: 'Mes', ordenK: 'Mes' },
        { k: 'Oficio', t: 'Oficio de autorización' },
        { k: 'Orden', t: 'Orden de ministración' },
        { k: 'Adecuacion', t: 'Adecuación' },
        { k: 'Tipo', t: 'Tipo (MM/MD/MV)' },
        { k: 'FuenteTipo', t: 'Origen del recurso' },
        { k: 'Clave', t: 'Clave presupuestal' }
    ];
    var VALORES = [
        { k: 'Ministrado', t: 'Ministrado', tip: 'Con órdenes de ministración registradas (sin lo cancelado)' },
        { k: 'PorMinistrar', t: 'Por ministrar', tip: 'Lo que el oficio puso en el mes y todavía no llega (orden en blanco)' },
        { k: 'Calendarizado', t: 'Calendarizado', tip: 'Ministrado + por ministrar' }
    ];
    // Como el analítico original: subtotales por fondo y por mes (no por oficio)
    var PREDETERMINADO = { activos: ['Enlace', 'Fondo', 'MesNombre', 'Oficio', 'Orden', 'Adecuacion'], valOn: ['Ministrado', 'PorMinistrar', 'Calendarizado'], filtros: {}, subtotales: true, sinSubtotal: { Oficio: true, Enlace: true, Orden: true } };

    function subtitulo() {
        var f = td.textoFiltros();
        return 'Ejercicio ' + $id('fEjercicio').value + (f ? '  ·  Filtros: ' + f : '  ·  Sin filtros');
    }

    function alCambiar(t) {
        var filas = t.filtradas();
        var sum = function (k) { return filas.reduce(function (a, f) { return a + (Number(f[k]) || 0); }, 0); };
        var ordenes = {}; filas.forEach(function (f) { if (f.Orden) ordenes[f.Orden] = 1; });
        var claves = {}; filas.forEach(function (f) { claves[f.Clave] = 1; });
        $id('kMin').textContent = '$' + mx.format(sum('Ministrado'));
        $id('kPor').textContent = '$' + mx.format(sum('PorMinistrar'));
        $id('kCal').textContent = '$' + mx.format(sum('Calendarizado'));
        $id('kOrd').textContent = Object.keys(ordenes).length + ' órdenes · ' + Object.keys(claves).length + ' claves';
        $id('lblFiltros').textContent = td.textoFiltros() || 'Sin filtros';
        guardarEstado();
    }

    function cargar() {
        $id('tabla').innerHTML = '<tbody><tr><td class="vacio">Cargando el analítico…</td></tr></tbody>';
        return api('GET', 'api/reportes/analitico-ministraciones?ejercicio=' + $id('fEjercicio').value).then(function (d) {
            datos = (d || []).map(function (f) { if (!f.Orden) f.Orden = null; return f; });
            td.datos(datos);
            $id('corte').textContent = 'Corte: ' + new Date().toLocaleString('es-MX') + ' · ' + datos.length + ' renglones de origen';
        }).catch(function (e) { $id('tabla').innerHTML = '<tbody><tr><td class="vacio text-danger">' + (e.message || e) + '</td></tr></tbody>'; });
    }

    function excel() {
        var t = td.tabla('Analítico de ministraciones y claves', subtitulo(), 'Analítico');
        esperando('Generando Excel…');
        api('POST', 'api/reportes/excel', t, true).then(function (b) {
            var a = document.createElement('a'); a.href = URL.createObjectURL(b);
            a.download = 'Analitico_Ministraciones_' + $id('fEjercicio').value + '.xlsx'; document.body.appendChild(a); a.click(); a.remove();
            Swal.close();
        }).catch(function (e) { alerta('error', 'No se generó el Excel', e.message); });
    }

    function pdf() {
        var t = td.tabla('Analítico de ministraciones y claves', subtitulo(), 'Analítico');
        TablaDinamica.pdf(t, 'Analitico_Ministraciones_' + $id('fEjercicio').value + '.pdf', sessionStorage.getItem('name') || '');
    }

    function iniciar() {
        td = new TablaDinamica({ panel: $id('panel'), tabla: $id('tabla'), campos: CAMPOS, valores: VALORES,
            activos: PREDETERMINADO.activos, valoresActivos: PREDETERMINADO.valOn, sinSubtotal: PREDETERMINADO.sinSubtotal, alCambiar: alCambiar });
        td.ponerEstado(leerEstado());
        $id('btnExcel').onclick = excel;
        $id('btnPdf').onclick = pdf;
        $id('btnActualizar').onclick = cargar;
        $id('btnRestablecer').onclick = function () { td.ponerEstado(JSON.parse(JSON.stringify(PREDETERMINADO))); td.colapsados = {}; td.pintar(); };
        $id('fEjercicio').onchange = cargar;
        api('GET', 'api/presupuesto/ejercicios').then(function (l) {
            var anios = (l || []).map(function (x) { return x.Anio; }), hoy = new Date().getFullYear();
            if (anios.indexOf(hoy) < 0) anios.unshift(hoy);
            anios.sort(function (a, b) { return b - a; });
            $id('fEjercicio').innerHTML = anios.map(function (x) { return '<option' + (x === hoy ? ' selected' : '') + '>' + x + '</option>'; }).join('');
        }).catch(function () { $id('fEjercicio').innerHTML = '<option>' + new Date().getFullYear() + '</option>'; }).then(cargar);
    }
    document.addEventListener('DOMContentLoaded', iniciar);
})();
