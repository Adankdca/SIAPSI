/* =====================================================================================
   SIAP · TablaDinamica: tabla dinámica tipo Excel para los reportes.
   - Campos: se activan o desactivan y se ordenan (▲▼); el orden es el de agrupación.
   - Valores: importes que se suman (se activan o desactivan).
   - Filtros por campo como en Excel (lista de valores con casillas y buscador), aunque el campo no esté activo.
   - Subtotales por grupo, total general, contraer/expandir grupos.
   - tabla(): la tabla tal como se ve, para exportar a Excel (servidor) o PDF (jsPDF).
   Uso:  var td = new TablaDinamica({ panel, tabla, campos:[{k,t,ordenK}], valores:[{k,t}], activos:[k], valoresActivos:[k], alCambiar });
         td.datos(filas);
   ===================================================================================== */
(function () {
    'use strict';
    var BLANCO = '(en blanco)';
    var mx = new Intl.NumberFormat('es-MX', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function num(v) { return Math.round((Number(v) || 0) * 100) / 100; }

    function TablaDinamica(o) {
        this.o = o;
        this.campos = o.campos;
        this.valores = o.valores;
        this.activos = (o.activos || []).slice();
        this.valOn = (o.valoresActivos || o.valores.map(function (v) { return v.k; })).slice();
        this.filtros = {};          // campo → { valor: true } excluidos
        this.subtotales = true;
        this.sinSubtotal = Object.assign({}, o.sinSubtotal || {});   // campo → true: ese nivel no lleva "Total ..." 
        this.colapsados = {};       // ruta del grupo → true
        this.filas = [];
        this.salida = [];
        this._pintarPanel();
        var self = this;
        o.tabla.addEventListener('click', function (e) {
            var b = e.target.closest('[data-ruta]');
            if (b) { var r = b.getAttribute('data-ruta'); if (self.colapsados[r]) delete self.colapsados[r]; else self.colapsados[r] = true; self.pintar(); return; }
            var f = e.target.closest('[data-filtro]');
            if (f) { e.stopPropagation(); self._abrirFiltro(f.getAttribute('data-filtro'), f); }
        });
        document.addEventListener('click', function (e) {
            if (self._pop && !self._pop.contains(e.target) && !e.target.closest('[data-filtro]')) self._cerrarFiltro();
        });
    }

    var P = TablaDinamica.prototype;

    P.campo = function (k) { return this.campos.filter(function (c) { return c.k === k; })[0]; };
    P.valorDe = function (fila, k) { var v = fila[k]; return v == null || v === '' ? BLANCO : String(v); };

    /** Orden de los valores de un campo: por su ordenK (p. ej. el número del mes) o alfabético; "(en blanco)" al final. */
    P._comparador = function (k) {
        var c = this.campo(k), self = this, rango = {};
        if (c && c.ordenK) this.filas.forEach(function (f) { rango[self.valorDe(f, k)] = f[c.ordenK]; });
        return function (a, b) {
            if (a === b) return 0;
            if (a === BLANCO) return 1; if (b === BLANCO) return -1;
            if (c && c.ordenK) return (rango[a] || 0) - (rango[b] || 0);
            return a.localeCompare(b, 'es', { numeric: true });
        };
    };

    P.datos = function (filas) { this.filas = filas || []; this.colapsados = {}; this.pintar(); };
    P.estado = function () { return { activos: this.activos, valOn: this.valOn, filtros: this.filtros, subtotales: this.subtotales, sinSubtotal: this.sinSubtotal }; };
    P.ponerEstado = function (e) {
        if (!e) return;
        var self = this, ks = this.campos.map(function (c) { return c.k; }), vs = this.valores.map(function (v) { return v.k; });
        if (e.activos) this.activos = e.activos.filter(function (k) { return ks.indexOf(k) >= 0; });
        if (e.valOn) this.valOn = e.valOn.filter(function (k) { return vs.indexOf(k) >= 0; });
        if (e.filtros) { this.filtros = {}; Object.keys(e.filtros).forEach(function (k) { if (ks.indexOf(k) >= 0) self.filtros[k] = e.filtros[k]; }); }
        if (typeof e.subtotales === 'boolean') this.subtotales = e.subtotales;
        if (e.sinSubtotal) this.sinSubtotal = Object.assign({}, e.sinSubtotal);
        this._pintarPanel();
    };

    /** Filas que pasan los filtros (opcional: sin contar el filtro de un campo, para su lista de valores). */
    P.filtradas = function (salvo) {
        var self = this, ks = Object.keys(this.filtros).filter(function (k) { return k !== salvo && Object.keys(self.filtros[k]).length; });
        if (!ks.length) return this.filas;
        return this.filas.filter(function (f) { return ks.every(function (k) { return !self.filtros[k][self.valorDe(f, k)]; }); });
    };

    // ------------------------------------------------------------------ panel de campos
    P._pintarPanel = function () {
        var self = this, h = '<div class="td-sec">Campos <span class="td-ayuda">(marque los que quiere ver; ▲▼ cambia el orden de agrupación)</span></div><ul class="td-campos">';
        var orden = this.activos.concat(this.campos.map(function (c) { return c.k; }).filter(function (k) { return self.activos.indexOf(k) < 0; }));
        orden.forEach(function (k) {
            var c = self.campo(k), on = self.activos.indexOf(k) >= 0, i = self.activos.indexOf(k), nf = Object.keys(self.filtros[k] || {}).length;
            h += '<li class="' + (on ? 'on' : '') + '"><label><input type="checkbox" data-campo="' + k + '"' + (on ? ' checked' : '') + '> ' + (on ? '<b class="td-n">' + (i + 1) + '</b>' : '') + esc(c.t) + '</label>' +
                '<span class="td-acc">' + (on && i < self.activos.length - 1 ? '<button type="button" class="td-sig' + (self.sinSubtotal[k] ? '' : ' activo') + '" data-subt="' + k + '" title="' + (self.sinSubtotal[k] ? 'Poner' : 'Quitar') + ' el subtotal de ' + esc(c.t) + '">Σ</button>' : '') +
                (on ? '<button type="button" data-sube="' + k + '" title="Subir"' + (i === 0 ? ' disabled' : '') + '>▲</button><button type="button" data-baja="' + k + '" title="Bajar"' + (i === self.activos.length - 1 ? ' disabled' : '') + '>▼</button>' : '') +
                '<button type="button" class="td-emb' + (nf ? ' activo' : '') + '" data-filtro="' + k + '" title="Filtrar ' + esc(c.t) + '"><i class="fa-solid fa-filter"></i>' + (nf ? '<sup>' + nf + '</sup>' : '') + '</button></span></li>';
        });
        h += '</ul><div class="td-sec">Valores</div><ul class="td-campos">';
        this.valores.forEach(function (v) {
            var on = self.valOn.indexOf(v.k) >= 0;
            h += '<li class="' + (on ? 'on' : '') + '"><label title="' + esc(v.tip || '') + '"><input type="checkbox" data-valor="' + v.k + '"' + (on ? ' checked' : '') + '> Suma de ' + esc(v.t.toLowerCase()) + '</label></li>';
        });
        h += '</ul><div class="td-sec">Opciones</div>' +
            '<div class="form-check form-switch mb-1"><input class="form-check-input" type="checkbox" id="tdSub"' + (this.subtotales ? ' checked' : '') + '><label class="form-check-label text-xs" for="tdSub">Subtotales por grupo (Σ en cada campo)</label></div>' +
            '<div class="d-flex gap-1 mt-2"><button type="button" class="btn btn-xs btn-outline-secondary mb-0" id="tdExp">Expandir todo</button>' +
            '<button type="button" class="btn btn-xs btn-outline-secondary mb-0" id="tdCon">Contraer al 1er nivel</button></div>' +
            '<button type="button" class="btn btn-xs btn-link text-danger mb-0 px-0 mt-1" id="tdQuitar"' + (Object.keys(this.filtros).some(function (k) { return Object.keys(self.filtros[k]).length; }) ? '' : ' hidden') + '>Quitar todos los filtros</button>';
        var p = this.o.panel; p.innerHTML = h;
        p.querySelectorAll('[data-campo]').forEach(function (x) {
            x.onchange = function () {
                var k = x.getAttribute('data-campo');
                if (x.checked) self.activos.push(k); else self.activos = self.activos.filter(function (a) { return a !== k; });
                self.colapsados = {}; self._pintarPanel(); self.pintar();
            };
        });
        p.querySelectorAll('[data-valor]').forEach(function (x) {
            x.onchange = function () {
                var k = x.getAttribute('data-valor');
                if (x.checked) self.valOn = self.valores.map(function (v) { return v.k; }).filter(function (v) { return v === k || self.valOn.indexOf(v) >= 0; });
                else self.valOn = self.valOn.filter(function (v) { return v !== k; });
                self._pintarPanel(); self.pintar();
            };
        });
        p.querySelectorAll('[data-sube],[data-baja]').forEach(function (b) {
            b.onclick = function () {
                var k = b.getAttribute('data-sube') || b.getAttribute('data-baja'), i = self.activos.indexOf(k), j = b.hasAttribute('data-sube') ? i - 1 : i + 1;
                if (j < 0 || j >= self.activos.length) return;
                self.activos[i] = self.activos[j]; self.activos[j] = k; self.colapsados = {}; self._pintarPanel(); self.pintar();
            };
        });
        p.querySelectorAll('[data-subt]').forEach(function (b) {
            b.onclick = function () { var k = b.getAttribute('data-subt'); if (self.sinSubtotal[k]) delete self.sinSubtotal[k]; else self.sinSubtotal[k] = true; self._pintarPanel(); self.pintar(); };
        });
        p.querySelectorAll('[data-filtro]').forEach(function (b) { b.onclick = function (e) { e.stopPropagation(); self._abrirFiltro(b.getAttribute('data-filtro'), b); }; });
        p.querySelector('#tdSub').onchange = function () { self.subtotales = this.checked; self.pintar(); };
        p.querySelector('#tdExp').onclick = function () { self.colapsados = {}; self.pintar(); };
        p.querySelector('#tdCon').onclick = function () { self._contraerPrimerNivel(); };
        p.querySelector('#tdQuitar').onclick = function () { self.filtros = {}; self._pintarPanel(); self.pintar(); };
    };

    P._contraerPrimerNivel = function () {
        if (this.activos.length < 2) return;
        var self = this, k = this.activos[0], vals = {};
        this.filtradas().forEach(function (f) { vals[self.valorDe(f, k)] = 1; });
        this.colapsados = {};
        Object.keys(vals).forEach(function (v) { self.colapsados['\u0001' + v] = true; });
        this.pintar();
    };

    // ------------------------------------------------------------------ filtro tipo Excel
    P._abrirFiltro = function (k, ancla) {
        this._cerrarFiltro();
        var self = this, c = this.campo(k), cmp = this._comparador(k), vals = {};
        this.filtradas(k).forEach(function (f) { vals[self.valorDe(f, k)] = 1; });
        Object.keys(this.filtros[k] || {}).forEach(function (v) { vals[v] = 1; });
        var lista = Object.keys(vals).sort(cmp), ex = Object.assign({}, this.filtros[k] || {});
        var pop = document.createElement('div');
        pop.className = 'td-pop';
        pop.innerHTML = '<div class="td-pop-t">' + esc(c.t) + '</div>' +
            '<div class="d-flex gap-1 mb-1"><button type="button" class="btn btn-xs btn-outline-secondary mb-0" data-ord="1">A→Z</button></div>' +
            '<input type="search" class="form-control form-control-sm mb-1" placeholder="Buscar…">' +
            '<label class="td-todo"><input type="checkbox"> (Seleccionar todo)</label><div class="td-lista"></div>' +
            '<div class="d-flex justify-content-between gap-1 mt-2"><button type="button" class="btn btn-xs btn-link text-danger mb-0 px-0" data-q>Quitar filtro</button>' +
            '<span><button type="button" class="btn btn-xs btn-outline-secondary mb-0" data-c>Cancelar</button> <button type="button" class="btn btn-xs btn-guinda mb-0" data-a>Aceptar</button></span></div>';
        document.body.appendChild(pop);
        var r = ancla.getBoundingClientRect();
        pop.style.top = (window.scrollY + r.bottom + 4) + 'px';
        pop.style.left = Math.max(8, Math.min(window.scrollX + r.left, window.scrollX + document.documentElement.clientWidth - 300)) + 'px';
        var cont = pop.querySelector('.td-lista'), buscar = pop.querySelector('input[type=search]'), todo = pop.querySelector('.td-todo input');
        function visibles() { var q = buscar.value.trim().toLowerCase(); return lista.filter(function (v) { return !q || v.toLowerCase().indexOf(q) >= 0; }); }
        function pintarLista() {
            var vs = visibles();
            cont.innerHTML = vs.map(function (v, i) { return '<label><input type="checkbox" data-i="' + lista.indexOf(v) + '"' + (ex[v] ? '' : ' checked') + '> ' + esc(v) + '</label>'; }).join('') ||
                '<div class="text-xs text-muted p-1">Sin coincidencias</div>';
            todo.checked = vs.length > 0 && vs.every(function (v) { return !ex[v]; });
            todo.indeterminate = !todo.checked && vs.some(function (v) { return !ex[v]; });
        }
        cont.addEventListener('change', function (e) { var v = lista[+e.target.getAttribute('data-i')]; if (e.target.checked) delete ex[v]; else ex[v] = true; pintarLista(); });
        todo.onchange = function () { visibles().forEach(function (v) { if (todo.checked) delete ex[v]; else ex[v] = true; }); pintarLista(); };
        buscar.oninput = pintarLista;
        pop.querySelector('[data-ord]').onclick = function () { lista.reverse(); this.textContent = this.textContent === 'A→Z' ? 'Z→A' : 'A→Z'; pintarLista(); };
        pop.querySelector('[data-c]').onclick = function () { self._cerrarFiltro(); };
        pop.querySelector('[data-q]').onclick = function () { delete self.filtros[k]; self._cerrarFiltro(); self._pintarPanel(); self.pintar(); };
        pop.querySelector('[data-a]').onclick = function () {
            if (Object.keys(ex).length >= lista.length) { alert('Deje marcado al menos un valor.'); return; }
            if (Object.keys(ex).length) self.filtros[k] = ex; else delete self.filtros[k];
            self._cerrarFiltro(); self.colapsados = {}; self._pintarPanel(); self.pintar();
        };
        pintarLista(); buscar.focus();
        this._pop = pop;
    };
    P._cerrarFiltro = function () { if (this._pop) { this._pop.remove(); this._pop = null; } };

    // ------------------------------------------------------------------ armado de la tabla
    /** La tabla tal como se ve: [{ Tipo:'d'|'s'|'t', Nivel, Celdas:[...], Importes:[...], ruta, colapsado }] */
    P.armar = function () {
        var self = this, A = this.activos, V = this.valOn, out = [];
        var filas = this.filtradas();
        function sumar(rs) { return V.map(function (k) { return num(rs.reduce(function (t, f) { return t + (Number(f[k]) || 0); }, 0)); }); }
        function vacias() { return A.map(function () { return ''; }); }
        function grupo(rs, nivel, ruta) {
            var k = A[nivel], g = {}, cmp = self._comparador(k);
            rs.forEach(function (f) { var v = self.valorDe(f, k); (g[v] = g[v] || []).push(f); });
            Object.keys(g).sort(cmp).forEach(function (v) {
                var sub = g[v], r = ruta + '\u0001' + v, ini = out.length, ultimo = nivel === A.length - 1;
                if (ultimo) {
                    var c = vacias(); c[nivel] = v;
                    out.push({ Tipo: 'd', Nivel: nivel, Celdas: c, Importes: sumar(sub), n: sub.length });
                } else if (self.colapsados[r]) {
                    var cc = vacias(); cc[nivel] = v;
                    out.push({ Tipo: 's', Nivel: nivel, Celdas: cc, Importes: sumar(sub), ruta: r, colapsado: true, n: sub.length });
                    return;
                } else {
                    grupo(sub, nivel + 1, r);
                    out[ini].Celdas[nivel] = v; out[ini].ruta0 = out[ini].ruta0 || {}; out[ini].ruta0[nivel] = r;
                    if (self.subtotales && !self.sinSubtotal[k]) { var ct = vacias(); ct[nivel] = 'Total ' + v; out.push({ Tipo: 's', Nivel: nivel, Celdas: ct, Importes: sumar(sub), n: sub.length }); }
                }
            });
        }
        if (A.length && filas.length) grupo(filas, 0, '');
        var t = vacias(); if (t.length) t[0] = 'Total general'; else t = ['Total general'];
        out.push({ Tipo: 't', Nivel: 0, Celdas: t, Importes: sumar(filas), n: filas.length });
        this.salida = out;
        return out;
    };

    P.pintar = function () {
        var self = this, A = this.activos, V = this.valOn, out = this.armar(), t = this.o.tabla;
        var cab = A.map(function (k) {
            var nf = Object.keys(self.filtros[k] || {}).length;
            return '<th>' + esc(self.campo(k).t) + ' <button type="button" class="td-emb' + (nf ? ' activo' : '') + '" data-filtro="' + k + '" title="Filtrar"><i class="fa-solid fa-' + (nf ? 'filter' : 'caret-down') + '"></i></button></th>';
        }).join('') + V.map(function (k) { var v = self.valores.filter(function (x) { return x.k === k; })[0]; return '<th class="num">Suma de ' + esc(v.t.toLowerCase()) + '</th>'; }).join('');
        if (!A.length) cab = '<th></th>' + cab;
        var cuerpo = out.map(function (r) {
            var cls = r.Tipo === 'd' ? '' : r.Tipo === 's' ? 'td-st n' + r.Nivel : 'td-tg';
            var celdas = (A.length ? r.Celdas : r.Celdas.slice(0, 1)).map(function (c, i) {
                var btn = '';
                if (r.colapsado && i === r.Nivel) btn = '<button type="button" class="td-mas" data-ruta="' + esc(r.ruta) + '" title="Expandir">+</button>';
                else if (r.ruta0 && r.ruta0[i] && c) btn = '<button type="button" class="td-mas" data-ruta="' + esc(r.ruta0[i]) + '" title="Contraer">−</button>';
                return '<td class="txt' + (self.campo(A[i]) && /clave/i.test(self.campo(A[i]).t) ? ' mono' : '') + '">' + btn + esc(c) + '</td>';
            }).join('');
            var imp = r.Importes.map(function (v) { return '<td class="num' + (v < 0 ? ' neg' : '') + (v === 0 ? ' cero' : '') + '">' + mx.format(v) + '</td>'; }).join('');
            return '<tr class="' + cls + '">' + celdas + imp + '</tr>';
        }).join('');
        t.innerHTML = '<thead><tr>' + cab + '</tr></thead><tbody>' + cuerpo + '</tbody>';
        if (this.o.alCambiar) this.o.alCambiar(this);
    };

    /** Texto de los filtros aplicados, para el encabezado de Excel y PDF. */
    P.textoFiltros = function () {
        var self = this, partes = [];
        Object.keys(this.filtros).forEach(function (k) {
            var ex = Object.keys(self.filtros[k] || {}); if (!ex.length) return;
            var vals = {}; self.filas.forEach(function (f) { vals[self.valorDe(f, k)] = 1; });
            var si = Object.keys(vals).filter(function (v) { return !self.filtros[k][v]; }).sort(self._comparador(k));
            partes.push(self.campo(k).t + ': ' + (si.length <= 6 ? si.join(', ') : si.slice(0, 6).join(', ') + ' y ' + (si.length - 6) + ' más'));
        });
        return partes.join(' · ');
    };

    /** La tabla para exportar (mismo formato que ReporteTablaDto del servidor). */
    P.tabla = function (titulo, subtitulo, hoja) {
        var self = this;
        var A = this.activos.length ? this.activos : null;
        return {
            Titulo: titulo, Subtitulo: subtitulo, Hoja: hoja || titulo,
            Campos: A ? A.map(function (k) { return self.campo(k).t; }) : [''],
            Valores: this.valOn.map(function (k) { return 'Suma de ' + self.valores.filter(function (x) { return x.k === k; })[0].t.toLowerCase(); }),
            Filas: this.salida.map(function (r) { return { Tipo: r.Tipo, Nivel: r.Nivel, Celdas: A ? r.Celdas : r.Celdas.slice(0, 1), Importes: r.Importes }; })
        };
    };

    /** PDF con jsPDF + autotable: horizontal, encabezados en cada página, subtotales y total resaltados. */
    TablaDinamica.pdf = function (t, archivo, usuario) {
        var jsPDF = window.jspdf && window.jspdf.jsPDF;
        if (!jsPDF) { alert('No se cargó la librería de PDF.'); return; }
        var doc = new jsPDF({ orientation: 'landscape', unit: 'pt', format: 'letter' });
        var W = doc.internal.pageSize.getWidth();
        var nC = t.Campos.length;
        doc.setFont('helvetica', 'bold'); doc.setFontSize(9); doc.setTextColor(159, 34, 65);
        doc.text('SECRETARÍA DE INFRAESTRUCTURA · SIAP', 36, 34);
        doc.setFontSize(13); doc.setTextColor(31, 42, 46); doc.text((t.Titulo || '').toUpperCase(), 36, 52);
        doc.setFont('helvetica', 'italic'); doc.setFontSize(8); doc.setTextColor(95, 107, 112);
        var sub = doc.splitTextToSize((t.Subtitulo || '') + (usuario ? '  ·  Generó: ' + usuario : '') + '  ·  ' + new Date().toLocaleString('es-MX'), W - 72);
        doc.text(sub, 36, 66);
        var body = t.Filas.map(function (r) {
            return r.Celdas.map(function (c) { return { content: c || '' }; }).concat(r.Importes.map(function (v) { return { content: mx.format(v || 0), styles: { halign: 'right', textColor: v < 0 ? [179, 18, 47] : [31, 42, 46] } }; }))
                .map(function (cel) { if (r.Tipo !== 'd') { cel.styles = Object.assign({}, cel.styles || {}, { fontStyle: 'bold', fillColor: r.Tipo === 't' ? [248, 245, 239] : [238, 244, 242] }); } return cel; });
        });
        var colStyles = {};
        t.Campos.forEach(function (c, i) { if (/clave/i.test(c)) colStyles[i] = { font: 'courier', fontSize: 6, cellWidth: 232 }; });
        t.Valores.forEach(function (v, i) { colStyles[nC + i] = { halign: 'right', cellWidth: 78 }; });
        doc.autoTable({
            head: [t.Campos.map(function (c) { return c.toUpperCase(); }).concat(t.Valores.map(function (v) { return { content: v.toUpperCase(), styles: { halign: 'right' } }; }))],
            body: body, startY: 66 + sub.length * 10 + 6, margin: { left: 30, right: 30, bottom: 36 },
            styles: { fontSize: 7.5, cellPadding: 3, lineColor: [235, 231, 224], lineWidth: 0.4, textColor: [31, 42, 46], overflow: 'linebreak' },
            headStyles: { fillColor: [159, 34, 65], textColor: 255, fontStyle: 'bold', fontSize: 7 },
            columnStyles: colStyles, theme: 'grid',
            didDrawPage: function () {
                var n = doc.internal.getNumberOfPages();
                doc.setFont('helvetica', 'normal'); doc.setFontSize(7); doc.setTextColor(120);
                doc.text(t.Titulo || '', 30, doc.internal.pageSize.getHeight() - 18);
                doc.text('Página ' + n, W - 30, doc.internal.pageSize.getHeight() - 18, { align: 'right' });
            }
        });
        doc.save(archivo || 'Reporte.pdf');
    };

    window.TablaDinamica = TablaDinamica;
})();
