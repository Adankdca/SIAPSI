using System;
using System.Collections.Generic;
using System.Linq;
using SIAP.Models;

namespace SIAP.Services.Adecuaciones
{
    /// <summary>Una afectación del kardex (presupuesto_afectaciones), sin base de datos.</summary>
    public class AfectacionRegistro
    {
        public int Id { get; set; }
        public int AdecuacionId { get; set; }
        public int PresupuestoId { get; set; }
        public string Etapa { get; set; }
        public string Estado { get; set; }
        public decimal[] V { get; set; } = new decimal[13];
        public decimal Aumentos { get; set; }
        public decimal Disminuciones { get; set; }
        public DateTime? FechaAplicacion { get; set; }
        public DateTime? FechaReversion { get; set; }
    }

    /// <summary>Cómo está hoy una clave.</summary>
    public class ClaveActual
    {
        public int Id { get; set; }
        public string Clave { get; set; }
        public decimal[] Meses { get; set; } = new decimal[13];
        public decimal Aprobado { get; set; }
        public decimal Aumentos { get; set; }
        public decimal Disminuciones { get; set; }
        public decimal Modificado { get { return Aprobado + Aumentos - Disminuciones; } }
    }

    /// <summary>
    /// Arma el detalle de lo que hizo una adecuación en cada clave: antes, cada movimiento y después.
    /// El "antes" y el "después" salen del kardex: el saldo de hoy menos lo que aplicaron (o revirtieron)
    /// las afectaciones posteriores. Por eso cuadran aunque después lleguen más adecuaciones a la clave.
    /// Una adecuación en formulación todavía no tiene afectaciones: se muestra lo que haría hoy.
    /// </summary>
    public static class AdecuacionKardex
    {
        private static string N(int mes) { return AdecuacionCalculo.NombreMes[mes]; }

        public static string Meses(IEnumerable<LineaCalendario> cal)
        {
            return string.Join(", ", cal.Select(l => l.MesDe == 0 ? "por liberar"
                : l.MesDe == l.MesAl ? N(l.MesDe).Substring(0, 3) : N(l.MesDe).Substring(0, 3) + "–" + N(l.MesAl).Substring(0, 3)));
        }

        public static string PapelTexto(Papel? p)
        {
            switch (p) { case Papel.Cede: return "CEDE"; case Papel.Recibe: return "RECIBE"; case Papel.Libera: return "LIBERA"; case Papel.Contraparte: return "CONTRAPARTE"; }
            return "NO VALIDO";
        }

        /// <param name="movimientos">Movimientos de la adecuación (con EsContraparte y PresupuestoId).</param>
        /// <param name="propias">Afectaciones de esta adecuación.</param>
        /// <param name="todas">Todas las afectaciones de las claves involucradas (incluye las propias).</param>
        /// <param name="actuales">Saldo de hoy de cada clave, por Id.</param>
        public static AfectacionesAdecuacionDto Construir(AdecuacionDetalleDto a, List<AfectacionRegistro> propias,
            List<AfectacionRegistro> todas, Dictionary<int, ClaveActual> actuales, Func<string, ClaveActual> actualPorClave)
        {
            var r = new AfectacionesAdecuacionDto { Adecuacion = a };
            string tipo = (a.TipoClave ?? "").ToUpperInvariant();
            foreach (var m in a.Movimientos)
            {
                m.Papel = m.EsContraparte ? Papel.Contraparte : AdecuacionCalculo.PapelDe(tipo, m.Operacion);
                var od = new OrigenDestinoDto { Secuencia = m.Secuencia, Clave = m.Clave, Papel = PapelTexto(m.Papel), Operacion = m.Operacion, Importe = m.Importe, Meses = Meses(m.Calendario) };
                if (m.Papel == Papel.Cede) r.Origen.Add(od);
                else if (m.Papel == Papel.Contraparte) r.Contraparte.Add(od);
                else r.Destino.Add(od);
            }

            var activos = a.Movimientos.Where(m => m.Papel.HasValue && m.Papel != Papel.Contraparte).ToList();
            r.EsProyeccion = propias.Count == 0;
            foreach (var g in activos.GroupBy(m => m.Clave, StringComparer.OrdinalIgnoreCase))
            {
                var c = new AfectacionClaveDetalleDto { Clave = g.Key, ClaveNueva = g.Any(m => m.EsClaveNueva) };
                foreach (var m in g) { var t = PapelTexto(m.Papel); if (!c.Papeles.Contains(t)) c.Papeles.Add(t); }
                c.Importe = g.Sum(m => m.Importe);
                int? pid = g.Select(m => m.PresupuestoId).FirstOrDefault(x => x.HasValue);
                ClaveActual hoy = null;
                if (pid.HasValue) actuales.TryGetValue(pid.Value, out hoy);
                if (hoy == null) hoy = actualPorClave(g.Key);
                c.PresupuestoId = hoy == null ? pid : hoy.Id;
                c.Existe = hoy != null;

                var mias = hoy == null ? new List<AfectacionRegistro>() : propias.Where(x => x.PresupuestoId == hoy.Id).OrderBy(x => x.Id).ToList();
                if (mias.Count == 0) Proyectar(c, g.ToList(), tipo, hoy, a.EstatusId);
                else Historia(c, mias, todas.Where(x => x.PresupuestoId == hoy.Id).ToList(), hoy, a);
                r.Claves.Add(c);
            }
            return r;
        }

        /// <summary>Sin afectaciones (formulación, o cancelada desde formulación): lo que haría hoy.</summary>
        private static void Proyectar(AfectacionClaveDetalleDto c, List<MovimientoAdecuacion> movs, string tipo, ClaveActual hoy, int estatus)
        {
            var baseV = hoy == null ? new decimal[13] : (decimal[])hoy.Meses.Clone();
            var sale = new decimal[13]; var entra = new decimal[13]; decimal aum = 0, dis = 0;
            foreach (var m in movs)
            {
                var e = AdecuacionCalculo.EfectoDe(m, tipo);
                for (int i = 0; i < 13; i++) { sale[i] += e.Sale[i]; entra[i] += e.Entra[i]; }
                aum += e.Aumentos; dis += e.Disminuciones;
            }
            c.Filas.Add(Fila(hoy == null ? "Hoy (la clave todavía no existe)" : "Hoy", "SALDO", null, null, baseV));
            if (sale.Any(v => v != 0)) c.Filas.Add(Fila("Saldría", "MOVIMIENTO", "SIN APLICAR", null, sale.Select(v => -v).ToArray()));
            if (entra.Any(v => v != 0)) c.Filas.Add(Fila("Entraría", "MOVIMIENTO", "SIN APLICAR", null, entra));
            c.Filas.Add(Fila("Quedaría", "PROYECTADO", null, null, Enumerable.Range(0, 13).Select(i => baseV[i] - sale[i] + entra[i]).ToArray()));
            c.Aumentos = aum; c.Disminuciones = dis;
            if (hoy != null) { c.ModificadoAntes = hoy.Modificado; c.ModificadoDespues = hoy.Modificado + aum - dis; }
            c.Nota = estatus == EstatusAdecuacion.Cancelada
                ? "Se canceló en formulación: nunca afectó la clave. Se muestra lo que habría hecho con el saldo de hoy."
                : "Todavía no afecta la clave: es lo que haría con el saldo de hoy.";
        }

        private class Evento { public DateTime T; public long Orden; public decimal[] V; public decimal M; public AfectacionRegistro A; public bool Reversion; }

        private static void Historia(AfectacionClaveDetalleDto c, List<AfectacionRegistro> mias, List<AfectacionRegistro> todas, ClaveActual hoy, AdecuacionDetalleDto a)
        {
            // Eventos de la clave en el orden en que pasaron: cada aplicación suma su delta y cada reversión lo resta
            var ev = new List<Evento>();
            foreach (var x in todas)
            {
                if (x.FechaAplicacion.HasValue)
                    ev.Add(new Evento { T = x.FechaAplicacion.Value, Orden = x.Id * 2L, V = x.V, M = x.Aumentos - x.Disminuciones, A = x });
                if (x.Estado == "REVERTIDO" && x.FechaReversion.HasValue)
                    ev.Add(new Evento { T = x.FechaReversion.Value, Orden = x.Id * 2L + 1, V = x.V.Select(v => -v).ToArray(), M = -(x.Aumentos - x.Disminuciones), A = x, Reversion = true });
            }
            ev = ev.OrderBy(e => e.T).ThenBy(e => e.Orden).ToList();
            // Saldo justo después del evento k = hoy − todo lo que vino después
            Func<int, decimal[]> despuesDe = k =>
            {
                var v = (decimal[])hoy.Meses.Clone();
                for (int j = k + 1; j < ev.Count; j++) for (int i = 0; i < 13; i++) v[i] -= ev[j].V[i];
                return v;
            };
            Func<int, decimal> modDespuesDe = k => hoy.Modificado - ev.Skip(k + 1).Sum(e => e.M);

            var idsMias = new HashSet<int>(mias.Select(x => x.Id));
            var mis = ev.Select((e, k) => new { e, k }).Where(x => idsMias.Contains(x.e.A.Id) && !x.e.Reversion).ToList();
            decimal[] actual;
            if (mis.Count > 0)
            {
                int primero = mis.First().k, ultimo = mis.Last().k;
                var antes = despuesDe(primero - 1);
                c.ModificadoAntes = modDespuesDe(primero - 1);
                c.Filas.Add(Fila("Antes", "SALDO", null, mis.First().e.T, antes));
                foreach (var x in mias.Where(x => x.FechaAplicacion.HasValue))
                    c.Filas.Add(Fila(Etiqueta(x), "MOVIMIENTO", x.Estado, x.FechaAplicacion, x.V));
                actual = despuesDe(ultimo);
                if (a.EstatusId != EstatusAdecuacion.Cancelada)
                {
                    c.Filas.Add(Fila("Después", "SALDO", null, mis.Last().e.T, actual));
                    c.ModificadoDespues = modDespuesDe(ultimo);
                }
                bool otrasDespues = ev.Skip(ultimo + 1).Any(e => !idsMias.Contains(e.A.Id));
                if (otrasDespues && a.EstatusId != EstatusAdecuacion.Cancelada)
                    c.Nota = "Después de esta adecuación la clave tuvo otros movimientos; hoy tiene " + Math.Round(hoy.Meses.Sum(), 2).ToString("N2") + ".";
            }
            else
            {
                actual = (decimal[])hoy.Meses.Clone();
                c.ModificadoAntes = hoy.Modificado;
                c.Filas.Add(Fila("Hoy", "SALDO", null, null, actual));
            }

            // Lo que todavía no se aplica (en trámite: lo que va a entrar) y lo descartado
            var pendientes = mias.Where(x => x.Estado == "PENDIENTE").ToList();
            foreach (var x in pendientes) c.Filas.Add(Fila(Etiqueta(x), "MOVIMIENTO", x.Estado, null, x.V));
            if (pendientes.Count > 0)
            {
                var proy = (decimal[])hoy.Meses.Clone();
                foreach (var x in pendientes) for (int i = 0; i < 13; i++) proy[i] += x.V[i];
                c.Filas.Add(Fila("Al registrar (con el saldo de hoy)", "PROYECTADO", null, null, proy));
                c.ModificadoDespues = hoy.Modificado + pendientes.Sum(x => x.Aumentos - x.Disminuciones);
            }
            foreach (var x in mias.Where(x => x.Estado == "DESCARTADO")) c.Filas.Add(Fila(Etiqueta(x), "MOVIMIENTO", x.Estado, x.FechaReversion, x.V));

            c.Aumentos = mias.Where(x => x.Estado != "DESCARTADO").Sum(x => x.Aumentos);
            c.Disminuciones = mias.Where(x => x.Estado != "DESCARTADO").Sum(x => x.Disminuciones);
            if (a.EstatusId == EstatusAdecuacion.Cancelada)
            {
                c.Aumentos = 0; c.Disminuciones = 0;
                c.ModificadoDespues = c.ModificadoAntes;
                c.Nota = "Se canceló" + (a.FechaCancelacion.HasValue ? " el " + a.FechaCancelacion.Value.ToString("dd/MM/yyyy") : "") +
                         ": lo apartado se devolvió a la clave y lo que iba a recibir se descartó.";
            }
            else if (pendientes.Count > 0)
                c.Nota = "En trámite: lo que entra queda por recibir y todavía no se puede ministrar.";
        }

        private static string Etiqueta(AfectacionRegistro x)
        {
            if (x.Etapa == "APARTADO") return x.Estado == "REVERTIDO" ? "Salió (apartado, devuelto al cancelar)" : "Sale (apartado al pasar a trámite)";
            if (x.Estado == "REVERTIDO") return "Entró (al registrar, devuelto al anular)";
            if (x.Estado == "PENDIENTE") return "Entra al registrar (por recibir)";
            if (x.Estado == "DESCARTADO") return "Iba a entrar (descartado al cancelar)";
            return "Entró (al registrar)";
        }

        private static FilaAfectacionDto Fila(string concepto, string tipo, string estado, DateTime? fecha, decimal[] v)
        {
            var c = (decimal[])v.Clone();
            return new FilaAfectacionDto { Concepto = concepto, Tipo = tipo, Estado = estado, Fecha = fecha, Valores = c, Total = c.Sum() };
        }
    }
}
