/* =====================================================================================
   SIAP · Ministración desde el volante
   1. Datos del volante: folio (AAAAMM-TT00000: de ahí salen el mes y el tipo MM/MD/MV), tipo, importe.
   2. Renglones: TR FTE SFTE RM PF DM PROY + importe, como vienen en el volante.
   3. Oficio y "Buscar claves": todas las claves de cada enlace con lo disponible del mes del oficio.
      Si no cuadra, el diagnóstico dice por qué (adecuaciones sin registrar, ya ministrado, otro oficio).
   4. Guardar borrador o Registrar (solo si cada renglón y el total cuadran al centavo).
   CapturaMinistracion.aspx?id=12 abre una ministración (borrador: se edita; registrada: se consulta o cancela).
   ===================================================================================== */
(function () {
    'use strict';
    var API = 'api/ministraciones/motor/';
    var MESES = ['', 'Enero', 'Febrero', 'Marzo', 'Abril', 'Mayo', 'Junio', 'Julio', 'Agosto', 'Septiembre', 'Octubre', 'Noviembre', 'Diciembre'];
    var TIPOS_FOLIO = { MM: 'Mensual: radicación ordinaria del calendario', MD: 'Diaria: extraordinaria (adecuaciones, nómina, urgencias)',
                        MV: 'Virtual: solo movimiento presupuestal (dígito 9)', MT: 'Trimestral', MS: 'Semestral', MA: 'Anual', ME: 'Extraordinaria / especial', MU: 'Única vez' };
    var SEGS = [['TR', 'seg-1', 1], ['FF', 'seg-1', 1], ['SFF', 'seg-1', 1], ['RA', 'seg-2', 2], ['PF', 'seg-pf', 7], ['DM', 'seg-1', 1], ['GA', 'seg-1', 1]];
    var mx = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' });

    var m = null;              // la ministración en pantalla
    var fuentes = [];          // oficios del ejercicio
    var fondos = {};           // catálogo Programa Fondo del año: TR+FF+RA+PF → descripción
    var buscada = false;       // ya se buscaron claves con los datos actuales
    var ocupado = false;

    // ------------------------------------------------------------------ utilidades
    function $id(id) { return document.getElementById(id); }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function dinero(v) { return mx.format(Number(v) || 0); }
    function num(v) { var n = parseFloat(String(v == null ? '' : v).replace(/[$,\s]/g, '')); return isNaN(n) ? 0 : Math.round(n * 100) / 100; }
    function cent(v) { return Math.round((Number(v) || 0) * 100); }
    function fechaInput(f) { return f && String(f).substring(0, 4) !== '0001' ? String(f).substring(0, 10) : ''; }
    function editable() { return !m || !m.Id || m.EstatusId === 1; }
    function alerta(tipo, titulo, html) { return Swal.fire({ type: tipo, title: titulo, html: html || '', confirmButtonColor: '#9F2241' }); }
    function confirmar(titulo, html, boton) {
        return Swal.fire({ type: 'question', title: titulo, html: html, showCancelButton: true, confirmButtonText: boton || 'Sí', cancelButtonText: 'Regresar', confirmButtonColor: '#235B4E' })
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
                if (!r.ok) {
                    var e = new Error(r.status === 401 ? 'La sesión expiró. Vuelva a iniciar sesión.' : (d && (d.mensaje || d.Message || d.ExceptionMessage) || (typeof d === 'string' ? d : 'Error ' + r.status)));
                    e.status = r.status; e.datos = d; throw e;
                }
                return d;
            });
        });
    }
    function lista(items) { return '<ul class="text-start text-sm mt-2">' + items.map(function (x) { return '<li>' + esc(x) + '</li>'; }).join('') + '</ul>'; }
    function fuenteLlave(f) { return f.Tipo === 'INICIAL' ? 'I:' + (f.CargaId || 0) : 'O:' + f.OficioId; }
    /** Llave del oficio elegido en la ministración (ahí el campo se llama FuenteTipo). */
    function llaveDe(d) { return d && d.FuenteTipo ? fuenteLlave({ Tipo: d.FuenteTipo, CargaId: d.CargaId, OficioId: d.OficioId }) : ''; }
    function fuenteTexto(f) { return (f.Tipo === 'INICIAL' ? 'Presupuesto inicial' : 'Adecuaciones') + (f.NumOficio ? ' · oficio ' + f.NumOficio : ''); }

    // ------------------------------------------------------------------ carga
    function cargarEjercicios() {
        return api('GET', 'api/presupuesto/ejercicios').then(function (l) {
            var anios = (l || []).map(function (x) { return x.Anio; }), hoy = new Date().getFullYear();
            if (anios.indexOf(hoy) < 0) anios.push(hoy);
            anios.sort(function (a, b) { return b - a; });
            $id('cEjercicio').innerHTML = anios.map(function (x) { return '<option' + (x === hoy ? ' selected' : '') + '>' + x + '</option>'; }).join('');
        }).catch(function () { $id('cEjercicio').innerHTML = '<option>' + new Date().getFullYear() + '</option>'; });
    }

    function cargarFuentes() {
        var ej = $id('cEjercicio').value;
        api('GET', API + 'tipos?ejercicio=' + ej).then(function (l) {
            $id('lstTipos').innerHTML = (l || []).map(function (t) { return '<option value="' + esc(t.Clave) + '">' + esc(t.Descripcion || '') + '</option>'; }).join('');
            window._tipos = l || [];
        }).catch(function () { });
        api('GET', API + 'fondos?ejercicio=' + ej).then(function (l) {
            fondos = {};
            (l || []).forEach(function (f) { fondos[(f.ClaveCompuesta || '').toUpperCase()] = f.Descripcion; });
            document.querySelectorAll('#filasRenglones tr').forEach(function (tr) { ponerFondo(tr, false); });
        }).catch(function () { fondos = {}; });
        return api('GET', API + 'fuentes?ejercicio=' + ej).then(function (l) {
            fuentes = l || [];
            var sel = $id('cFuente'), actual = sel.value;
            sel.innerHTML = '<option value="">Que el sistema lo identifique (el que cuadre con el volante)</option>' +
                fuentes.map(function (f) { return '<option value="' + fuenteLlave(f) + '">' + esc(fuenteTexto(f)) + '</option>'; }).join('');
            sel.value = actual;
        });
    }

    function abrir(id) {
        esperando('Abriendo la ministración…');
        return api('GET', API + id).then(function (d) {
            m = d;
            $id('cEjercicio').value = d.Ejercicio;
            return cargarFuentes().then(function () { pintarTodo(); buscada = true; Swal.close(); });
        }).catch(function (e) { alerta('error', 'No se pudo abrir', esc(e.message)); });
    }

    // ------------------------------------------------------------------ pantalla → objeto
    function leer() {
        var f = $id('cFuente').value, fu = fuentes.filter(function (x) { return fuenteLlave(x) === f; })[0];
        var d = {
            Id: m && m.Id ? m.Id : null,
            Ejercicio: parseInt($id('cEjercicio').value, 10),
            Folio: $id('cFolio').value.trim().toUpperCase(),
            Mes: parseInt($id('cMes').value, 10) || 0,
            TipoClave: $id('cTipoClave').value.trim(),
            TipoDescripcion: $id('cTipoDesc').value.trim(),
            Importe: num($id('cImporte').value),
            FechaVolante: $id('cFecha').value || null,
            Concepto: $id('cConcepto').value.trim(),
            FuenteTipo: fu ? fu.Tipo : null, CargaId: fu ? fu.CargaId : null, OficioId: fu ? fu.OficioId : null,
            Renglones: []
        };
        var previos = (m && m.Renglones) || [];
        document.querySelectorAll('#filasRenglones tr').forEach(function (tr, i) {
            var e = {};
            SEGS.forEach(function (s) { e[s[0]] = tr.querySelector('[data-s="' + s[0] + '"]').value.trim().toUpperCase(); });
            e.Descripcion = tr.querySelector('.desc').value.trim();
            var r = { Renglon: i + 1, Enlace: e, Importe: num(tr.querySelector('.imp').value), Claves: [] };
            // Se conservan las claves (con lo editado) si el renglón no cambió
            var p = previos[i];
            if (p && llave(p.Enlace) === llave(e) && cent(p.Importe) === cent(r.Importe)) r.Claves = p.Claves || [];
            d.Renglones.push(r);
        });
        return d;
    }
    function llave(e) { return [e.TR, e.FF, e.SFF, e.RA, e.PF, e.DM, e.GA].map(function (x) { return (x || '').toUpperCase().replace(/\s+/g, ''); }).join('|'); }

    // ------------------------------------------------------------------ pintar
    function pintarTodo() {
        var d = m || {};
        $id('cFolio').value = d.Folio || '';
        $id('cMes').value = d.Mes || '';
        $id('cTipoClave').value = d.TipoClave || '';
        $id('cTipoDesc').value = d.TipoDescripcion || '';
        $id('cImporte').value = d.Importe ? d.Importe.toFixed(2) : '';
        $id('cFecha').value = fechaInput(d.FechaVolante);
        $id('cConcepto').value = d.Concepto || '';
        $id('cFuente').value = llaveDe(d);
        $id('filasRenglones').innerHTML = '';
        (d.Renglones && d.Renglones.length ? d.Renglones : [null]).forEach(function (r) { agregarRenglon(r); });
        pintarEstatus();
        pintarFolio();
        pintarResultado();
    }

    function pintarEstatus() {
        var ed = editable();
        var chip = $id('chipEstatus');
        if (!m || !m.Id) { chip.className = 'chip gris'; chip.textContent = 'Nueva'; }
        else if (m.EstatusId === 1) { chip.className = 'chip gris'; chip.textContent = 'Borrador'; }
        else if (m.EstatusId === 2) { chip.className = 'chip hecho'; chip.textContent = 'Registrada'; }
        else { chip.className = 'chip cancelada'; chip.textContent = 'Cancelada'; }
        $id('titulo').textContent = m && m.Id ? 'Ministración ' + m.Folio : 'Nueva ministración';
        ['cardVolante', 'cardRenglones'].forEach(function (c) { $id(c).classList.toggle('solo-lectura', !ed); });
        $id('cFuente').disabled = !ed; $id('btnBuscar').style.display = ed ? '' : 'none';
        $id('btnAgregarRenglon').style.display = ed ? '' : 'none';
        $id('btnGuardar').style.display = ed ? '' : 'none';
        $id('btnRegistrar').style.display = ed ? '' : 'none';
        $id('btnEliminar').style.display = m && m.EstatusId === 1 ? '' : 'none';
        $id('btnCancelar').style.display = m && m.EstatusId === 2 ? '' : 'none';
        var ver = $id('btnVerVolante');
        if (m && m.TieneVolante) { ver.style.display = ''; ver.href = API + m.Id + '/volante'; } else ver.style.display = 'none';
        $id('cPdf').style.display = m && m.EstatusId === 3 ? 'none' : '';
        $id('lblPdf').textContent = m && m.EstatusId === 3 ? '' : (m && m.TieneVolante ? 'Para reemplazarlo, elija otro PDF y guarde.' : 'Se sube al guardar.');
    }

    function pintarFolio() {
        var f = $id('cFolio').value.trim().toUpperCase(), r = /^(\d{4})(\d{2})-([A-Z]{2})(\d+)$/.exec(f);
        var chip = $id('chipTipo'), lbl = $id('lblTipoFolio');
        if (!r) { chip.style.display = 'none'; lbl.textContent = f ? 'Folio con forma AAAAMM-TT00000 (p. ej. 202601-MM00047).' : ''; return; }
        chip.style.display = ''; chip.textContent = r[3];
        lbl.textContent = TIPOS_FOLIO[r[3]] || 'Tipo de folio ' + r[3];
        var mes = parseInt(r[2], 10);
        if (mes >= 1 && mes <= 12 && !$id('cMes').value) $id('cMes').value = mes;
        if (parseInt(r[1], 10) !== parseInt($id('cEjercicio').value, 10)) lbl.textContent += ' · Ojo: el folio es de ' + r[1] + '.';
    }

    function agregarRenglon(r) {
        var e = (r && r.Enlace) || {};
        var tr = document.createElement('tr');
        tr.innerHTML = '<td class="text-xs text-muted text-center n"></td>' +
            SEGS.map(function (s) { return '<td><input class="form-control ' + s[1] + '" data-s="' + s[0] + '" maxlength="' + s[2] + '" value="' + esc(e[s[0]] || '') + '" /></td>'; }).join('') +
            '<td><input type="number" step="0.01" min="0" class="form-control imp" style="width:140px;" value="' + (r && r.Importe ? Number(r.Importe).toFixed(2) : '') + '" /></td>' +
            '<td><input class="form-control desc" style="min-width:220px;" value="' + esc(e.Descripcion || '') + '" placeholder="Fondo General de Participaciones 2026" /></td>' +
            '<td><button type="button" class="btn btn-sm btn-link text-danger mb-0 px-1 quitar" title="Quitar renglón"><i class="fa-solid fa-xmark"></i></button></td>';
        $id('filasRenglones').appendChild(tr);
        if (r && r.Enlace && r.Enlace.Descripcion) tr.querySelector('.desc').removeAttribute('data-auto');
        ponerFondo(tr, false);
        numerar();
    }
    // ---- captura ágil de los renglones
    /** PF con guion: C00100 → C001-00 (acepta con o sin guion). */
    function formatoPF(v) {
        v = (v || '').toUpperCase().replace(/[^A-Z0-9]/g, '');
        return v.length > 4 ? v.substring(0, 4) + '-' + v.substring(4, 6) : v;
    }
    /** Folio con guion: 202601MM00047 → 202601-MM00047. */
    function formatoFolio(v) {
        v = (v || '').toUpperCase().replace(/\s+/g, '');
        var m = /^(\d{6})-?([A-Z]{0,2}\d*)$/.exec(v);
        return m && m[2] ? m[1] + '-' + m[2] : v;
    }
    /** Campos del renglón en el orden en que se capturan. */
    function camposDe(tr) { return Array.prototype.slice.call(tr.querySelectorAll('[data-s], .imp')); }
    function siguiente(input) {
        var tr = input.closest('tr'), c = camposDe(tr), i = c.indexOf(input);
        if (i >= 0 && i < c.length - 1) { c[i + 1].focus(); if (c[i + 1].select) c[i + 1].select(); }
    }
    function anterior(input) {
        var tr = input.closest('tr'), c = camposDe(tr), i = c.indexOf(input);
        if (i > 0) { c[i - 1].focus(); if (c[i - 1].select) c[i - 1].select(); }
    }
    /**
     * Pone la descripción del fondo según el catálogo de Programa Fondo del año (TR + FTE + RM + PF).
     * Solo la cambia si el campo está vacío o la había puesto el sistema (no borra lo que escribió el usuario).
     */
    function ponerFondo(tr, forzar) {
        var v = function (k) { return (tr.querySelector('[data-s="' + k + '"]').value || '').trim().toUpperCase(); };
        var desc = tr.querySelector('.desc'), pf = v('PF');
        var llave = v('TR') + v('FF') + v('RA') + pf, d = fondos[llave];
        var auto = desc.getAttribute('data-auto') === '1';
        if (d && (forzar || auto || !desc.value.trim())) { desc.value = d; desc.setAttribute('data-auto', '1'); }
        var completo = v('TR') && v('FF') && v('RA').length === 2 && pf.length === 7;
        var falta = completo && !d && Object.keys(fondos).length > 0;
        desc.classList.toggle('border-warning', falta);
        desc.title = falta ? 'La combinación TR ' + v('TR') + ' · FTE ' + v('FF') + ' · RM ' + v('RA') + ' · PF ' + pf + ' no está en el catálogo de Programa Fondo ' + $id('cEjercicio').value + '.' :
                     d ? 'Del catálogo de Programa Fondo (' + llave + ')' : '';
    }

    function numerar() {
        document.querySelectorAll('#filasRenglones tr').forEach(function (tr, i) { tr.querySelector('.n').textContent = i + 1; });
        contarRenglones();
    }
    function contarRenglones() {
        var imp = num($id('cImporte').value), s = 0;
        document.querySelectorAll('#filasRenglones .imp').forEach(function (i) { s += num(i.value); });
        var dif = Math.round((imp - s) * 100) / 100;
        $id('contRenglones').innerHTML = '<div><b>Volante</b><span>' + dinero(imp) + '</span></div><div><b>Suma de renglones</b><span>' + dinero(s) + '</span></div>' +
            '<div class="' + (dif === 0 && imp > 0 ? 'ok' : 'mal') + '"><b>' + (dif === 0 ? 'Cuadra' : 'Falta') + '</b><span>' + dinero(dif) + '</span></div>';
    }

    function pintarResultado() {
        var cont = $id('resultado'), msgs = $id('mensajes');
        msgs.innerHTML = '';
        if (!m || !m.Renglones || !buscada) { cont.innerHTML = ''; pintarTotal(); return; }
        if (m.Avisos && m.Avisos.length) msgs.innerHTML += '<div class="msg aviso"><ul>' + m.Avisos.map(function (x) { return '<li>' + esc(x) + '</li>'; }).join('') + '</ul></div>';
        var ed = editable();
        cont.innerHTML = m.Renglones.map(function (r, i) {
            var suma = (r.Claves || []).reduce(function (t, c) { return t + (Number(c.Importe) || 0); }, 0);
            var dif = Math.round((r.Importe - suma) * 100) / 100;
            var ok = dif === 0 && (r.Claves || []).length > 0;
            var h = '<div class="renglon-card ' + (ok ? 'cuadra' : 'nocuadra') + '" data-r="' + i + '">' +
                '<div class="d-flex flex-wrap gap-2 align-items-center">' +
                '<span class="text-xs text-muted">Renglón ' + r.Renglon + '</span><span class="enlace">' + esc([r.Enlace.TR, r.Enlace.FF, r.Enlace.SFF, r.Enlace.RA, r.Enlace.PF, r.Enlace.DM, r.Enlace.GA].join(' ')) + '</span>' +
                (r.Enlace.Descripcion ? '<span class="text-xs text-muted">' + esc(r.Enlace.Descripcion) + '</span>' : '') +
                '<span class="ms-auto contador"><div><b>Volante</b><span>' + dinero(r.Importe) + '</span></div><div><b>Claves (' + (r.Claves || []).length + ')</b><span>' + dinero(suma) + '</span></div>' +
                '<div class="' + (ok ? 'ok' : 'mal') + '"><b>' + (ok ? 'Cuadra' : 'Diferencia') + '</b><span>' + dinero(dif) + '</span></div></span></div>';
            if (ed && r.Fuentes && r.Fuentes.length) {
                h += '<div class="fuentes"><span class="ayuda align-self-center">Oficios con recurso en ' + MESES[m.Mes] + ':</span>' + r.Fuentes.map(function (f) {
                    var k = fuenteLlave(f.Fuente), elegida = k === llaveDe(m);
                    return '<span class="fuente' + (elegida ? ' elegida' : '') + (f.Coincide ? ' coincide' : '') + '" data-f="' + k + '" title="Usar este oficio">' +
                        esc(fuenteTexto(f.Fuente)) + ': <b>' + dinero(f.Importe) + '</b> · ' + f.Claves + ' clave(s)' + (f.Coincide ? ' <i class="fa-solid fa-check text-success"></i>' : '') + '</span>';
                }).join('') + '</div>';
            } else if (ed && buscada) h += '<div class="ayuda mt-1">Ningún oficio tiene recurso en ' + MESES[m.Mes] + ' para este enlace.</div>';
            (r.Avisos || []).forEach(function (a) { h += '<div class="msg aviso">' + esc(a) + '</div>'; });
            if ((r.Claves || []).length) {
                h += '<div class="tabla-claves mt-2"><table class="claves"><thead><tr><th>Clave presupuestal</th><th class="num">Calendarizado ' + MESES[m.Mes] + '</th>' +
                    '<th class="num">Ya ministrado</th><th class="num">Disponible con el oficio</th><th class="num">Recibe</th>' + (ed ? '' : '<th class="num">Cancelado</th>') + '</tr></thead><tbody>' +
                    r.Claves.map(function (c, j) {
                        var editada = cent(c.Importe) !== cent(c.Propuesto);
                        return '<tr class="' + (Number(c.Importe) === 0 ? 'fuera' : editada ? 'editada' : '') + '"><td class="mono"><a href="DetalleClave.aspx?clave=' + encodeURIComponent(c.Clave) + '" target="_blank" rel="opener">' + esc(c.Clave) + '</a></td>' +
                            '<td class="num">' + (ed ? dinero(c.CalendarizadoMes) : '') + '</td><td class="num">' + (ed ? dinero(c.MinistradoMes) : '') + '</td><td class="num">' + (ed ? dinero(c.Propuesto) : '') + '</td>' +
                            '<td class="num">' + (ed ? '<input type="number" step="0.01" min="0" class="form-control d-inline-block in-clave" data-c="' + j + '" value="' + Number(c.Importe).toFixed(2) + '" />' : dinero(c.Importe)) + '</td>' +
                            (ed ? '' : '<td class="num">' + (c.Cancelado ? dinero(c.Cancelado) : '') + '</td>') + '</tr>';
                    }).join('') + '</tbody></table></div>';
                if (ed) h += '<div class="ayuda mt-1">Puede bajar el importe de una clave o ponerlo en 0 para dejarla fuera; no puede pasar de lo disponible con el oficio.</div>';
            }
            if ((r.Diagnostico || []).length && dif !== 0) {
                h += '<div class="diag"><b><i class="fa-solid fa-triangle-exclamation me-1"></i>Por qué no cuadra</b><ul>' + r.Diagnostico.map(function (x) {
                    var link = x.AdecuacionId ? ' <a href="CapturaAdecuacion.aspx?id=' + x.AdecuacionId + '" target="_blank" rel="opener">Abrir adecuación</a>' :
                               x.MinistracionId ? ' <a href="CapturaMinistracion.aspx?id=' + x.MinistracionId + '" target="_blank" rel="opener">Abrir ' + esc(x.Folio) + '</a>' : '';
                    return '<li class="' + esc(x.Tipo) + '">' + esc(x.Mensaje) + link + '</li>';
                }).join('') + '</ul></div>';
            }
            return h + '</div>';
        }).join('');
        if (m.Errores && m.Errores.length && ed) msgs.innerHTML += '<div class="msg error"><b>Para registrar falta:</b><ul>' + m.Errores.map(function (x) { return '<li>' + esc(x) + '</li>'; }).join('') + '</ul></div>';
        else if (ed && buscada && m.Cuadra) msgs.innerHTML += '<div class="msg bien"><i class="fa-solid fa-circle-check me-1"></i>Todo cuadra al centavo con el oficio ' + esc(m.NumOficio || '') + '. Ya se puede registrar.</div>';
        if (m.EstatusId === 3) msgs.innerHTML += '<div class="msg error">Cancelada' + (m.MotivoCancelacion ? ': ' + esc(m.MotivoCancelacion) : '') + '</div>';
        pintarTotal();
    }

    function pintarTotal() {
        var imp = num($id('cImporte').value), s = 0, n = 0;
        ((m && m.Renglones) || []).forEach(function (r) { (r.Claves || []).forEach(function (c) { s += Number(c.Importe) || 0; if (Number(c.Importe)) n++; }); });
        s = Math.round(s * 100) / 100;
        var dif = Math.round((imp - s) * 100) / 100, ok = buscada && dif === 0 && n > 0 && !(m && m.Errores && m.Errores.length);
        $id('contTotal').innerHTML = '<div><b>Volante</b><span>' + dinero(imp) + '</span></div><div><b>Claves (' + n + ')</b><span>' + dinero(s) + '</span></div>' +
            '<div class="' + (dif === 0 && n ? 'ok' : 'mal') + '"><b>' + (dif === 0 && n ? 'Cuadra' : 'Diferencia') + '</b><span>' + dinero(dif) + '</span></div>';
        $id('btnRegistrar').disabled = !ok || !editable();
        $id('btnRegistrar').title = ok ? '' : 'Busque las claves; se registra cuando todo cuadra al centavo.';
    }

    // Revalida en pantalla lo editado por clave (el servidor lo vuelve a revisar al guardar)
    function recalcularLocal() {
        var err = [], imp = num($id('cImporte').value), sr = 0;
        m.Renglones.forEach(function (r) {
            sr += r.Importe;
            var s = (r.Claves || []).reduce(function (t, c) { return t + (Number(c.Importe) || 0); }, 0);
            if (cent(s) !== cent(r.Importe)) err.push('Renglón ' + r.Renglon + ': las claves suman ' + dinero(s) + ' y el volante dice ' + dinero(r.Importe) + '.');
            (r.Claves || []).forEach(function (c) { if (cent(c.Importe) > cent(c.Propuesto)) err.push('La clave ' + c.Clave + ' pasa de lo disponible (' + dinero(c.Propuesto) + ').'); });
        });
        if (cent(sr) !== cent(imp)) err.push('La suma de los renglones (' + dinero(sr) + ') no es igual al importe del volante (' + dinero(imp) + ').');
        m.Errores = err; m.Cuadra = err.length === 0;
    }

    // ------------------------------------------------------------------ acciones
    function buscar() {
        if (ocupado) return;
        var d = leer();
        if (!d.Folio) { alerta('warning', 'Falta el folio', 'Capture el número de ministración del volante (p. ej. 202601-MM00047).'); return; }
        ocupado = true; esperando('Buscando las claves de cada enlace…');
        // Al buscar, lo propuesto reemplaza lo editado
        d.Renglones.forEach(function (r) { r.Claves = []; });
        api('POST', API + 'buscar', d).then(function (r) {
            var id = m && m.Id, est = m && m.EstatusId, vol = m && m.TieneVolante;
            m = r; m.Id = id || null; m.EstatusId = est || 1; m.TieneVolante = vol;
            buscada = true;
            if (r.FuenteTipo) $id('cFuente').value = llaveDe(r);
            if (!$id('cMes').value && r.Mes) $id('cMes').value = r.Mes;
            Swal.close(); pintarResultado();
        }).catch(function (e) { alerta('warning', 'No se pudo buscar', esc(e.message)); })
          .then(function () { ocupado = false; });
    }

    function datosParaGuardar() {
        var d = leer();
        if (m && m.Renglones && buscada) d.Renglones.forEach(function (r, i) { var p = m.Renglones[i]; if (p && llave(p.Enlace) === llave(r.Enlace)) r.Claves = p.Claves || []; });
        return d;
    }

    function subirVolante(id) {
        var f = $id('cPdf').files[0];
        if (!f) return Promise.resolve(false);
        var fd = new FormData(); fd.append('archivo', f, f.name);
        return api('POST', API + id + '/volante', fd).then(function () { $id('cPdf').value = ''; return true; });
    }

    function guardar(registrar) {
        if (ocupado) return;
        var d = datosParaGuardar();
        if (!d.FuenteTipo) { alerta('warning', 'Falta el oficio', 'Busque las claves y elija el oficio con el que se ministra.'); return; }
        var p = registrar
            ? confirmar('¿Registrar la ministración?', 'Folio <b>' + esc(d.Folio) + '</b> por <b>' + dinero(d.Importe) + '</b>.<br/>Lo ministrado queda en el calendario de cada clave y ya no se puede editar (solo cancelar).', 'Registrar')
            : Promise.resolve(true);
        p.then(function (ok) {
            if (!ok) return;
            ocupado = true; esperando(registrar ? 'Registrando…' : 'Guardando…');
            api('POST', API + (registrar ? 'registrar' : 'guardar'), d).then(function (r) {
                return subirVolante(r.Id).then(function () { return r; }, function (e) { alerta('warning', 'Se guardó, pero no el volante', esc(e.message)); return r; });
            }).then(function (r) {
                history.replaceState(null, '', 'CapturaMinistracion.aspx?id=' + r.Id);
                return abrir(r.Id).then(function () { aviso(registrar ? 'Ministración registrada' : 'Borrador guardado'); });
            }).catch(function (e) {
                var mm = e.datos && e.datos.ministracion;
                if (mm) { var id = m && m.Id; m = mm; m.Id = id; m.EstatusId = 1; buscada = true; pintarResultado(); }
                alerta('error', registrar ? 'No se registró' : 'No se guardó', esc(e.message) + (mm && mm.Errores && mm.Errores.length ? lista(mm.Errores) : ''));
            }).then(function () { ocupado = false; });
        });
    }

    function eliminar() {
        confirmar('¿Eliminar el borrador?', 'Se borra el folio <b>' + esc(m.Folio) + '</b>. No afecta a ninguna clave.', 'Eliminar').then(function (ok) {
            if (!ok) return;
            api('DELETE', API + m.Id).then(function () { window.location.href = 'Ministraciones.aspx'; })
                .catch(function (e) { alerta('error', 'No se eliminó', esc(e.message)); });
        });
    }

    function cancelar() {
        var filas = [];
        m.Renglones.forEach(function (r) { (r.Claves || []).forEach(function (c) { var q = Math.round(((Number(c.Importe) || 0) - (Number(c.Cancelado) || 0)) * 100) / 100; if (q > 0) filas.push({ Id: c.Id, Clave: c.Clave, Queda: q }); }); });
        Swal.fire({
            title: 'Cancelar ministración ' + esc(m.Folio),
            width: 760,
            html: '<div class="text-start text-sm">' +
                '<div class="form-check"><input class="form-check-input" type="radio" name="tc" id="tcTotal" checked /><label class="form-check-label" for="tcTotal">Cancelación total (' + dinero(filas.reduce(function (t, c) { return t + c.Queda; }, 0)) + ')</label></div>' +
                '<div class="form-check"><input class="form-check-input" type="radio" name="tc" id="tcParcial" /><label class="form-check-label" for="tcParcial">Cancelación parcial: solo algunas claves</label></div>' +
                '<div id="tcClaves" style="display:none; max-height:260px; overflow:auto;" class="mt-2"><table class="claves"><thead><tr><th>Clave</th><th class="num">Le queda</th><th class="num">Cancelar</th></tr></thead><tbody>' +
                filas.map(function (c) { return '<tr><td class="mono">' + esc(c.Clave) + '</td><td class="num">' + dinero(c.Queda) + '</td><td class="num"><input type="number" step="0.01" min="0" max="' + c.Queda + '" class="form-control form-control-sm tc-imp" data-id="' + c.Id + '" style="width:120px;display:inline-block;" /></td></tr>'; }).join('') +
                '</tbody></table></div>' +
                '<label class="form-label text-xs mt-2 mb-0">Motivo *</label><textarea id="tcMotivo" class="form-control form-control-sm" rows="2"></textarea>' +
                '<div class="ayuda mt-1">Lo cancelado vuelve a quedar disponible en el mes de cada clave.</div></div>',
            showCancelButton: true, confirmButtonText: 'Cancelar ministración', cancelButtonText: 'Regresar', confirmButtonColor: '#9F2241',
            onOpen: function () {
                var t = document.getElementById('tcTotal'), p = document.getElementById('tcParcial');
                function cambia() { document.getElementById('tcClaves').style.display = p.checked ? '' : 'none'; }
                t.addEventListener('change', cambia); p.addEventListener('change', cambia);
            },
            preConfirm: function () {
                var motivo = document.getElementById('tcMotivo').value.trim();
                if (!motivo) { Swal.showValidationMessage('Escriba el motivo.'); return false; }
                var claves = [];
                if (document.getElementById('tcParcial').checked) {
                    document.querySelectorAll('.tc-imp').forEach(function (i) { var v = num(i.value); if (v) claves.push({ ClaveId: parseInt(i.getAttribute('data-id'), 10), Importe: v }); });
                    if (!claves.length) { Swal.showValidationMessage('Capture el importe a cancelar de al menos una clave.'); return false; }
                }
                return { Motivo: motivo, Claves: claves };
            }
        }).then(function (r) {
            if (!r.value) return;
            esperando('Cancelando…');
            api('POST', API + m.Id + '/cancelar', r.value).then(function () { return abrir(m.Id); })
                .then(function () { aviso('Cancelación registrada'); })
                .catch(function (e) { alerta('error', 'No se canceló', esc(e.message)); });
        });
    }

    // ------------------------------------------------------------------ eventos
    function init() {
        $id('cMes').innerHTML = '<option value="">Elija…</option>' + MESES.slice(1).map(function (x, i) { return '<option value="' + (i + 1) + '">' + x + '</option>'; }).join('');
        $id('btnAgregarRenglon').addEventListener('click', function () {
            agregarRenglon(null); buscada = false; pintarResultado();
            var u = document.querySelector('#filasRenglones tr:last-child [data-s]'); if (u) u.focus();
        });
        $id('filasRenglones').addEventListener('click', function (e) {
            var b = e.target.closest('.quitar'); if (!b) return;
            if (document.querySelectorAll('#filasRenglones tr').length === 1) return;
            b.closest('tr').remove(); numerar(); buscada = false; pintarResultado();
        });
        $id('filasRenglones').addEventListener('input', function (e) {
            var t = e.target;
            if (t.matches('[data-s]')) {
                t.value = t.getAttribute('data-s') === 'PF' ? formatoPF(t.value) : t.value.toUpperCase().replace(/\s+/g, '');
                ponerFondo(t.closest('tr'), false);
                // Al completar los caracteres del segmento pasa a la siguiente caja
                var max = parseInt(t.getAttribute('maxlength'), 10);
                if (max && t.value.length >= max && e.inputType !== 'deleteContentBackward') siguiente(t);
            }
            if (t.classList.contains('desc')) t.removeAttribute('data-auto');
            contarRenglones(); if (buscada) { buscada = false; pintarResultado(); }
        });
        $id('filasRenglones').addEventListener('keydown', function (e) {
            var t = e.target;
            if (!t.matches('[data-s], .imp')) return;
            if (e.key === 'Backspace' && t.value === '') { e.preventDefault(); anterior(t); }
            else if (e.key === 'Enter') { e.preventDefault(); siguiente(t); }
            // En el importe, Enter pasa al siguiente renglón (o lo agrega)
            if (e.key === 'Enter' && t.classList.contains('imp') && editable()) {
                var tr = t.closest('tr'), sig = tr.nextElementSibling;
                if (!sig) { agregarRenglon(null); sig = tr.nextElementSibling; buscada = false; pintarResultado(); }
                var c = sig.querySelector('[data-s]'); if (c) c.focus();
            }
        });
        $id('filasRenglones').addEventListener('focusin', function (e) { if (e.target.matches('[data-s], .imp')) e.target.select(); });
        $id('cImporte').addEventListener('input', function () { contarRenglones(); pintarTotal(); });
        $id('cFolio').addEventListener('input', function () {
            var f = formatoFolio(this.value);
            if (f !== this.value) this.value = f;
            pintarFolio();
            if (/^\d{6}-[A-Z]{2}\d{5}$/.test(this.value)) $id('cTipoClave').focus();
        });
        $id('cFolio').addEventListener('blur', function () { this.value = this.value.trim().toUpperCase(); pintarFolio(); });
        $id('cTipoClave').addEventListener('input', function () {
            if (/^\d{4}$/.test(this.value.trim())) {
                var t = (window._tipos || []).filter(function (x) { return x.Clave === $id('cTipoClave').value.trim(); })[0];
                if (t && !$id('cTipoDesc').value) $id('cTipoDesc').value = t.Descripcion || '';
                $id('cTipoDesc').focus();
            }
        });
        $id('cTipoClave').addEventListener('change', function () {
            var t = (window._tipos || []).filter(function (x) { return x.Clave === $id('cTipoClave').value.trim(); })[0];
            if (t && !$id('cTipoDesc').value) $id('cTipoDesc').value = t.Descripcion || '';
        });
        $id('cEjercicio').addEventListener('change', function () { cargarFuentes(); pintarFolio(); buscada = false; pintarResultado(); });
        $id('cMes').addEventListener('change', function () { buscada = false; pintarResultado(); });
        $id('cFuente').addEventListener('change', function () { if (buscada) buscar(); });
        $id('btnBuscar').addEventListener('click', buscar);
        $id('resultado').addEventListener('click', function (e) {
            var f = e.target.closest('.fuente'); if (!f || !editable()) return;
            $id('cFuente').value = f.getAttribute('data-f'); buscar();
        });
        $id('resultado').addEventListener('change', function (e) {
            var i = e.target.closest('.in-clave'); if (!i) return;
            var r = m.Renglones[parseInt(i.closest('.renglon-card').getAttribute('data-r'), 10)];
            var c = r.Claves[parseInt(i.getAttribute('data-c'), 10)];
            c.Importe = Math.max(0, num(i.value));
            recalcularLocal(); pintarResultado();
        });
        $id('btnGuardar').addEventListener('click', function () { guardar(false); });
        $id('btnRegistrar').addEventListener('click', function () { guardar(true); });
        $id('btnEliminar').addEventListener('click', eliminar);
        $id('btnCancelar').addEventListener('click', cancelar);

        var id = parseInt(new URLSearchParams(location.search).get('id'), 10);
        cargarEjercicios().then(function () {
            if (id) return abrir(id);
            return cargarFuentes().then(function () {
                // Ministraciones.aspx puede mandar el enlace y el mes desde el resumen del mes
                var q = new URLSearchParams(location.search), pre = q.get('enlace');
                m = null; pintarTodo();
                if (q.get('mes')) $id('cMes').value = q.get('mes');
                if (pre) {
                    var v = pre.split('|'), tr = document.querySelector('#filasRenglones tr');
                    SEGS.forEach(function (s, k) { tr.querySelector('[data-s="' + s[0] + '"]').value = v[k] || ''; });
                    ponerFondo(tr, true);
                }
            });
        });
    }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init); else init();
})();
