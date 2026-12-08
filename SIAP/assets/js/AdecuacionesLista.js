/* =====================================================================================
   SIAP · Lista de adecuaciones, agrupada por oficio de autorización
   Filtros por ejercicio, estatus, tipo, fechas y texto. Por adecuación: Ver PDF, Afectaciones,
   Editar o Ver (captura), Enviar a trámite, Registrar y Cancelar. Por oficio: Ver carátula y Editar
   (número, fecha, observaciones y carátula escaneada).
   ===================================================================================== */
(function () {
    'use strict';
    var API = 'api/adecuaciones/motor/';
    var mx = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' });
    var datos = [], tTexto = null;

    function $id(id) { return document.getElementById(id); }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function dinero(v) { return mx.format(Number(v) || 0); }
    function fecha(f) { if (!f || String(f).substring(0, 4) === '0001') return ''; var p = String(f).substring(0, 10).split('-'); return p[2] + '/' + p[1] + '/' + p[0]; }
    function alerta(tipo, titulo, html) { return Swal.fire({ type: tipo, title: titulo, html: html || '', confirmButtonColor: '#9F2241' }); }
    function confirmar(titulo, html, boton) {
        return Swal.fire({ type: 'question', title: titulo, html: html, showCancelButton: true, confirmButtonText: boton || 'Sí', cancelButtonText: 'Cancelar', confirmButtonColor: '#235B4E' })
            .then(function (r) { return !!r.value; });
    }
    function esperando(t) { Swal.fire({ title: t, allowOutsideClick: false, showConfirmButton: false }); Swal.showLoading(); }
    function api(metodo, ruta, cuerpo) {
        var op = { method: metodo, credentials: 'same-origin', headers: {} };
        if (cuerpo instanceof FormData) op.body = cuerpo;
        else if (cuerpo !== undefined) { op.headers['Content-Type'] = 'application/json'; op.body = JSON.stringify(cuerpo); }
        return fetch(ruta, op).then(function (r) {
            return r.text().then(function (t) {
                var d = null; try { d = t ? JSON.parse(t) : null; } catch (e) { d = t; }
                if (!r.ok) { var e = new Error(d && (d.mensaje || d.Message) || (typeof d === 'string' ? d : 'Error ' + r.status)); e.status = r.status; e.datos = d; throw e; }
                return d;
            });
        });
    }
    function listaErrores(e) {
        var v = e.datos && e.datos.validacion;
        if (!v || !v.Errores) return esc(e.message);
        return esc(e.message) + '<ul class="text-start text-sm mt-2">' + v.Errores.map(function (x) { return '<li>' + (x.Secuencia ? 'Mov. ' + x.Secuencia + ': ' : '') + esc(x.Mensaje) + '</li>'; }).join('') + '</ul>';
    }

    // ------------------------------------------------------------------ carga
    function cargarEjercicios() {
        return api('GET', 'api/presupuesto/ejercicios').then(function (l) {
            var hoy = new Date().getFullYear();
            var anios = (l || []).filter(function (e) { return e.TieneEstructura; }).map(function (e) { return e.Anio; });
            if (!anios.length) anios.push(hoy);
            anios.sort(function (x, y) { return y - x; });
            $id('fEjercicio').innerHTML = anios.map(function (x) { return '<option' + (x === hoy ? ' selected' : '') + '>' + x + '</option>'; }).join('');
        }).catch(function () { $id('fEjercicio').innerHTML = '<option>' + new Date().getFullYear() + '</option>'; });
    }

    // Parámetros de los filtros de la pantalla (los usa la lista y el reporte de Excel)
    function consulta() {
        return 'ejercicio=' + $id('fEjercicio').value +
            ($id('fEstatus').value ? '&estatus=' + $id('fEstatus').value : '') +
            ($id('fTipo').value ? '&tipo=' + $id('fTipo').value : '') +
            ($id('fDesde').value ? '&desde=' + $id('fDesde').value : '') +
            ($id('fHasta').value ? '&hasta=' + $id('fHasta').value : '') +
            ($id('fTexto').value.trim() ? '&texto=' + encodeURIComponent($id('fTexto').value.trim()) : '');
    }

    function cargar() {
        return api('GET', API + 'lista?' + consulta()).then(function (l) { datos = l || []; pintar(); })
            .catch(function (e) { $id('lista').innerHTML = '<div class="vacio text-danger">' + esc(e.message) + '</div>'; });
    }

    // ------------------------------------------------------------------ reporte en Excel
    // Mismas columnas que el control del área: ADECUACION, OFICIO DE AUTORIZACION, FECHA DE OFICIO,
    // Fecha adecuación, Mes, Tipo, Tipo (nombre), Total (+ estatus, movimientos y concepto al final).
    function textoFiltros() {
        var p = [], sel = function (id) { var s = $id(id); return s.options[s.selectedIndex].text; };
        if ($id('fEstatus').value) p.push('estatus ' + sel('fEstatus'));
        if ($id('fTipo').value) p.push('tipo ' + sel('fTipo'));
        if ($id('fDesde').value) p.push('desde ' + $id('fDesde').value.split('-').reverse().join('/'));
        if ($id('fHasta').value) p.push('hasta ' + $id('fHasta').value.split('-').reverse().join('/'));
        if ($id('fTexto').value.trim()) p.push('buscar "' + $id('fTexto').value.trim() + '"');
        return p.join(', ');
    }

    function exportarExcel() {
        esperando('Generando el reporte…');
        fetch(API + 'lista/excel?' + consulta() + '&filtros=' + encodeURIComponent(textoFiltros()), { credentials: 'same-origin' })
            .then(function (r) {
                if (r.ok) return r.blob();
                return r.text().then(function (t) {
                    var d = null; try { d = JSON.parse(t); } catch (e) { d = t; }
                    throw new Error(r.status === 401 ? 'La sesión expiró. Vuelva a iniciar sesión.' : (d && (d.mensaje || d.ExceptionMessage || d.Message)) || 'Error ' + r.status);
                });
            })
            .then(function (blob) {
                var url = URL.createObjectURL(blob), a = document.createElement('a'), d = new Date();
                function p2(x) { return (x < 10 ? '0' : '') + x; }
                a.href = url; a.download = 'Adecuaciones_' + $id('fEjercicio').value + '_' + d.getFullYear() + p2(d.getMonth() + 1) + p2(d.getDate()) + '_' + p2(d.getHours()) + p2(d.getMinutes()) + '.xlsx';
                document.body.appendChild(a); a.click(); a.remove();
                setTimeout(function () { URL.revokeObjectURL(url); }, 4000);
                Swal.close();
            })
            .catch(function (e) { alerta('error', 'No se pudo generar el reporte', esc(e.message)); });
    }

    // ------------------------------------------------------------------ pintar
    function pintar() {
        // Indicadores
        var por = [0, 0, 0, 0, 0], monto = [0, 0, 0, 0, 0];
        datos.forEach(function (a) { por[a.EstatusId]++; monto[a.EstatusId] += a.Total; });
        var nombres = ['', 'En formulación', 'En trámite', 'Registradas', 'Canceladas'];
        $id('kpis').innerHTML = [1, 2, 3, 4].map(function (e) {
            return '<div class="col-6 col-md-3"><div class="kpi"><b>' + nombres[e] + '</b><span>' + por[e] + '</span> <small>' + dinero(monto[e]) + '</small></div></div>';
        }).join('');

        if (!datos.length) { $id('lista').innerHTML = '<div class="vacio">No hay adecuaciones con esos filtros.</div>'; return; }

        // Grupos por oficio (los sin oficio al final); dentro, por fecha de la adecuación
        var grupos = {}, orden = [];
        datos.forEach(function (a) {
            var k = a.OficioId ? 'o' + a.OficioId : (a.NumOficio ? 'n' + a.NumOficio : 'sin');
            if (!grupos[k]) { grupos[k] = { clave: k, oficioId: a.OficioId, num: a.NumOficio, fecha: a.FechaOficio, caratula: a.OficioTieneCaratula, filas: [] }; orden.push(k); }
            grupos[k].filas.push(a);
        });
        orden.sort(function (x, y) {
            if (x === 'sin') return 1; if (y === 'sin') return -1;
            var fx = grupos[x].fecha || grupos[x].filas[0].Fecha, fy = grupos[y].fecha || grupos[y].filas[0].Fecha;
            return fx < fy ? 1 : fx > fy ? -1 : 0;
        });
        $id('lista').innerHTML = orden.map(function (k) {
            var g = grupos[k];
            g.filas.sort(function (x, y) { return x.Fecha < y.Fecha ? -1 : x.Fecha > y.Fecha ? 1 : String(x.NumSolicitud).localeCompare(String(y.NumSolicitud)); });
            var vivas = g.filas.filter(function (a) { return a.EstatusId !== 4; });
            var total = vivas.reduce(function (s, a) { return s + a.Total; }, 0);
            var cab = k === 'sin'
                ? '<span class="ofi">Sin oficio de autorización</span><span class="text-xs text-muted">Se asigna desde la captura de cada adecuación.</span>'
                : '<span class="ofi">' + esc(g.num) + '</span>' + (g.fecha ? '<span class="text-xs text-muted">' + fecha(g.fecha) + '</span>' : '') +
                  (g.oficioId ? '<span class="ms-1">' + (g.caratula ? '<a class="btn btn-sm btn-outline-secondary mb-0 py-0 px-2" style="font-size:.68rem;" target="_blank" href="' + API + 'oficios/' + g.oficioId + '/caratula">Ver oficio</a> ' : '') +
                  '<button type="button" class="btn btn-sm btn-outline-primary mb-0 py-0 px-2" style="font-size:.68rem;" data-ofi="' + g.oficioId + '">' + (g.caratula ? 'Editar oficio' : 'Editar / subir carátula') + '</button></span>' : '');
            return '<div class="grupo' + (k === 'sin' ? ' sin' : '') + '"><div class="grupo-cab">' + cab +
                '<span class="ms-auto text-xs"><b>' + vivas.length + '</b> adecuación(es) · <b>' + dinero(total) + '</b></span></div>' +
                '<div class="table-responsive"><table class="lista"><thead><tr><th>Solicitud</th><th>Tipo</th><th>Fecha</th><th class="text-end">Monto</th><th>Estatus</th><th>Concepto</th><th style="width:330px;">Acciones</th></tr></thead><tbody>' +
                g.filas.map(fila).join('') + '</tbody></table></div></div>';
        }).join('');
    }

    function fila(a) {
        var acc = [];
        if (a.TienePdf) acc.push('<a class="btn btn-outline-secondary" target="_blank" href="' + API + a.Id + '/pdf" title="PDF de la adecuación">Ver PDF</a>');
        acc.push('<a class="btn btn-outline-primary" href="DetalleAdecuacion.aspx?id=' + a.Id + '">Afectaciones</a>');
        acc.push('<a class="btn btn-outline-dark" href="CapturaAdecuacion.aspx?id=' + a.Id + '">' + (a.EstatusId === 1 ? 'Editar' : 'Ver') + '</a>');
        if (!a.OficioId) acc.push('<button type="button" class="btn btn-outline-primary" data-acc="oficio" data-id="' + a.Id + '">Asignar oficio</button>');
        if (a.EstatusId === 1) acc.push('<button type="button" class="btn text-white" style="background:#BC955C;" data-acc="tramite" data-id="' + a.Id + '">Trámite</button>');
        if (a.EstatusId === 1 || a.EstatusId === 2) acc.push('<button type="button" class="btn text-white" style="background:#235B4E;" data-acc="registrar" data-id="' + a.Id + '">Registrar</button>');
        if (a.EstatusId === 1 || a.EstatusId === 2) acc.push('<button type="button" class="btn btn-outline-danger" data-acc="cancelar" data-id="' + a.Id + '">Cancelar</button>');
        return '<tr><td><a class="mono" href="CapturaAdecuacion.aspx?id=' + a.Id + '">' + esc(a.NumSolicitud || '(sin solicitud)') + '</a>' +
            (a.Origen === 'PDF' ? ' <span class="text-xs text-muted" title="Importada del PDF de SIAHE">PDF</span>' : '') + '</td>' +
            '<td><span class="chip tipo">' + esc(a.TipoClave) + '</span> ' + esc(a.TipoNombre) + '</td>' +
            '<td>' + fecha(a.Fecha) + '</td><td class="text-end"><b>' + dinero(a.Total) + '</b></td>' +
            '<td><span class="chip e' + a.EstatusId + '">' + esc(a.Estatus) + '</span>' + (a.EstatusId === 1 && !a.Movimientos ? '<div class="text-xs text-muted">sin movimientos</div>' : '') + '</td>' +
            '<td class="text-xs" style="max-width:320px;">' + esc((a.Concepto || '').substring(0, 120)) + (a.Concepto && a.Concepto.length > 120 ? '…' : '') + '</td>' +
            '<td class="acc">' + acc.join('') + '</td></tr>';
    }

    // ------------------------------------------------------------------ acciones
    function accion(tipo, id) {
        var a = datos.filter(function (x) { return x.Id === id; })[0];
        if (tipo === 'oficio') {
            Swal.fire({
                title: 'Oficio de autorización de ' + esc(a.NumSolicitud),
                html: '<input id="swOfi" class="swal2-input" placeholder="SF/SUBE/0000/2026" style="font-family:Consolas,monospace;" />' +
                      '<label class="text-xs" style="display:block;text-align:left;margin:0 1.6em;">Fecha del oficio</label><input id="swFec" type="date" class="swal2-input" />' +
                      '<div class="text-xs text-muted">Si el oficio no existe, se da de alta. No cambia ningún importe.</div>',
                showCancelButton: true, confirmButtonText: 'Guardar', cancelButtonText: 'Cancelar', confirmButtonColor: '#235B4E',
                preConfirm: function () {
                    var n = document.getElementById('swOfi').value.trim();
                    if (!n) { Swal.showValidationMessage('Capture el número de oficio'); return false; }
                    return { NumOficio: n, FechaOficio: document.getElementById('swFec').value || null };
                }
            }).then(function (r) {
                if (!r.value) return;
                api('POST', API + id + '/oficio', r.value).then(cargar).catch(function (e) { alerta('error', 'No se guardó el oficio', esc(e.message)); });
            });
            return;
        }
        if (tipo === 'cancelar') {
            Swal.fire({
                type: 'warning', title: '¿Cancelar ' + esc(a.NumSolicitud) + '?', input: 'text', inputPlaceholder: 'Motivo de la cancelación',
                html: a.EstatusId === 2 ? 'Lo que se apartó se devuelve a las claves.' : '', showCancelButton: true,
                confirmButtonText: 'Cancelar adecuación', cancelButtonText: 'Regresar', confirmButtonColor: '#9F2241',
                inputValidator: function (v) { return !v || !v.trim() ? 'Capture el motivo' : null; }
            }).then(function (r) {
                if (!r.value) return;
                esperando('Cancelando…');
                api('POST', API + 'cancelar', { Id: id, Motivo: r.value.trim() }).then(function () { Swal.close(); return cargar(); })
                    .catch(function (e) { Swal.close(); alerta('error', 'No se pudo cancelar', esc(e.message)); });
            });
            return;
        }
        var txt = tipo === 'tramite'
            ? ['¿Enviar a trámite ' + esc(a.NumSolicitud) + '?', 'Lo que cede cada clave se aparta desde ahora; lo que recibe se aplica al registrar.', 'Enviar a trámite']
            : ['¿Registrar ' + esc(a.NumSolicitud) + '?', 'Se aplican todos los movimientos. <b>Una registrada ya no se cancela</b>: se revierte con otra adecuación.', 'Registrar'];
        confirmar(txt[0], txt[1], txt[2]).then(function (ok) {
            if (!ok) return;
            esperando(tipo === 'tramite' ? 'Enviando a trámite…' : 'Registrando…');
            api('POST', API + id + '/' + tipo).then(function (r) {
                Swal.close();
                alerta('success', r.Estatus, esc(a.NumSolicitud) + ' quedó <b>' + esc(r.Estatus) + '</b>.' + (r.ClavesNuevas && r.ClavesNuevas.length ? '<br/>Claves nuevas: <b>' + r.ClavesNuevas.length + '</b>' : ''));
                return cargar();
            }).catch(function (e) { Swal.close(); alerta('error', 'No se pudo completar', listaErrores(e)); });
        });
    }

    // ------------------------------------------------------------------ oficio
    function abrirOficio(id) {
        api('GET', API + 'oficios/' + id).then(function (o) {
            $id('ofId').value = o.Id; $id('ofNum').value = o.NumOficio || ''; $id('ofFecha').value = o.Fecha ? String(o.Fecha).substring(0, 10) : '';
            $id('ofObs').value = o.Observaciones || ''; $id('ofArchivo').value = '';
            $id('ofTitulo').textContent = 'Oficio de autorización ' + (o.NumOficio || '');
            var ver = $id('ofVer'); ver.style.display = o.ArchivoCaratula ? '' : 'none'; ver.href = API + 'oficios/' + o.Id + '/caratula';
            $id('ofResumen').innerHTML = '<b>' + o.Adecuaciones + '</b> adecuación(es) por <b>' + dinero(o.MontoAdecuaciones) + '</b>.';
            bootstrap.Modal.getOrCreateInstance($id('modalOficio')).show();
        }).catch(function (e) { alerta('error', 'No se pudo abrir el oficio', esc(e.message)); });
    }

    function guardarOficio() {
        var o = { Id: parseInt($id('ofId').value, 10), Ejercicio: parseInt($id('fEjercicio').value, 10), NumOficio: $id('ofNum').value.trim(), Fecha: $id('ofFecha').value || null, Observaciones: $id('ofObs').value.trim() };
        if (!o.NumOficio) { alerta('warning', 'Capture el número de oficio'); return; }
        esperando('Guardando el oficio…');
        api('POST', API + 'oficios', o).then(function () {
            var f = $id('ofArchivo').files[0];
            if (!f) return null;
            var fd = new FormData(); fd.append('archivo', f, f.name);
            return api('POST', API + 'oficios/' + o.Id + '/caratula', fd);
        }).then(function () {
            Swal.close();
            bootstrap.Modal.getOrCreateInstance($id('modalOficio')).hide();
            return cargar();
        }).catch(function (e) { Swal.close(); alerta('error', 'No se guardó el oficio', esc(e.message)); });
    }

    // ------------------------------------------------------------------ inicio
    document.addEventListener('DOMContentLoaded', function () {
        $id('lista').addEventListener('click', function (e) {
            var b = e.target.closest('[data-acc]');
            if (b) { accion(b.dataset.acc, parseInt(b.dataset.id, 10)); return; }
            var o = e.target.closest('[data-ofi]');
            if (o) abrirOficio(parseInt(o.dataset.ofi, 10));
        });
        ['fEjercicio', 'fEstatus', 'fTipo', 'fDesde', 'fHasta'].forEach(function (k) { $id(k).addEventListener('change', cargar); });
        $id('fTexto').addEventListener('input', function () { clearTimeout(tTexto); tTexto = setTimeout(cargar, 400); });
        $id('btnGuardarOficio').addEventListener('click', guardarOficio);
        $id('btnExcel').addEventListener('click', exportarExcel);
        cargarEjercicios().then(cargar);
    });
})();
