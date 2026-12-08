/* =====================================================================================
   SIAP · Importar adecuaciones desde el PDF de SIAHE
   1. Se elige el oficio (o ninguno). 2. Se suben uno o varios PDF y se leen en el servidor.
   3. Se revisan y corrigen: cada cambio se vuelve a validar con api/adecuaciones/motor/validar-lote,
      que simula todas en orden de fecha. 4. Se importan en ese orden, cada una en trámite o registrada.
   ===================================================================================== */
(function () {
    'use strict';
    var API = 'api/adecuaciones/motor/';
    var MESES = ['Por liberar', 'Ene', 'Feb', 'Mar', 'Abr', 'May', 'Jun', 'Jul', 'Ago', 'Sep', 'Oct', 'Nov', 'Dic'];
    var MESES_LARGO = ['por liberar', 'enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre'];
    var TIPOS = { ET: 'Traspaso', EA: 'Ampliación', ER: 'Reducción', EL: 'Liberación', EC: 'Recalendarización', RT: 'Retención' };
    var OPERACIONES = { 1: 'Incremento', 2: 'Decremento', 3: 'Ampliación', 4: 'Reducción', 5: 'Liberación', 6: 'Retención', 7: 'Recalendarización' };
    var mx = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' });

    var items = [];          // { uid, archivo, token, tipoTexto, avisosLectura, error, a, val, orden, importada, resultado }
    var claves = {};         // información por clave (existe, contraparte, disponible, obra de BDSICOFIN)
    var saldoAcumulado = true;   // regla de saldo del servidor: lo no ministrado de meses anteriores cuenta
    var oficios = [];
    var relacion = {};       // solicitud -> { oficio, fecha } pegada desde Excel
    var temporizador = null, validando = 0, importando = false, uidSig = 1;

    // ------------------------------------------------------------------ utilidades
    function $id(id) { return document.getElementById(id); }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function dinero(v) { return mx.format(Number(v) || 0); }
    function num(v) { var n = parseFloat(String(v).replace(/[$,\s]/g, '')); return isNaN(n) ? 0 : Math.round(n * 100) / 100; }
    function ejercicio() { return parseInt($id('selEjercicio').value, 10) || new Date().getFullYear(); }
    function fechaInput(f) { return f && f.substring(0, 4) !== '0001' ? f.substring(0, 10) : ''; }
    function alerta(tipo, titulo, html) { return Swal.fire({ type: tipo, title: titulo, html: html || '', confirmButtonColor: '#9F2241' }); }
    function confirmar(titulo, html, boton) {
        return Swal.fire({ type: 'question', title: titulo, html: html, showCancelButton: true, confirmButtonText: boton || 'Sí', cancelButtonText: 'Cancelar', confirmButtonColor: '#235B4E' })
            .then(function (r) { return !!r.value; });
    }
    function esperando(titulo) { Swal.fire({ title: titulo, allowOutsideClick: false, showConfirmButton: false }); Swal.showLoading(); }

    function api(metodo, ruta, cuerpo) {
        var opciones = { method: metodo, credentials: 'same-origin', headers: {} };
        if (cuerpo instanceof FormData) opciones.body = cuerpo;
        else if (cuerpo !== undefined) { opciones.headers['Content-Type'] = 'application/json'; opciones.body = JSON.stringify(cuerpo); }
        return fetch(ruta, opciones).then(function (r) {
            return r.text().then(function (t) {
                var d = null; try { d = t ? JSON.parse(t) : null; } catch (e) { d = t; }
                if (!r.ok) {
                    var msg = d && (d.mensaje || d.Message || d.ExceptionMessage) || (typeof d === 'string' ? d : 'Error ' + r.status);
                    var err = new Error(msg); err.status = r.status; err.datos = d; throw err;
                }
                return d;
            });
        });
    }

    /** Papel del movimiento, igual que AdecuacionCalculo.PapelDe en el servidor. */
    function papel(tipo, to, clave) {
        var p = null;
        switch (tipo) {
            case 'ET': case 'EC': p = to === 2 ? 'CEDE' : to === 1 ? 'RECIBE' : null; break;
            case 'EA': p = to === 3 ? 'RECIBE' : to === 4 ? 'CONTRAPARTE' : null; break;
            case 'ER': p = to === 4 ? 'CEDE' : to === 3 ? 'CONTRAPARTE' : null; break;
            case 'EL': p = to === 5 ? 'LIBERA' : null; break;
        }
        return p;
    }
    function sumaCalendario(m) {
        return (m.Calendario || []).reduce(function (s, l) { return s + (l.MesDe === 0 ? l.ImporteMes : l.ImporteMes * (l.MesAl - l.MesDe + 1)); }, 0);
    }

    // ------------------------------------------------------------------ ejercicio y oficios
    function cargarEjercicios() {
        return api('GET', 'api/presupuesto/ejercicios').then(function (lista) {
            var sel = $id('selEjercicio'), hoy = new Date().getFullYear();
            var anios = (lista || []).filter(function (e) { return e.TieneEstructura; }).map(function (e) { return e.Anio; });
            if (anios.indexOf(hoy) < 0 && anios.length === 0) anios.push(hoy);
            anios.sort(function (a, b) { return b - a; });
            sel.innerHTML = anios.map(function (a) { return '<option value="' + a + '"' + (a === hoy ? ' selected' : '') + '>' + a + '</option>'; }).join('');
        }).catch(function () {
            var a = new Date().getFullYear();
            $id('selEjercicio').innerHTML = '<option value="' + a + '">' + a + '</option>';
        });
    }

    function cargarOficios(seleccionar) {
        return api('GET', API + 'oficios?ejercicio=' + ejercicio()).then(function (lista) {
            oficios = lista || [];
            var sel = $id('selOficio'), actual = seleccionar || sel.value;
            sel.innerHTML = '<option value="">— Sin oficio por ahora —</option>' + oficios.map(function (o) {
                return '<option value="' + o.Id + '">' + esc(o.NumOficio) + (o.Fecha ? ' · ' + o.Fecha.substring(0, 10).split('-').reverse().join('/') : '') + (o.Asunto ? ' · ' + esc(o.Asunto.substring(0, 50)) : '') + '</option>';
            }).join('');
            if (actual) sel.value = String(actual);
            pintarOficio();
        }).catch(function (e) { alerta('error', 'No se pudieron cargar los oficios', esc(e.message)); });
    }

    function pintarOficio() {
        var id = parseInt($id('selOficio').value, 10), lbl = $id('lblOficio');
        var o = oficios.filter(function (x) { return x.Id === id; })[0];
        if (!o) { lbl.innerHTML = 'Si todavía no llega el oficio de Hacienda, se puede dejar sin oficio y asignarlo después.'; return; }
        var porImportar = items.filter(function (i) { return i.a && !i.importada && (!i.a.NumOficio || i.a.NumOficio === o.NumOficio); }).reduce(function (s, i) { return s + num(i.a.Total); }, 0);
        var suma = o.MontoAdecuaciones + porImportar;
        var txt = 'Ya tiene <b>' + o.Adecuaciones + '</b> adecuación(es) por <b>' + dinero(o.MontoAdecuaciones) + '</b>';
        if (porImportar > 0) txt += '; con esta carga: <b>' + dinero(suma) + '</b>';
        if (false && o.MontoAutorizado) {
            var dif = Math.round((o.MontoAutorizado - suma) * 100) / 100;
            txt += ' de <b>' + dinero(o.MontoAutorizado) + '</b> autorizados' +
                (dif === 0 ? ' <span class="estado ok">cuadra</span>' : dif > 0 ? ' <span class="estado mal">faltan ' + dinero(dif) + '</span>' : ' <span class="estado mal">sobran ' + dinero(-dif) + '</span>');
        }
        lbl.innerHTML = txt + '.';
    }

    function nuevoOficio() {
        ['ofNum', 'ofFecha', 'ofObs', 'ofArchivo'].forEach(function (k) { $id(k).value = ''; });
        bootstrap.Modal.getOrCreateInstance($id('modalOficio')).show();
        setTimeout(function () { $id('ofNum').focus(); }, 300);
    }

    function guardarOficio() {
        var o = {
            Id: 0, Ejercicio: ejercicio(), NumOficio: $id('ofNum').value.trim(), Fecha: $id('ofFecha').value || null,
            Observaciones: $id('ofObs').value.trim()
        };
        if (!o.NumOficio) { alerta('warning', 'Capture el número de oficio'); return; }
        api('POST', API + 'oficios', o).then(function (r) {
            var f = $id('ofArchivo').files[0];
            var sube = f ? (function () { var fd = new FormData(); fd.append('archivo', f, f.name); return api('POST', API + 'oficios/' + r.id + '/caratula', fd); })() : Promise.resolve();
            return sube.then(function () { return r; }, function (e) { alerta('warning', 'El oficio se guardó, pero la carátula no', esc(e.message)); return r; });
        }).then(function (r) {
            bootstrap.Modal.getOrCreateInstance($id('modalOficio')).hide();
            return cargarOficios(r.id);
        }).catch(function (e) { alerta('error', 'No se guardó el oficio', esc(e.message)); });
    }

    // ------------------------------------------------------------------ relación de oficios (pegada de Excel)
    function fechaDeTexto(t) {
        t = (t || '').trim();
        var m = /^(\d{1,2})[\/\-.](\d{1,2})[\/\-.](\d{4})/.exec(t);
        if (m) return m[3] + '-' + ('0' + m[2]).slice(-2) + '-' + ('0' + m[1]).slice(-2);
        m = /^(\d{4})-(\d{2})-(\d{2})/.exec(t);
        return m ? m[0] : null;
    }

    function leerRelacion(texto) {
        var mapa = {}, sinOficio = 0;
        (texto || '').split(/\r?\n/).forEach(function (linea) {
            var celdas = linea.split(/\t|;|\s{2,}/).map(function (c) { return c.trim(); }).filter(function (c) { return c; });
            var sol = null, ofi = null, fec = null;
            celdas.forEach(function (c) {
                var u = c.toUpperCase();
                if (!sol && /^\d{8}[A-Z]{2}\d{4,}$/.test(u)) sol = u;
                else if (!ofi && /^[A-Z]{2,}(\/[A-Z0-9]+)+\/\d{4}$/.test(u)) ofi = u;
                else if (!fec && fechaDeTexto(c)) fec = fechaDeTexto(c);
            });
            if (!sol) return;
            if (!ofi || /PENDIENTE/.test(ofi)) { sinOficio++; ofi = null; }
            mapa[sol] = { oficio: ofi, fecha: fec };
        });
        return { mapa: mapa, sinOficio: sinOficio };
    }

    function aplicarRelacionA(it) {
        var r = it.a && relacion[(it.a.NumSolicitud || '').toUpperCase()];
        if (!r || !r.oficio) return false;
        it.a.NumOficio = r.oficio; it.a.FechaOficio = r.fecha;
        return true;
    }

    function abrirRelacion() {
        $id('txtRelacion').value = ''; $id('lblRelacionPrev').textContent = '';
        bootstrap.Modal.getOrCreateInstance($id('modalRelacion')).show();
        setTimeout(function () { $id('txtRelacion').focus(); }, 300);
    }

    function aplicarRelacion() {
        var r = leerRelacion($id('txtRelacion').value), n = Object.keys(r.mapa).length;
        if (n === 0) { alerta('warning', 'No se encontraron adecuaciones', 'Cada renglón debe traer el número de solicitud (por ejemplo 21111206EA10002) y su oficio.'); return; }
        Object.keys(r.mapa).forEach(function (k) { relacion[k] = r.mapa[k]; });
        var aplicadas = 0;
        items.forEach(function (it) { if (!it.importada && aplicarRelacionA(it)) { aplicadas++; rehacer(it); } });
        bootstrap.Modal.getOrCreateInstance($id('modalRelacion')).hide();
        $id('lblRelacion').innerHTML = '<b>' + Object.keys(relacion).length + '</b> adecuaciones en la relación' + (r.sinOficio ? ' (' + r.sinOficio + ' sin oficio o pendiente)' : '') +
            (items.length ? '; ' + aplicadas + ' tarjeta(s) tomaron su oficio.' : '; al leer los PDF cada tarjeta toma su oficio.');
    }

    // ------------------------------------------------------------------ lectura de PDF
    function leerArchivos(archivos) {
        archivos = Array.prototype.filter.call(archivos || [], function (f) { return /\.pdf$/i.test(f.name) || f.type === 'application/pdf'; });
        if (archivos.length === 0) { alerta('warning', 'Elija archivos PDF'); return; }
        var fd = new FormData();
        archivos.forEach(function (f) { fd.append('archivos', f, f.name); });
        esperando('Leyendo ' + archivos.length + ' PDF…');
        api('POST', API + 'leer-pdf?ejercicio=' + ejercicio(), fd).then(function (lista) {
            Swal.close();
            var malos = [];
            (lista || []).forEach(function (p) {
                if (!p.Adecuacion) { malos.push('<li><b>' + esc(p.Archivo) + '</b>: ' + esc(p.Error || 'no se pudo leer') + '</li>'); return; }
                var repetido = items.some(function (i) { return i.a && !i.importada && i.a.NumSolicitud && i.a.NumSolicitud === p.Adecuacion.NumSolicitud; });
                if (repetido) { malos.push('<li><b>' + esc(p.Archivo) + '</b>: la solicitud ' + esc(p.Adecuacion.NumSolicitud) + ' ya está en la lista.</li>'); return; }
                var it = { uid: uidSig++, archivo: p.Archivo, token: p.Token, tipoTexto: p.TipoTexto, avisosLectura: p.AvisosLectura || [], error: p.Error, a: p.Adecuacion, val: null };
                aplicarRelacionA(it);
                items.push(it);
            });
            $id('inPdf').value = '';
            pintarTodo();
            validar();
            if (malos.length) alerta('warning', 'Algunos archivos no se pudieron usar', '<ul class="text-start text-sm">' + malos.join('') + '</ul>');
        }).catch(function (e) { Swal.close(); alerta('error', 'No se pudieron leer los PDF', esc(e.message)); });
    }

    // ------------------------------------------------------------------ validación (en orden de fecha)
    function programarValidacion() { clearTimeout(temporizador); temporizador = setTimeout(validar, 450); }

    function validar() {
        var pendientes = items.filter(function (i) { return i.a && !i.importada; });
        if (pendientes.length === 0) { pintarEstados(); return Promise.resolve(); }
        var turno = ++validando;
        pendientes.forEach(function (i) { i.validando = true; });
        pintarEstados();
        var lote = pendientes.map(function (i) { return dtoDe(i); });
        return api('POST', API + 'validar-lote', lote).then(function (r) {
            if (turno !== validando) return;          // llegó una validación más nueva
            Object.keys(r.Claves || {}).forEach(function (k) { claves[k.toUpperCase()] = r.Claves[k]; });
            saldoAcumulado = r.SaldoAcumulado !== false;
            (r.Resultados || []).forEach(function (x) {
                var it = pendientes[x.Indice];
                if (it) { it.val = x.Validacion; it.orden = x.Orden; it.validando = false; }
            });
            pintarEstados();
        }).catch(function (e) {
            pendientes.forEach(function (i) { i.validando = false; });
            pintarEstados();
            if (e.status !== 401) alerta('error', 'No se pudo validar', esc(e.message));
        });
    }

    function dtoDe(i) {
        var a = i.a;
        return {
            Id: 0, OficioId: a.NumOficio ? null : ($id('selOficio').value ? parseInt($id('selOficio').value, 10) : null),
            NumOficio: a.NumOficio || null, FechaOficio: a.NumOficio && a.FechaOficio ? fechaInput(a.FechaOficio) : null, Ejercicio: ejercicio(),
            TipoClave: a.TipoClave, NumSolicitud: (a.NumSolicitud || '').trim(), Fecha: fechaInput(a.Fecha) || '0001-01-01',
            Total: num(a.Total), Concepto: a.Concepto, Origen: 'PDF', ArchivoPdf: i.token, EstatusDestino: a.EstatusDestino,
            Movimientos: a.Movimientos.map(function (m, k) {
                return {
                    Secuencia: m.Secuencia || k + 1, Clave: (m.Clave || '').trim().toUpperCase(), Operacion: parseInt(m.Operacion, 10) || 0, Importe: num(m.Importe),
                    Calendario: (m.Calendario || []).map(function (l) { return { MesDe: l.MesDe, MesAl: l.MesAl, ImporteMes: num(l.ImporteMes) }; })
                };
            })
        };
    }

    // ------------------------------------------------------------------ pintar
    function pintarTodo() {
        var lista = $id('lista');
        lista.innerHTML = '';
        ordenados().forEach(function (i) { lista.appendChild(tarjeta(i)); });
        $id('cardRevision').style.display = items.length ? '' : 'none';
        $id('barra').style.setProperty('display', items.length ? 'flex' : 'none', 'important');
        pintarEstados();
    }

    function ordenados() {
        return items.slice().sort(function (x, y) {
            var fx = fechaInput(x.a && x.a.Fecha) || '9999', fy = fechaInput(y.a && y.a.Fecha) || '9999';
            return fx < fy ? -1 : fx > fy ? 1 : String(x.a && x.a.NumSolicitud).localeCompare(String(y.a && y.a.NumSolicitud));
        });
    }

    function opcionesMes(sel, desde) {
        var h = '';
        for (var k = desde; k <= 12; k++) h += '<option value="' + k + '"' + (k === sel ? ' selected' : '') + '>' + (k === 0 ? 'P. lib.' : MESES[k]) + '</option>';
        return h;
    }

    function tarjeta(i) {
        var a = i.a, div = document.createElement('div');
        div.className = 'glass-card tarjeta p-3 mb-3';
        div.dataset.uid = i.uid;
        var tipo = a.TipoClave || '?';
        var aviso = '';
        if (i.tipoTexto && TIPOS[tipo] && i.tipoTexto.indexOf(TIPOS[tipo].toUpperCase().normalize('NFD').replace(/[̀-ͯ]/g, '')) < 0)
            aviso = '<div class="msg aviso">El encabezado dice <b>' + esc(i.tipoTexto) + '</b> y la solicitud es de tipo <b>' + esc(TIPOS[tipo]) + '</b>. Revise la solicitud.</div>';
        div.innerHTML =
            '<div class="d-flex flex-wrap gap-2 align-items-center mb-2">' +
            '  <span class="orden" data-r="orden">#</span>' +
            '  <span class="tipo">' + esc(tipo) + ' · ' + esc(TIPOS[tipo] || 'Tipo no reconocido') + '</span>' +
            '  <span class="estado leyendo" data-r="estado">Validando…</span>' +
            '  <span class="text-xs text-muted ms-1"><i class="fa-regular fa-file-pdf me-1"></i>' + esc(i.archivo) + '</span>' +
            '  <div class="ms-auto d-flex gap-2 align-items-center">' +
            '    <select class="form-select form-select-sm" style="width:auto;" data-c="destino" title="Cómo se guarda">' +
            '      <option value="3"' + (a.EstatusDestino === 3 ? ' selected' : '') + '>Guardar registrada</option>' +
            '      <option value="2"' + (a.EstatusDestino === 2 ? ' selected' : '') + '>Guardar en trámite</option>' +
            '    </select>' +
            '    <button type="button" class="btn btn-sm btn-outline-success mb-0" data-c="importar"><i class="fa-solid fa-file-import me-1"></i>Importar</button>' +
            '    <button type="button" class="btn btn-sm btn-outline-danger mb-0" data-c="quitar" title="Quitar de la lista">Quitar</button>' +
            '  </div>' +
            '</div>' +
            '<div class="row g-2 mb-2">' +
            '  <div class="col-md-3"><label class="form-label text-xs mb-0">No. de solicitud</label><input class="form-control form-control-sm mono" data-c="solicitud" value="' + esc(a.NumSolicitud) + '" /></div>' +
            '  <div class="col-md-2"><label class="form-label text-xs mb-0">Fecha</label><input type="date" class="form-control form-control-sm" data-c="fecha" value="' + fechaInput(a.Fecha) + '" /></div>' +
            '  <div class="col-md-2"><label class="form-label text-xs mb-0">Total de la adecuación</label><input type="number" step="0.01" class="form-control form-control-sm text-end" data-c="total" value="' + num(a.Total).toFixed(2) + '" /></div>' +
            '  <div class="col-md-5"><label class="form-label text-xs mb-0">Concepto</label><input class="form-control form-control-sm" data-c="concepto" value="' + esc(a.Concepto) + '" /></div>' +
            '  <div class="col-md-3"><label class="form-label text-xs mb-0">Oficio de autorización</label><input class="form-control form-control-sm mono" data-c="oficio" placeholder="(el de arriba)" value="' + esc(a.NumOficio || '') + '" /></div>' +
            '  <div class="col-md-2"><label class="form-label text-xs mb-0">Fecha del oficio</label><input type="date" class="form-control form-control-sm" data-c="fechaoficio" value="' + fechaInput(a.FechaOficio) + '" /></div>' +
            '  <div class="col-md-7 d-flex align-items-end"><span class="text-xs text-muted" data-r="oficioinfo"></span></div>' +
            '</div>' +
            '<div class="contador" data-r="contador"></div>' +
            aviso +
            (i.avisosLectura.length ? '<div class="msg lectura"><b>Al leer el PDF:</b><ul>' + i.avisosLectura.map(function (x) { return '<li>' + (x.Secuencia ? 'Mov. ' + x.Secuencia + ': ' : '') + esc(x.Mensaje) + '</li>'; }).join('') + '</ul></div>' : '') +
            '<div data-r="mensajes"></div>' +
            '<div class="table-responsive mt-2"><table class="movs"><thead><tr>' +
            '<th style="width:38px;">Sec.</th><th>Clave presupuestal</th><th style="width:130px;">T/O</th><th style="width:120px;" class="num">Importe</th>' +
            '<th style="width:290px;">Calendario (DE – AL · importe por mes)</th><th style="width:150px;">Disponible</th><th style="width:30px;"></th>' +
            '</tr></thead><tbody>' + a.Movimientos.map(function (m, k) { return fila(m, k); }).join('') + '</tbody></table></div>' +
            '<button type="button" class="btn btn-sm btn-link mb-0 px-0" data-c="agregar"><i class="fa-solid fa-plus me-1"></i>Agregar movimiento</button>' +
            '<div data-r="resultado"></div>';
        return div;
    }

    function fila(m, k) {
        var ops = '';
        for (var t = 1; t <= 7; t++) ops += '<option value="' + t + '"' + (m.Operacion === t ? ' selected' : '') + '>' + t + ' ' + OPERACIONES[t] + '</option>';
        if (!(m.Operacion >= 1 && m.Operacion <= 7)) ops = '<option value="0" selected>? (' + esc(m.Operacion) + ')</option>' + ops;
        var cal = (m.Calendario || []).map(function (l, j) {
            return '<div class="linea-cal">' +
                '<select class="form-select" data-c="de" data-l="' + j + '">' + opcionesMes(l.MesDe, 0) + '</select>' +
                '<select class="form-select" data-c="al" data-l="' + j + '"' + (l.MesDe === 0 ? ' disabled' : '') + '>' + opcionesMes(l.MesDe === 0 ? 0 : l.MesAl, l.MesDe === 0 ? 0 : 1) + '</select>' +
                '<input type="number" step="0.01" class="form-control" data-c="imes" data-l="' + j + '" value="' + num(l.ImporteMes).toFixed(2) + '" />' +
                '<button type="button" class="btn btn-mini btn-outline-secondary" data-c="quitarlinea" data-l="' + j + '" title="Quitar línea">&times;</button>' +
                '</div>';
        }).join('');
        return '<tr data-k="' + k + '">' +
            '<td class="mono">' + esc(m.Secuencia || k + 1) + '</td>' +
            '<td><input class="form-control mono in-clave" data-c="clave" value="' + esc(m.Clave) + '" spellcheck="false" />' +
            '    <div class="info-clave" data-r="info"></div><div class="err-fila" data-r="err"></div></td>' +
            '<td><select class="form-select" data-c="to">' + ops + '</select><div class="mt-1" data-r="papel"></div></td>' +
            '<td class="num"><input type="number" step="0.01" class="form-control in-importe" data-c="importe" value="' + num(m.Importe).toFixed(2) + '" />' +
            '    <div class="text-xs mt-1" data-r="sumacal"></div></td>' +
            '<td>' + cal + '<button type="button" class="btn btn-mini btn-link px-0" data-c="agregarlinea">+ línea</button></td>' +
            '<td data-r="disp"></td>' +
            '<td><button type="button" class="btn btn-mini btn-outline-danger" data-c="quitarmov" title="Quitar movimiento">&times;</button></td>' +
            '</tr>';
    }

    /** Actualiza solo lo que depende de la validación, sin rehacer los campos (no se pierde el foco). */
    function pintarEstados() {
        var listas = 0, conError = 0, hechas = 0;
        items.forEach(function (i) {
            var div = document.querySelector('.tarjeta[data-uid="' + i.uid + '"]');
            if (!div || !i.a) return;
            var a = i.a, v = i.val;
            var est = div.querySelector('[data-r="estado"]');
            div.classList.remove('lista', 'errores', 'importada');
            if (i.importada) {
                hechas++;
                div.classList.add('importada');
                est.className = 'estado hecho'; est.textContent = 'Importada · ' + i.resultado.Estatus;
                div.querySelector('[data-r="resultado"]').innerHTML = '<a class="btn btn-sm btn-outline-primary mb-0 mt-2" target="_blank" rel="opener" href="DetalleAdecuacion.aspx?id=' + i.resultado.Id + '">Ver afectaciones en las claves</a>';
            } else if (i.validando || !v) {
                est.className = 'estado leyendo'; est.textContent = 'Validando…';
            } else if (v.Valido) {
                listas++; div.classList.add('lista'); est.className = 'estado ok'; est.textContent = 'Lista para importar';
            } else {
                conError++; div.classList.add('errores'); est.className = 'estado mal'; est.textContent = v.Errores.length + ' observación(es)';
            }
            div.querySelector('[data-r="orden"]').textContent = i.orden ? '#' + i.orden + ' por fecha' : '#';
            div.querySelector('[data-c="importar"]').style.display = i.importada ? 'none' : '';
            div.querySelector('[data-c="quitar"]').style.display = i.importada ? 'none' : '';
            div.querySelector('[data-c="agregar"]').style.display = i.importada ? 'none' : '';

            // Contador: cede, recibe, total y cuánto falta
            var cede = 0, recibe = 0;
            a.Movimientos.forEach(function (m) {
                var p = papel(a.TipoClave, parseInt(m.Operacion, 10), m.Clave);
                if (p === 'CEDE') cede += num(m.Importe);
                if (p === 'RECIBE' || p === 'LIBERA') recibe += num(m.Importe);
            });
            var cuenta = (a.TipoClave === 'EA' || a.TipoClave === 'EL') ? recibe : cede;
            var falta = Math.round((num(a.Total) - cuenta) * 100) / 100;
            var cuadre = (a.TipoClave === 'ET' || a.TipoClave === 'EC') ? Math.round((cede - recibe) * 100) / 100 : 0;
            div.querySelector('[data-r="contador"]').innerHTML =
                (a.TipoClave !== 'EA' && a.TipoClave !== 'EL' ? '<div><b>Cede</b><span>' + dinero(cede) + '</span></div>' : '') +
                (a.TipoClave !== 'ER' ? '<div><b>' + (a.TipoClave === 'EL' ? 'Libera' : 'Recibe') + '</b><span>' + dinero(recibe) + '</span></div>' : '') +
                '<div><b>Total de la adecuación</b><span>' + dinero(a.Total) + '</span></div>' +
                '<div class="falta ' + (falta === 0 ? 'ok' : 'mal') + '"><b>' + (falta >= 0 ? 'Falta' : 'Sobra') + '</b><span>' + dinero(Math.abs(falta)) + (falta === 0 ? ' ✓' : '') + '</span></div>' +
                (cuadre !== 0 ? '<div class="falta mal"><b>Cedido − recibido</b><span>' + dinero(cuadre) + '</span></div>' : '');

            var oi = div.querySelector('[data-r="oficioinfo"]');
            if (oi) {
                var conocido = a.NumOficio && oficios.some(function (o) { return o.NumOficio === a.NumOficio; });
                oi.textContent = !a.NumOficio ? ($id('selOficio').value ? 'Usará el oficio elegido arriba.' : 'Sin oficio: se puede asignar después.')
                    : conocido ? 'El oficio ya existe en el sistema.' : 'Oficio nuevo: se dará de alta al importar.';
            }

            // Mensajes generales
            var h = '';
            if (v && !i.importada) {
                var generales = v.Errores.filter(function (e) { return !e.Secuencia; });
                var avisos = v.Avisos.filter(function (e) { return !e.Secuencia; });
                if (generales.length) h += '<div class="msg error"><ul>' + generales.map(function (e) { return '<li>' + esc(e.Mensaje) + '</li>'; }).join('') + '</ul></div>';
                if (avisos.length) h += '<div class="msg aviso"><ul>' + avisos.map(function (e) { return '<li>' + esc(e.Mensaje) + '</li>'; }).join('') + '</ul></div>';
            }
            div.querySelector('[data-r="mensajes"]').innerHTML = h;

            // Cada movimiento
            div.querySelectorAll('tbody tr').forEach(function (tr) {
                var m = a.Movimientos[parseInt(tr.dataset.k, 10)];
                if (!m) return;
                var sec = m.Secuencia;
                var clave = (m.Clave || '').toUpperCase();
                var info = claves[clave];
                var p = papel(a.TipoClave, parseInt(m.Operacion, 10), clave);
                var errs = v && !i.importada ? v.Errores.filter(function (e) { return e.Secuencia === sec; }) : [];
                var avs = v && !i.importada ? v.Avisos.filter(function (e) { return e.Secuencia === sec && !/clave nueva/.test(e.Mensaje); }) : [];
                tr.classList.toggle('con-error', errs.length > 0);
                tr.classList.toggle('contraparte', p === 'CONTRAPARTE');
                tr.querySelector('[data-r="papel"]').innerHTML = p
                    ? '<span class="papel ' + p + '">' + { CEDE: 'Cede', RECIBE: 'Recibe', LIBERA: 'Libera', CONTRAPARTE: 'Contraparte (informativa)' }[p] + '</span>'
                    : '<span class="papel NO">No va en ' + esc(a.TipoClave) + '</span>';
                var ih = '';
                if (info) {
                    if (p === 'CONTRAPARTE') ih = '<span class="text-muted">Contraparte de Hacienda: se guarda como informativa, no se aplica.</span>';
                    else if (!info.LargoCorrecto) ih = '';
                    else if (!info.Existe && p !== 'CEDE') {      // la que cede y no existe ya trae su error
                        ih = '<span class="nueva"><i class="fa-solid fa-circle-plus me-1"></i>Clave nueva</span>';
                        if (info.ObraSicofin) ih += ' · <span class="obra">BDSICOFIN: ' + esc(info.ObraSicofin) + '</span>';
                        else if (info.AvisoSicofin) ih += ' · <span class="text-muted">' + esc(info.AvisoSicofin) + '</span>';
                    }
                }
                tr.querySelector('[data-r="info"]').innerHTML = ih;
                tr.querySelector('[data-r="err"]').innerHTML = errs.concat(avs).map(function (e) { return '<div>' + esc(e.Mensaje) + '</div>'; }).join('');
                var sc = Math.round(sumaCalendario({ Calendario: m.Calendario.map(function (l) { return { MesDe: l.MesDe, MesAl: l.MesAl, ImporteMes: num(l.ImporteMes) }; }) }) * 100) / 100;
                tr.querySelector('[data-r="sumacal"]').innerHTML = sc === num(m.Importe) ? '<span class="text-success">calendario ✓</span>' : '<span class="text-danger">calendario ' + dinero(sc) + '</span>';
                // Disponible de los meses que se tocan (lo que hay hoy en la base)
                var dh = '';
                if (info && info.Existe && p !== 'CONTRAPARTE') {
                    var meses = [];
                    m.Calendario.forEach(function (l) { for (var x = l.MesDe; x <= (l.MesDe === 0 ? 0 : l.MesAl); x++) if (meses.indexOf(x) < 0) meses.push(x); });
                    if (p === 'LIBERA' && meses.indexOf(0) < 0) meses.unshift(0);
                    dh = (saldoAcumulado ? '<div class="disp text-muted">acumulado</div>' : '') + meses.slice(0, 6).map(function (x) {
                        var d = info.Disponible[x];
                        if (saldoAcumulado && x > 0) { d = 0; for (var k = 1; k <= x; k++) d += info.Disponible[k]; }
                        // lo que este movimiento saca de ese mes
                        var sale = 0;
                        if (p === 'CEDE') m.Calendario.forEach(function (l) {
                            for (var q = l.MesDe; q <= (l.MesDe === 0 ? 0 : l.MesAl); q++)
                                if (q === x || (saldoAcumulado && x > 0 && q > 0 && q < x)) sale += num(l.ImporteMes);
                        });
                        if (p === 'LIBERA' && x === 0) sale = num(m.Importe);
                        var poco = sale > 0 && d + 0.005 < sale;
                        return '<div class="disp">' + MESES[x] + ': <span class="' + (poco ? 'poco' : '') + '">' + dinero(d) + '</span></div>';
                    }).join('') + (meses.length > 6 ? '<div class="disp text-muted">…y ' + (meses.length - 6) + ' meses más</div>' : '');
                }
                tr.querySelector('[data-r="disp"]').innerHTML = dh;
            });
        });
        var pend = items.filter(function (i) { return i.a && !i.importada; }).length;
        $id('resumen').innerHTML = items.length ? '<b>' + items.length + '</b> adecuación(es): <span class="estado ok">' + listas + ' lista(s)</span> ' +
            (conError ? '<span class="estado mal">' + conError + ' con observaciones</span> ' : '') + (hechas ? '<span class="estado hecho">' + hechas + ' importada(s)</span>' : '') : '';
        $id('lblBarra').textContent = pend ? 'Se importan en orden de fecha; si una tiene observaciones, se detiene ahí.' : (hechas ? 'Todo importado.' : '');
        $id('btnImportarTodo').disabled = importando || pend === 0 || conError > 0 || items.some(function (i) { return i.validando; });
        pintarOficio();
    }

    // ------------------------------------------------------------------ edición
    function itemDe(el) {
        var div = el.closest('.tarjeta');
        var uid = div && parseInt(div.dataset.uid, 10);
        return items.filter(function (i) { return i.uid === uid; })[0];
    }

    function alCambiar(ev) {
        var el = ev.target, c = el.dataset && el.dataset.c;
        if (!c) return;
        var i = itemDe(el);
        if (!i || i.importada) return;
        var a = i.a, tr = el.closest('tr'), m = tr ? a.Movimientos[parseInt(tr.dataset.k, 10)] : null, l = el.dataset.l != null && m ? m.Calendario[parseInt(el.dataset.l, 10)] : null;
        switch (c) {
            case 'solicitud': a.NumSolicitud = el.value.trim().toUpperCase(); var t = /^\d{8}([A-Z]{2})\d+$/.exec(a.NumSolicitud); if (t && t[1] !== a.TipoClave && TIPOS[t[1]]) { a.TipoClave = t[1]; rehacer(i); } break;
            case 'fecha': a.Fecha = el.value || '0001-01-01'; if (ev.type === 'change') { pintarTodo(); } break;
            case 'total': a.Total = num(el.value); break;
            case 'concepto': a.Concepto = el.value; break;
            case 'oficio': a.NumOficio = el.value.trim().toUpperCase(); pintarOficio(); return;
            case 'fechaoficio': a.FechaOficio = el.value || null; return;
            case 'destino': a.EstatusDestino = parseInt(el.value, 10); break;
            case 'clave': m.Clave = el.value.trim().toUpperCase(); break;
            case 'to': m.Operacion = parseInt(el.value, 10); break;
            case 'importe': m.Importe = num(el.value); break;
            case 'imes': l.ImporteMes = num(el.value); break;
            case 'de':
                l.MesDe = parseInt(el.value, 10);
                if (l.MesDe === 0) l.MesAl = 0; else if (l.MesAl < l.MesDe) l.MesAl = l.MesDe;
                rehacer(i); break;
            case 'al': l.MesAl = parseInt(el.value, 10); break;
            default: return;
        }
        programarValidacion();
        pintarEstados();
    }

    function alClic(ev) {
        var el = ev.target.closest('[data-c]');
        if (!el || el.tagName === 'INPUT' || el.tagName === 'SELECT') return;
        var i = itemDe(el);
        if (!i) return;
        var a = i.a, tr = el.closest('tr'), m = tr ? a.Movimientos[parseInt(tr.dataset.k, 10)] : null;
        switch (el.dataset.c) {
            case 'quitar':
                confirmar('¿Quitar de la lista?', esc(a.NumSolicitud || i.archivo) + ' no se importará.', 'Quitar').then(function (ok) {
                    if (!ok) return;
                    items = items.filter(function (x) { return x !== i; });
                    pintarTodo(); validar();
                });
                return;
            case 'importar': importar([i]); return;
            case 'agregar':
                var sig = a.Movimientos.reduce(function (s, x) { return Math.max(s, x.Secuencia || 0); }, 0) + 1;
                a.Movimientos.push({ Secuencia: sig, Clave: '', Operacion: 0, Importe: 0, Calendario: [{ MesDe: mesMinimo(a), MesAl: mesMinimo(a), ImporteMes: 0 }] });
                break;
            case 'quitarmov': a.Movimientos.splice(parseInt(tr.dataset.k, 10), 1); break;
            case 'agregarlinea': m.Calendario.push({ MesDe: mesMinimo(a), MesAl: mesMinimo(a), ImporteMes: 0 }); break;
            case 'quitarlinea': m.Calendario.splice(parseInt(el.dataset.l, 10), 1); break;
            default: return;
        }
        rehacer(i);
        programarValidacion();
    }

    function mesMinimo(a) { var f = fechaInput(a.Fecha); return f ? parseInt(f.substring(5, 7), 10) : 1; }

    function rehacer(i) {
        var viejo = document.querySelector('.tarjeta[data-uid="' + i.uid + '"]');
        if (viejo) viejo.parentNode.replaceChild(tarjeta(i), viejo);
        pintarEstados();
    }

    // ------------------------------------------------------------------ importar
    function importar(lista) {
        if (importando) return;
        lista = lista.filter(function (i) { return i.a && !i.importada; });
        if (lista.length === 0) return;
        var conError = lista.filter(function (i) { return !i.val || !i.val.Valido; });
        if (conError.length) {
            alerta('warning', 'Hay observaciones', 'Corrija primero ' + esc(conError[0].a.NumSolicitud || conError[0].archivo) + '.');
            return;
        }
        lista.sort(function (x, y) { return (x.orden || 99) - (y.orden || 99); });
        var anteriores = items.filter(function (x) { return x.a && !x.importada && lista.indexOf(x) < 0 && x.orden && x.orden < lista[0].orden; });
        var oficio = $id('selOficio');
        var html = '<div class="text-start text-sm">Se van a guardar <b>' + lista.length + '</b> adecuación(es), en este orden:<ol class="mt-2">' +
            lista.map(function (i) {
                return '<li>' + esc(i.a.NumSolicitud) + ' · ' + dinero(i.a.Total) + ' · <b>' + (i.a.EstatusDestino === 2 ? 'en trámite' : 'registrada') + '</b> · ' +
                    (i.a.NumOficio ? esc(i.a.NumOficio) : (oficio.value ? esc(oficio.options[oficio.selectedIndex].text.split(' · ')[0]) : '<i>sin oficio</i>')) + '</li>';
            }).join('') + '</ol>' +
            '<div class="text-xs text-muted">Los oficios que no existan en el sistema se dan de alta al importar.</div>' +
            (anteriores.length ? '<div class="msg aviso mt-2">Hay ' + anteriores.length + ' adecuación(es) con fecha anterior que todavía no se importan. La validación supuso que irían antes; si esta depende de ellas, el servidor la rechazará.</div>' : '') +
            '<div class="text-xs text-muted mt-2">Una registrada ya no se cancela: se revierte con otra adecuación.</div></div>';
        confirmar('¿Importar?', html, 'Importar').then(function (ok) {
            if (!ok) return;
            importando = true; pintarEstados();
            var hechas = 0;
            var cadena = Promise.resolve();
            var detenido = false;
            lista.forEach(function (i) {
                cadena = cadena.then(function () {
                    if (detenido) return;
                    esperando('Importando ' + (hechas + 1) + ' de ' + lista.length + ': ' + i.a.NumSolicitud);
                    return api('POST', API + 'guardar', dtoDe(i)).then(function (r) {
                        i.importada = true; i.resultado = r; hechas++;
                        rehacer(i);
                    }).catch(function (e) {
                        detenido = true;
                        if (e.datos && e.datos.validacion) { i.val = e.datos.validacion; }
                        Swal.close();
                        alerta('error', 'Se detuvo en ' + esc(i.a.NumSolicitud), esc(e.message) + (hechas ? '<br/><br/>Ya se importaron ' + hechas + '.' : '') + '<br/>No se guardó nada de esta adecuación.');
                    });
                });
            });
            cadena.then(function () {
                importando = false;
                if (!detenido) {
                    Swal.close();
                    var nuevas = lista.reduce(function (s, i) { return s.concat(i.resultado && i.resultado.ClavesNuevas || []); }, []);
                    alerta('success', 'Importación terminada', hechas + ' adecuación(es) guardada(s).' + (nuevas.length ? '<br/>Claves nuevas dadas de alta: <b>' + nuevas.length + '</b>' : ''));
                }
                cargarOficios();
                return validar();
            });
        });
    }

    // ------------------------------------------------------------------ inicio
    document.addEventListener('DOMContentLoaded', function () {
        var zona = $id('zonaPdf'), entrada = $id('inPdf');
        entrada.addEventListener('change', function () { if (entrada.files.length) leerArchivos(entrada.files); });
        ['dragenter', 'dragover'].forEach(function (t) { zona.addEventListener(t, function (e) { e.preventDefault(); zona.classList.add('encima'); }); });
        ['dragleave', 'drop'].forEach(function (t) { zona.addEventListener(t, function (e) { e.preventDefault(); zona.classList.remove('encima'); }); });
        zona.addEventListener('drop', function (e) { leerArchivos(e.dataTransfer.files); });

        var lista = $id('lista');
        lista.addEventListener('input', alCambiar);
        lista.addEventListener('change', alCambiar);
        lista.addEventListener('click', alClic);

        $id('btnNuevoOficio').addEventListener('click', nuevoOficio);
        $id('btnRelacion').addEventListener('click', abrirRelacion);
        $id('btnAplicarRelacion').addEventListener('click', aplicarRelacion);
        $id('txtRelacion').addEventListener('input', function () {
            var r = leerRelacion(this.value);
            $id('lblRelacionPrev').textContent = Object.keys(r.mapa).length + ' adecuación(es) reconocidas' + (r.sinOficio ? ', ' + r.sinOficio + ' sin oficio o pendiente' : '') + '.';
        });
        $id('btnGuardarOficio').addEventListener('click', guardarOficio);
        $id('selOficio').addEventListener('change', pintarOficio);
        $id('selEjercicio').addEventListener('change', function () {
            if (items.some(function (i) { return !i.importada; })) {
                alerta('warning', 'Cambio de ejercicio', 'Las adecuaciones de la lista se validarán contra ' + ejercicio() + '.');
                validar();
            }
            cargarOficios();
        });
        $id('btnImportarTodo').addEventListener('click', function () { importar(items.slice()); });
        $id('btnLimpiar').addEventListener('click', function () {
            confirmar('¿Quitar todo de la lista?', 'Lo que ya se importó queda guardado.', 'Quitar').then(function (ok) {
                if (ok) { items = []; pintarTodo(); }
            });
        });
        window.addEventListener('beforeunload', function (e) {
            if (items.some(function (i) { return i.a && !i.importada; })) { e.preventDefault(); e.returnValue = ''; }
        });
        cargarEjercicios().then(cargarOficios);
    });
})();
