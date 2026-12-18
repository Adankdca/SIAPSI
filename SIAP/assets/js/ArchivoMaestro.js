/* =====================================================================================
   SIAP · Archivo maestro (presupuestocalendarizado)
   Tablero: filtros por segmento → indicadores, calendario mensual, "dónde está el recurso",
   tabla por clave (orden, páginas, meses opcionales, totales del filtro) y exportación a Excel
   de exactamente lo que se está viendo.
   ===================================================================================== */
(function () {
    'use strict';
    var API = 'api/presupuesto/';
    var mx = new Intl.NumberFormat('es-MX', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    var mxCorto = new Intl.NumberFormat('es-MX', { maximumFractionDigits: 1 });
    var MESES = ['Enero', 'Febrero', 'Marzo', 'Abril', 'Mayo', 'Junio', 'Julio', 'Agosto', 'Septiembre', 'Octubre', 'Noviembre', 'Diciembre'];
    var SEGS = ['UR', 'PP', 'PF', 'FF', 'OG', 'MPIO'];
    var NOMBRE_CORTO = { UR: 'Unidad resp.', PP: 'Programa', PF: 'Prog. fondo', FF: 'Fuente', OG: 'Obj. gasto', MPIO: 'Municipio' };
    var GUINDA = '#9F2241', GUINDA_CLARO = '#d9a3b1', TINTA = '#1f2a2e', TINTA2 = '#5f6b70', REJILLA = '#efece6';

    // Columnas de la tabla: k = campo, t = título, g = grupo (para color del encabezado), m = es mes
    // Orden: Aprobado, Modificado, Aumentos, Disminuciones, Por liberar, Liberado, (meses), Ministrado, Por ministrar,
    //        Comprometido, Devengado, Pagado, Disponibilidad, Economías
    var COLS = [{ k: 'ClavePresupuestal', t: 'Clave presupuestal', txt: true }, { k: 'Aprobado', t: 'Aprobado' }, { k: 'Modificado', t: 'Modificado', fuerte: true },
        { k: 'Aumentos', t: 'Aumentos' }, { k: 'Disminuciones', t: 'Disminuciones' }, { k: 'PorLiberar', t: 'Por liberar' }, { k: 'Liberado', t: 'Liberado' }]
        .concat(MESES.map(function (m) { return { k: m, t: m, m: true, g: 'g-mes' }; }))
        .concat([{ k: 'Ministrado', t: 'Ministrado', g: 'g-ejer' }, { k: 'PorMinistrar', t: 'Por ministrar', g: 'g-ejer' }, { k: 'Comprometido', t: 'Comprometido', g: 'g-ejer' },
            { k: 'Devengado', t: 'Devengado', g: 'g-ejer' }, { k: 'Pagado', t: 'Pagado', g: 'g-ejer' },
            { k: 'Disponibilidad', t: 'Disponibilidad', g: 'g-ejer', fuerte: true, tip: 'Ministrado − devengado' }, { k: 'Economias', t: 'Economías', g: 'g-ejer' }]);

    var datos = null, filtradas = [], orden = { k: 'ClavePresupuestal', dir: 1 }, pagina = 1, segGraf = 'UR', grafMeses = null, grafTop = null, tTexto = null;

    function $id(id) { return document.getElementById(id); }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function n(v) { return Number(v) || 0; }
    function dinero(v) { return '$' + mx.format(n(v)); }
    function corto(v) {
        var a = Math.abs(n(v)), s = n(v) < 0 ? '−' : '';
        if (a >= 1e9) return s + '$' + mxCorto.format(a / 1e9) + ' mmd';
        if (a >= 1e6) return s + '$' + mxCorto.format(a / 1e6) + ' mdp';
        if (a >= 1e3) return s + '$' + mxCorto.format(a / 1e3) + ' mil';
        return a === 0 ? '$0' : s + '$' + mx.format(a);
    }
    function pct(a, b) { return b ? a / b * 100 : 0; }
    function fmtPct(p) { return mxCorto.format(p) + '%'; }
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

    // ------------------------------------------------------------------ carga
    function cargarEjercicios() {
        return api('GET', API + 'ejercicios').then(function (l) {
            var anios = (l || []).map(function (x) { return x.Anio; }), hoy = new Date().getFullYear();
            if (anios.indexOf(hoy) < 0) anios.unshift(hoy);
            anios.sort(function (a, b) { return b - a; });
            $id('fEjercicio').innerHTML = anios.map(function (x) { return '<option' + (x === hoy ? ' selected' : '') + '>' + x + '</option>'; }).join('');
        }).catch(function () { $id('fEjercicio').innerHTML = '<option>' + new Date().getFullYear() + '</option>'; });
    }

    function cargar() {
        $id('tabla').tBodies[0].innerHTML = '<tr><td class="vacio" colspan="30">Cargando el archivo maestro…</td></tr>';
        return api('GET', API + 'maestro?anio=' + $id('fEjercicio').value).then(function (d) {
            datos = d;
            datos.Filas.forEach(function (f) {
                f.Seg = f.Seg || {};
                f._neg = MESES.some(function (m) { return n(f[m]) < -0.004; }) || n(f.PorLiberar) < -0.004;
                f._nueva = n(f.Aprobado) === 0 && (n(f.Aumentos) !== 0 || n(f.Modificado) !== 0);
                f.MinistradoMeses = f.MinistradoMeses || [];
                f._cero = ['Aprobado', 'Modificado', 'Aumentos', 'Disminuciones', 'PorLiberar', 'Liberado', 'Ministrado', 'Comprometido', 'Devengado', 'Pagado', 'PorRecibir']
                    .every(function (k) { return Math.abs(n(f[k])) < 0.005; });
            });
            var c = new Date(d.FechaCorte);
            $id('corte').textContent = 'Ejercicio ' + d.Ejercicio + ' · corte ' + c.toLocaleDateString('es-MX') + ' ' + c.toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit' }) +
                ' · ' + d.Filas.length + ' claves';
            SEGS.forEach(function (s) { if (d.NombresSegmento && d.NombresSegmento[s]) $id('l' + s).title = d.NombresSegmento[s]; });
            llenarFiltros();
            aplicar();
        }).catch(function (e) {
            $id('tabla').tBodies[0].innerHTML = '<tr><td class="vacio" colspan="30">No se pudo leer el archivo maestro: ' + esc(e.message) + '</td></tr>';
            if (e.status === 403) alerta('warning', 'Sin permiso', esc(e.message));
        });
    }

    function descripcion(seg, valor) {
        var c = datos && datos.Catalogos && datos.Catalogos[seg];
        return c && c[valor] ? c[valor] : '';
    }

    // Las opciones de cada filtro salen de las claves del ejercicio, con su descripción del catálogo
    function llenarFiltros() {
        document.querySelectorAll('.f-seg').forEach(function (sel) {
            var seg = sel.getAttribute('data-seg'), previo = sel.value, vistos = {};
            datos.Filas.forEach(function (f) { var v = f.Seg[seg]; if (v) vistos[v] = (vistos[v] || 0) + 1; });
            var vals = Object.keys(vistos).sort();
            sel.innerHTML = '<option value="">Todos</option>' + vals.map(function (v) {
                var d = descripcion(seg, v);
                return '<option value="' + esc(v) + '"' + (v === previo ? ' selected' : '') + '>' + esc(v) + (d ? ' · ' + esc(d.length > 48 ? d.substring(0, 48) + '…' : d) : '') + '</option>';
            }).join('');
            sel.disabled = vals.length === 0;
        });
    }

    // ------------------------------------------------------------------ filtrado
    function filtrosActivos() {
        var f = {};
        document.querySelectorAll('.f-seg').forEach(function (s) { if (s.value) f[s.getAttribute('data-seg')] = s.value; });
        return f;
    }

    function aplicar() {
        if (!datos) return;
        var f = filtrosActivos(), txt = $id('fTexto').value.trim().toUpperCase().replace(/\s+/g, ''),
            conMovs = $id('fConMovs').checked, negs = $id('fNegativos').checked, sinCero = $id('fSinCero').checked;
        filtradas = datos.Filas.filter(function (r) {
            for (var s in f) if (r.Seg[s] !== f[s]) return false;
            if (txt && r.ClavePresupuestal.toUpperCase().replace(/\s+/g, '').indexOf(txt) < 0) return false;
            if (conMovs && !(n(r.Aumentos) || n(r.Disminuciones))) return false;
            if (negs && !r._neg) return false;
            if (sinCero && r._cero) return false;
            return true;
        });
        ordenar();
        pagina = 1;
        pintarChips(f);
        pintarKpis();
        pintarMeses();
        pintarTop();
        pintarTabla();
    }

    function pintarChips(f) {
        var h = Object.keys(f).map(function (s) {
            var d = descripcion(s, f[s]);
            return '<span class="chip-f" data-quitar="' + s + '" title="Quitar este filtro">' + esc(NOMBRE_CORTO[s] || s) + ': ' + esc(f[s]) + (d ? ' · ' + esc(d.length > 30 ? d.substring(0, 30) + '…' : d) : '') + ' ✕</span>';
        }).join('');
        $id('chips').innerHTML = h;
    }

    function suma(k, filas) { var t = 0; (filas || filtradas).forEach(function (r) { t += n(r[k]); }); return t; }

    // ------------------------------------------------------------------ indicadores
    function pintarKpis() {
        var T = {};
        ['Aprobado', 'Aumentos', 'Disminuciones', 'Modificado', 'PorLiberar', 'Liberado', 'Ministrado', 'Comprometido', 'Devengado', 'Pagado', 'Disponibilidad', 'Economias', 'PorRecibir']
            .forEach(function (k) { T[k] = suma(k); });
        var porMinistrar = T.Liberado - T.Ministrado;
        function kpi(col, acento, et, val, det, medidor, extra) {
            return '<div class="' + col + '"><div class="kpi ' + (extra || '') + '" style="--acento:' + acento + '">' +
                '<span class="et">' + et + (medidor != null ? '<span class="pct">' + fmtPct(medidor) + '</span>' : '') + '</span>' +
                '<span class="val" title="' + dinero(val) + '">' + dinero(val) + '</span>' +
                (det ? '<span class="det">' + det + '</span>' : '') +
                (medidor != null ? '<div class="medidor"><i style="width:' + Math.max(0, Math.min(100, medidor)).toFixed(1) + '%"></i></div>' : '') +
                '</div></div>';
        }
        var h = '';
        h += kpi('col-12 col-md-6 col-xl-3', GUINDA, 'Presupuesto modificado', T.Modificado,
            'Aprobado ' + corto(T.Aprobado) + ' · <span class="mas">+' + corto(T.Aumentos) + '</span> · <span class="menos">−' + corto(T.Disminuciones) + '</span>', null, 'hero');
        h += kpi('col-6 col-md-3 col-xl', '#235B4E', 'Liberado', T.Liberado, 'Por liberar ' + corto(T.PorLiberar), pct(T.Liberado, T.Modificado));
        h += kpi('col-6 col-md-3 col-xl', '#235B4E', 'Ministrado', T.Ministrado, 'Del liberado · por ministrar ' + corto(porMinistrar), pct(T.Ministrado, T.Liberado));
        h += kpi('col-6 col-md-3 col-xl', '#BC955C', 'Comprometido', T.Comprometido, 'Del modificado', pct(T.Comprometido, T.Modificado));
        h += kpi('col-6 col-md-3 col-xl', '#BC955C', 'Devengado', T.Devengado, 'Del modificado', pct(T.Devengado, T.Modificado));
        h += kpi('col-6 col-md-3 col-xl', '#BC955C', 'Pagado', T.Pagado, 'Del devengado', pct(T.Pagado, T.Devengado));
        h += kpi('col-6 col-md-6 col-xl', '#621132', 'Disponibilidad', T.Disponibilidad,
            'Ministrado − devengado · economías ' + corto(T.Economias) + (T.PorRecibir ? ' · por recibir ' + corto(T.PorRecibir) : ''), null);
        $id('kpis').innerHTML = h;
        if (datos.AdecuacionesEnTramite > 0 && T.PorRecibir) {
            $id('kpis').lastElementChild.querySelector('.kpi').title = datos.AdecuacionesEnTramite + ' adecuación(es) en trámite: lo por recibir se suma al registrarlas.';
        }
    }

    // ------------------------------------------------------------------ gráficas
    function opcionesBase() {
        return {
            responsive: true, maintainAspectRatio: false, animation: { duration: 250 },
            plugins: { legend: { display: false },
                tooltip: { backgroundColor: '#fff', titleColor: TINTA, bodyColor: TINTA, borderColor: '#ddd', borderWidth: 1, padding: 10, displayColors: false,
                    titleFont: { weight: '700' }, bodyFont: { family: 'inherit' } } }
        };
    }
    function ejeMoneda() {
        return { grid: { color: REJILLA, drawBorder: false }, ticks: { color: TINTA2, font: { size: 10 }, callback: function (v) { return corto(v); } } };
    }

    function pintarMeses() {
        if (typeof Chart === 'undefined') return;
        var vals = MESES.map(function (m) { return suma(m); }), hoy = new Date(), mesAct = n(datos.Ejercicio) === hoy.getFullYear() ? hoy.getMonth() : -1;
        var acum = [], a = 0; vals.forEach(function (v) { a += v; acum.push(a); });
        var minM = sumaMinMeses();
        var colores = vals.map(function (v, i) { return i === mesAct ? GUINDA : (i < mesAct ? '#b4697d' : GUINDA_CLARO); });
        var negativos = vals.filter(function (v) { return v < 0; }).length;
        $id('notaCal').innerHTML = 'Por liberar: <b>' + corto(suma('PorLiberar')) + '</b>' + (negativos ? ' · <span style="color:#b3122f;font-weight:700">' + negativos + ' mes(es) con total negativo</span>' : '');
        var cfg = opcionesBase();
        cfg.scales = { x: { grid: { display: false }, ticks: { color: TINTA2, font: { size: 10 } } }, y: ejeMoneda() };
        cfg.plugins.tooltip.callbacks = {
            title: function (it) { return MESES[it[0].dataIndex]; },
            label: function (c) {
                var i = c.dataIndex;
                return ['Calendarizado: ' + dinero(vals[i]), 'Acumulado a ' + MESES[i].toLowerCase() + ': ' + dinero(acum[i]),
                        'Ministrado: ' + dinero(minM[i]) + (vals[i] > 0 ? ' (' + fmtPct(pct(minM[i], vals[i])) + ')' : ''),
                        'Por ministrar: ' + dinero(vals[i] - minM[i])];
            }
        };
        var data = { labels: MESES.map(function (m) { return m.substring(0, 3); }),
            datasets: [{ data: vals, backgroundColor: colores, hoverBackgroundColor: GUINDA, borderRadius: 4, borderSkipped: 'bottom', maxBarThickness: 34, categoryPercentage: .8, barPercentage: .9 }] };
        if (grafMeses) { grafMeses.data = data; grafMeses.options.plugins.tooltip.callbacks = cfg.plugins.tooltip.callbacks; grafMeses.update(); }
        else grafMeses = new Chart($id('grafMeses'), { type: 'bar', data: data, options: cfg });
    }

    function pintarTabs() {
        $id('segTabs').innerHTML = SEGS.map(function (s) {
            return '<button type="button" data-seg="' + s + '" class="' + (s === segGraf ? 'activo' : '') + '" title="' + esc((datos && datos.NombresSegmento && datos.NombresSegmento[s]) || '') + '">' + esc(NOMBRE_CORTO[s]) + '</button>';
        }).join('');
    }

    function pintarTop() {
        pintarTabs();
        if (typeof Chart === 'undefined') return;
        var grupos = {};
        filtradas.forEach(function (r) { var v = r.Seg[segGraf] || '(sin dato)'; grupos[v] = (grupos[v] || 0) + n(r.Modificado); });
        var lista = Object.keys(grupos).map(function (k) { return { k: k, v: grupos[k] }; }).sort(function (a, b) { return b.v - a.v; });
        var top = lista.slice(0, 10), resto = lista.slice(10).reduce(function (t, x) { return t + x.v; }, 0), total = lista.reduce(function (t, x) { return t + x.v; }, 0);
        if (resto) top.push({ k: 'Otros (' + (lista.length - 10) + ')', v: resto, otros: true });
        var etiquetas = top.map(function (x) { var d = descripcion(segGraf, x.k); return x.k + (d ? ' · ' + (d.length > 26 ? d.substring(0, 26) + '…' : d) : ''); });
        var cfg = opcionesBase();
        cfg.indexAxis = 'y';
        cfg.scales = { y: { grid: { display: false }, ticks: { color: TINTA, font: { size: 10 } } }, x: ejeMoneda() };
        cfg.plugins.tooltip.callbacks = {
            title: function (it) { var x = top[it[0].dataIndex]; return x.otros ? x.k : x.k + (descripcion(segGraf, x.k) ? ' · ' + descripcion(segGraf, x.k) : ''); },
            label: function (c) { var x = top[c.dataIndex]; return ['Modificado: ' + dinero(x.v), fmtPct(pct(x.v, total)) + ' del total filtrado', x.otros ? '' : 'Clic para filtrar'].filter(Boolean); }
        };
        cfg.onHover = function (ev, el) { ev.native.target.style.cursor = el.length && !top[el[0].index].otros ? 'pointer' : 'default'; };
        cfg.onClick = function (ev, el) {
            if (!el.length) return;
            var x = top[el[0].index]; if (x.otros || x.k === '(sin dato)') return;
            var sel = document.querySelector('.f-seg[data-seg="' + segGraf + '"]');
            if (sel) { sel.value = x.k; setTimeout(aplicar, 0); }   // fuera del evento de Chart.js: aplicar() redibuja esta gráfica
        };
        var data = { labels: etiquetas, datasets: [{ data: top.map(function (x) { return x.v; }), backgroundColor: top.map(function (x) { return x.otros ? '#c9c4bb' : GUINDA; }),
            hoverBackgroundColor: GUINDA_CLARO, borderRadius: 4, borderSkipped: 'left', maxBarThickness: 18 }] };
        if (grafTop) grafTop.destroy();
        grafTop = new Chart($id('grafTop'), { type: 'bar', data: data, options: cfg });
    }

    // ------------------------------------------------------------------ tabla
    function ordenar() {
        var k = orden.k, d = orden.dir;
        filtradas.sort(function (a, b) {
            var x = a[k], y = b[k];
            if (typeof x === 'string' || typeof y === 'string') return String(x || '').localeCompare(String(y || '')) * d;
            return (n(x) - n(y)) * d;
        });
    }

    function celda(c, v, minMeses) {
        var cls = 'num' + (c.m ? ' oculta-mes' : '') + (c.fuerte ? ' fuerte' : '');
        if (n(v) < -0.004) cls += ' neg'; else if (Math.abs(n(v)) < 0.005) cls += ' cero';
        var extra = '';
        // En los meses, debajo de lo calendarizado va lo ministrado de ese mes
        if (c.m && minMeses) {
            var mi = n(minMeses[MESES.indexOf(c.k)]);
            if (Math.abs(mi) >= 0.005) {
                var completo = Math.abs(mi - n(v)) < 0.005;
                extra = '<span class="min-mes' + (completo ? ' completo' : '') + '" title="Ministrado en ' + c.t.toLowerCase() + (completo ? ' (todo lo calendarizado)' : '') + '">min ' + mx.format(mi) + '</span>';
            }
        }
        return '<td class="' + cls + '">' + (n(v) < 0 ? '−' + mx.format(-n(v)) : mx.format(n(v))) + extra + '</td>';
    }
    /** Suma por mes de lo ministrado de las claves filtradas. */
    function sumaMinMeses() {
        var t = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        filtradas.forEach(function (r) { (r.MinistradoMeses || []).forEach(function (v, i) { t[i] += n(v); }); });
        return t;
    }

    function pintarTabla() {
        var t = $id('tabla');
        t.classList.toggle('con-meses', $id('verMeses').checked);
        t.tHead.innerHTML = '<tr>' + COLS.map(function (c) {
            var fl = orden.k === c.k ? '<span class="flecha">' + (orden.dir > 0 ? '▲' : '▼') + '</span>' : '';
            return '<th data-k="' + c.k + '" class="' + (c.txt ? 'clave' : 'num') + (c.m ? ' oculta-mes' : '') + (c.g ? ' ' + c.g : '') + '" title="' + (c.tip ? c.tip + ' · ' : '') + 'Ordenar por ' + c.t + '">' + c.t + fl + '</th>';
        }).join('') + '</tr>';

        var pp = parseInt($id('porPagina').value, 10), paginas = pp ? Math.max(1, Math.ceil(filtradas.length / pp)) : 1;
        if (pagina > paginas) pagina = paginas;
        var vista = pp ? filtradas.slice((pagina - 1) * pp, pagina * pp) : filtradas;
        if (!vista.length) {
            t.tBodies[0].innerHTML = '<tr><td class="vacio" colspan="30">No hay claves con estos filtros.</td></tr>';
        } else {
            t.tBodies[0].innerHTML = vista.map(function (r) {
                var etq = (r._nueva ? '<span class="etq nueva" title="Clave creada por adecuación (sin aprobado inicial)">NUEVA</span>' : '') +
                          (n(r.PorRecibir) ? '<span class="etq tram" title="Por recibir al registrar adecuaciones en trámite: ' + dinero(r.PorRecibir) + '">POR RECIBIR</span>' : '');
                return '<tr><td class="clave mono"><a href="DetalleClave.aspx?clave=' + encodeURIComponent(r.ClavePresupuestal) + '" target="_blank" rel="opener" title="Ver el detalle de la clave">' +
                    esc(r.ClavePresupuestal) + '</a>' + etq + '</td>' +
                    COLS.slice(1).map(function (c) { return celda(c, r[c.k], r.MinistradoMeses); }).join('') + '</tr>';
            }).join('');
        }
        // Pie: totales de TODAS las claves filtradas
        var minTot = sumaMinMeses();
        t.tFoot.innerHTML = '<tr><td class="clave">TOTAL · ' + filtradas.length + ' claves</td>' + COLS.slice(1).map(function (c) { return celda(c, suma(c.k), minTot); }).join('') + '</tr>';

        $id('cuenta').textContent = filtradas.length === datos.Filas.length ? filtradas.length + ' claves'
            : filtradas.length + ' de ' + datos.Filas.length + ' claves (filtradas)';
        var desde = filtradas.length ? (pp ? (pagina - 1) * pp + 1 : 1) : 0, hasta = pp ? Math.min(pagina * pp, filtradas.length) : filtradas.length;
        $id('paginador').innerHTML = '<span>' + desde + '–' + hasta + ' de ' + filtradas.length + '</span>' +
            (paginas > 1 ? '<button class="btn btn-outline-secondary" data-p="1" ' + (pagina === 1 ? 'disabled' : '') + '>«</button>' +
                '<button class="btn btn-outline-secondary" data-p="' + (pagina - 1) + '" ' + (pagina === 1 ? 'disabled' : '') + '>‹</button>' +
                '<span>Página ' + pagina + ' de ' + paginas + '</span>' +
                '<button class="btn btn-outline-secondary" data-p="' + (pagina + 1) + '" ' + (pagina === paginas ? 'disabled' : '') + '>›</button>' +
                '<button class="btn btn-outline-secondary" data-p="' + paginas + '" ' + (pagina === paginas ? 'disabled' : '') + '>»</button>' : '');
    }

    // ------------------------------------------------------------------ Excel
    function textoFiltros() {
        var f = filtrosActivos(), partes = Object.keys(f).map(function (s) { return s + ' ' + f[s]; });
        if ($id('fTexto').value.trim()) partes.push('clave contiene "' + $id('fTexto').value.trim() + '"');
        if ($id('fConMovs').checked) partes.push('solo con adecuaciones');
        if ($id('fNegativos').checked) partes.push('solo con meses negativos');
        if ($id('fSinCero').checked) partes.push('sin claves en cero');
        return partes.join(', ');
    }

    function exportar() {
        if (!datos) return;
        if (!filtradas.length) { alerta('info', 'Nada que exportar', 'No hay claves con los filtros actuales.'); return; }
        esperando('Generando el Excel…');
        var todas = filtradas.length === datos.Filas.length;
        api('POST', API + 'maestro/excel', { Anio: datos.Ejercicio, Ids: todas ? [] : filtradas.map(function (r) { return r.Id; }), Filtros: textoFiltros() }, true)
            .then(function (blob) {
                var url = URL.createObjectURL(blob), a = document.createElement('a'), d = new Date();
                function p2(x) { return (x < 10 ? '0' : '') + x; }
                a.href = url; a.download = 'ArchivoMaestro_' + datos.Ejercicio + '_' + d.getFullYear() + p2(d.getMonth() + 1) + p2(d.getDate()) + '_' + p2(d.getHours()) + p2(d.getMinutes()) + '.xlsx';
                document.body.appendChild(a); a.click(); a.remove();
                setTimeout(function () { URL.revokeObjectURL(url); }, 4000);
                Swal.close();
            })
            .catch(function (e) { alerta('error', 'No se pudo generar el Excel', esc(e.message)); });
    }

    // ------------------------------------------------------------------ eventos
    function init() {
        document.querySelectorAll('.f-seg').forEach(function (s) { s.addEventListener('change', aplicar); });
        ['fConMovs', 'fNegativos', 'fSinCero'].forEach(function (id) { $id(id).addEventListener('change', aplicar); });
        $id('fTexto').addEventListener('input', function () { clearTimeout(tTexto); tTexto = setTimeout(aplicar, 250); });
        $id('fEjercicio').addEventListener('change', function () { document.querySelectorAll('.f-seg').forEach(function (s) { s.value = ''; }); cargar(); });
        $id('btnActualizar').addEventListener('click', cargar);
        $id('btnLimpiar').addEventListener('click', function () {
            document.querySelectorAll('.f-seg').forEach(function (s) { s.value = ''; });
            $id('fTexto').value = ''; $id('fConMovs').checked = false; $id('fNegativos').checked = false; $id('fSinCero').checked = true;
            aplicar();
        });
        $id('chips').addEventListener('click', function (e) {
            var c = e.target.closest('[data-quitar]'); if (!c) return;
            var sel = document.querySelector('.f-seg[data-seg="' + c.getAttribute('data-quitar') + '"]'); if (sel) { sel.value = ''; aplicar(); }
        });
        $id('segTabs').addEventListener('click', function (e) {
            var b = e.target.closest('button[data-seg]'); if (!b) return;
            segGraf = b.getAttribute('data-seg'); pintarTop();
        });
        $id('tabla').tHead.addEventListener('click', function (e) {
            var th = e.target.closest('th[data-k]'); if (!th) return;
            var k = th.getAttribute('data-k');
            orden = { k: k, dir: orden.k === k ? -orden.dir : (k === 'ClavePresupuestal' ? 1 : -1) };
            ordenar(); pagina = 1; pintarTabla();
        });
        $id('paginador').addEventListener('click', function (e) {
            var b = e.target.closest('[data-p]'); if (!b || b.disabled) return;
            pagina = parseInt(b.getAttribute('data-p'), 10); pintarTabla();
        });
        $id('porPagina').addEventListener('change', function () { pagina = 1; pintarTabla(); });
        $id('verMeses').addEventListener('change', function () { $id('tabla').classList.toggle('con-meses', this.checked); });
        $id('btnExcel').addEventListener('click', exportar);
        cargarEjercicios().then(cargar);
    }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init); else init();
})();
