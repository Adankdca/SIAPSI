using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SIAP.Services.Adecuaciones
{
    // =========================================================================================
    //  Núcleo de cálculo de adecuaciones. NO usa base de datos: recibe la adecuación y los saldos
    //  de las claves, y devuelve las validaciones y lo que cada movimiento hace en cada clave.
    //  El servicio AdecuacionMotorService lo usa para guardar, enviar a trámite, registrar y cancelar.
    // =========================================================================================

    public enum Papel { Cede, Recibe, Libera, Contraparte }

    /// <summary>Línea DE–AL del calendario de un movimiento: el importe se repite en cada mes del rango.</summary>
    public class LineaCalendario
    {
        public int MesDe { get; set; }
        public int MesAl { get; set; }
        public decimal ImporteMes { get; set; }
        /// <summary>Total de la línea: importe por cada mes (DE 0 AL 0 = una sola vez, al por liberar).</summary>
        public decimal Total { get { return MesDe == 0 ? ImporteMes : ImporteMes * (MesAl - MesDe + 1); } }
    }

    public class MovimientoAdecuacion
    {
        public int Secuencia { get; set; }
        public string Clave { get; set; }
        public int Operacion { get; set; }            // T/O del oficio
        public decimal Importe { get; set; }
        public List<LineaCalendario> Calendario { get; set; } = new List<LineaCalendario>();
        // Los llena el motor:
        public bool EsContraparte { get; set; }
        public bool EsClaveNueva { get; set; }
        public int? PresupuestoId { get; set; }
        public Papel? Papel { get; set; }
    }

    public class AdecuacionEntrada
    {
        public string TipoClave { get; set; }          // ET, EA, ER, EL, EC
        public string NumSolicitud { get; set; }
        public DateTime Fecha { get; set; }
        public decimal Total { get; set; }
        public List<MovimientoAdecuacion> Movimientos { get; set; } = new List<MovimientoAdecuacion>();
        /// <summary>
        /// Con valor: la adecuación usa el recurso de una cancelación de ministración por este importe. Lo que cede es virtual
        /// (ya salió de la clave con la cancelación): no se revisa ni se descuenta el saldo de quien cede.
        /// </summary>
        public decimal? ImporteCancelacion { get; set; }
    }

    /// <summary>
    /// Saldo de una clave para validar: lo que tiene cada mes ya con lo apartado por otras adecuaciones
    /// en trámite, y lo ministrado (no cancelado) de cada mes. Índice 0 = por liberar, 1..12 = meses.
    /// </summary>
    public class SaldoClave
    {
        public int Id { get; set; }
        public string Clave { get; set; }
        public decimal[] Meses { get; set; } = new decimal[13];
        public decimal[] Ministrado { get; set; } = new decimal[13];
        public decimal Disponible(int mes) { return Meses[mes] - (mes == 0 ? 0 : Ministrado[mes]); }
    }

    /// <summary>Lo que un movimiento hace en su clave, separado en lo que sale y lo que entra.</summary>
    public class Efecto
    {
        public decimal[] Sale { get; set; } = new decimal[13];    // importes positivos que se restan
        public decimal[] Entra { get; set; } = new decimal[13];   // importes positivos que se suman
        public decimal Aumentos { get; set; }
        public decimal Disminuciones { get; set; }
    }

    public class Observacion
    {
        public int? Secuencia { get; set; }
        public string Mensaje { get; set; }
        public override string ToString() { return (Secuencia.HasValue ? "Mov. " + Secuencia.Value.ToString("00") + ": " : "") + Mensaje; }
    }

    public class ResultadoCalculo
    {
        public List<Observacion> Errores { get; set; } = new List<Observacion>();
        public List<Observacion> Avisos { get; set; } = new List<Observacion>();
        public decimal TotalCede { get; set; }
        public decimal TotalRecibe { get; set; }
        public decimal TotalCuenta { get; set; }      // lo que debe ser igual al total de la adecuación
        public decimal Falta { get; set; }            // total − lo asignado (para la captura)
        public bool Valido { get { return Errores.Count == 0; } }
    }

    public static class AdecuacionCalculo
    {
        private static readonly CultureInfo Mx = CultureInfo.GetCultureInfo("es-MX");
        private const decimal Tolerancia = 0.005m;
        private static string M(decimal v) { return v.ToString("C2", Mx); }

        /// <summary>
        /// Regla de saldo de los meses: false = cada mes por separado; true = acumulado (lo no ministrado de meses
        /// anteriores se suma al mes, como lo valida SIAHE). Se toma de web.config (Adecuaciones:SaldoAcumulado).
        /// </summary>
        public static bool SaldoAcumulado { get; set; }

        public static readonly string[] NombreMes =
            { "por liberar", "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre" };

        /// <summary>Papel de cada T/O según el tipo de adecuación (como cat_adecuacion_regla). Null = no permitido.</summary>
        public static Papel? PapelDe(string tipo, int operacion)
        {
            switch ((tipo ?? "").ToUpperInvariant())
            {
                case "ET": return operacion == 2 ? Papel.Cede : operacion == 1 ? Papel.Recibe : (Papel?)null;
                case "EC": return operacion == 2 ? Papel.Cede : operacion == 1 ? Papel.Recibe : (Papel?)null;
                case "EA": return operacion == 3 ? Papel.Recibe : operacion == 4 ? Papel.Contraparte : (Papel?)null;
                case "ER": return operacion == 4 ? Papel.Cede : operacion == 3 ? Papel.Contraparte : (Papel?)null;
                case "EL": return operacion == 5 ? Papel.Libera : (Papel?)null;
                default: return null;
            }
        }

        /// <summary>¿El tipo cambia aumentos/disminuciones? La liberación y la recalendarización no cambian el modificado.</summary>
        public static bool AfectaModificado(string tipo)
        {
            string t = (tipo ?? "").ToUpperInvariant();
            return t == "ET" || t == "EA" || t == "ER";
        }

        /// <summary>
        /// Regla del mes (opción A, acordada el 30/11/2026): lo que una clave recibe puede ir al mes de la
        /// fecha de la adecuación o a los siguientes; los meses anteriores se rechazan. El por liberar
        /// (DE 0 AL 0) siempre se permite. Si la regla cambia, se ajusta solo aquí.
        /// </summary>
        public static bool MesPermitidoParaRecibir(int mes, DateTime fechaAdecuacion)
        {
            return mes == 0 || mes >= fechaAdecuacion.Month;
        }

        /// <summary>Lo que el movimiento hace en su clave (sin validar saldos).</summary>
        public static Efecto EfectoDe(MovimientoAdecuacion m, string tipo)
        {
            var e = new Efecto();
            if (m.EsContraparte || !m.Papel.HasValue) return e;
            foreach (var l in m.Calendario)
            {
                for (int mes = l.MesDe; mes <= (l.MesDe == 0 ? 0 : l.MesAl); mes++)
                {
                    if (m.Papel == Papel.Cede) e.Sale[mes] += l.ImporteMes;
                    else e.Entra[mes] += l.ImporteMes;     // Recibe y Libera suman a los meses
                }
            }
            if (m.Papel == Papel.Libera) e.Sale[0] += m.Importe;   // la liberación sale del por liberar
            if (AfectaModificado(tipo))
            {
                if (m.Papel == Papel.Recibe) e.Aumentos = m.Importe;
                if (m.Papel == Papel.Cede) e.Disminuciones = m.Importe;
            }
            return e;
        }

        /// <summary>
        /// Valida la adecuación completa. saldoDe devuelve el saldo actual de una clave o null si no existe
        /// en el presupuesto del ejercicio. esContraparte (opcional) marca claves que parecen de Hacienda, solo
        /// para avisar. Llena Papel, EsContraparte y EsClaveNueva de cada movimiento.
        /// </summary>
        public static ResultadoCalculo Validar(AdecuacionEntrada a, Func<string, SaldoClave> saldoDe, Func<string, bool> esContraparte)
        {
            var r = new ResultadoCalculo();
            string tipo = (a.TipoClave ?? "").ToUpperInvariant();
            if (PapelDe(tipo, 1) == null && PapelDe(tipo, 2) == null && PapelDe(tipo, 3) == null && PapelDe(tipo, 5) == null)
            {
                r.Errores.Add(new Observacion { Mensaje = "El tipo de adecuación '" + a.TipoClave + "' todavía no se puede aplicar." });
                return r;
            }
            if (a.Movimientos.Count == 0) r.Errores.Add(new Observacion { Mensaje = "La adecuación no tiene movimientos." });
            bool cedeVirtual = a.ImporteCancelacion.HasValue;
            if (cedeVirtual && tipo != "ET" && tipo != "ER")
                r.Errores.Add(new Observacion { Mensaje = "Solo un traspaso compensado (ET) o una reducción líquida (ER) puede usar el recurso de una cancelación de ministración." });
            if (cedeVirtual && Math.Abs(a.Total - a.ImporteCancelacion.Value) > Tolerancia)
                r.Errores.Add(new Observacion { Mensaje = "La adecuación debe ser por el total de la cancelación (" + M(a.ImporteCancelacion.Value) + "); el total es " + M(a.Total) + "." }); 
            if (a.Total <= 0) r.Errores.Add(new Observacion { Mensaje = "El total de la adecuación debe ser mayor a cero." });

            foreach (var g in a.Movimientos.GroupBy(x => x.Secuencia).Where(g => g.Count() > 1))
                r.Avisos.Add(new Observacion { Secuencia = g.Key, Mensaje = "La secuencia está repetida." });

            // 1. Cada movimiento por sí solo
            foreach (var m in a.Movimientos)
            {
                // La contraparte de Hacienda se reconoce por su papel (T/O 4 en una ampliación, T/O 3 en una
                // reducción), no por la clave: Hacienda usa distintas actividades (P25, P17...) y fondos.
                m.Papel = PapelDe(tipo, m.Operacion);
                m.EsContraparte = m.Papel == Papel.Contraparte;
                if (m.Papel == null)
                {
                    r.Errores.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "El T/O " + m.Operacion + " no corresponde a una adecuación de tipo " + tipo + "." });
                    continue;
                }
                if (m.EsContraparte) continue;
                if (esContraparte != null && esContraparte(m.Clave ?? ""))
                    r.Avisos.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "La clave parece de Hacienda (actividad P25); revise que sea de la Secretaría." });
                if (m.Importe <= 0) r.Errores.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "El importe debe ser mayor a cero." });
                if (m.Calendario.Count == 0) r.Errores.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "No tiene calendario (DE–AL)." });
                foreach (var l in m.Calendario)
                {
                    if (l.MesDe < 0 || l.MesAl > 12 || l.MesAl < l.MesDe || (l.MesDe == 0 && l.MesAl != 0))
                        r.Errores.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "Calendario DE " + l.MesDe + " AL " + l.MesAl + " no es válido." });
                    if (l.ImporteMes <= 0)
                        r.Errores.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "Hay una línea del calendario sin importe." });
                    if (m.Papel != Papel.Cede && l.MesDe > 0 && !MesPermitidoParaRecibir(l.MesDe, a.Fecha))
                        r.Errores.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "No se puede llevar recurso a " + NombreMes[l.MesDe] +
                            ": es anterior al mes de la adecuación (" + NombreMes[a.Fecha.Month] + ")." });
                    if (m.Papel == Papel.Libera && l.MesDe == 0)
                        r.Errores.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "Una liberación debe llevar el recurso a meses (no DE 0 AL 0)." });
                }
                decimal suma = m.Calendario.Sum(l => l.Total);
                if (Math.Abs(suma - m.Importe) > Tolerancia)
                    r.Errores.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "El calendario suma " + M(suma) + " y el importe es " + M(m.Importe) + "." });

                var saldo = saldoDe(m.Clave ?? "");
                m.PresupuestoId = saldo == null ? (int?)null : saldo.Id;
                m.EsClaveNueva = saldo == null;
                if (saldo == null)
                {
                    if (m.Papel == Papel.Recibe)
                        r.Avisos.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "La clave no existe en el presupuesto: se dará de alta como clave nueva." });
                    else
                        r.Errores.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "La clave no existe en el presupuesto del ejercicio." });
                }
            }

            // 2. Cuadre según el tipo
            var activos = a.Movimientos.Where(m => m.Papel.HasValue && m.Papel != Papel.Contraparte).ToList();
            r.TotalCede = activos.Where(m => m.Papel == Papel.Cede).Sum(m => m.Importe);
            // Con cancelación, si no se capturó quién cede, cede la cancelación completa (posición virtual)
            if (cedeVirtual && !activos.Any(m => m.Papel == Papel.Cede)) r.TotalCede = a.ImporteCancelacion.Value;
            r.TotalRecibe = activos.Where(m => m.Papel == Papel.Recibe || m.Papel == Papel.Libera).Sum(m => m.Importe);
            switch (tipo)
            {
                case "ET":
                case "EC":
                    r.TotalCuenta = r.TotalCede;
                    if (Math.Abs(r.TotalCede - r.TotalRecibe) > Tolerancia)
                        r.Errores.Add(new Observacion { Mensaje = "Lo que se cede (" + M(r.TotalCede) + ") no es igual a lo que se recibe (" + M(r.TotalRecibe) + ")." });
                    break;
                case "EA":
                case "EL":
                    r.TotalCuenta = r.TotalRecibe;
                    break;
                case "ER":
                    r.TotalCuenta = r.TotalCede;
                    break;
            }
            r.Falta = a.Total - r.TotalCuenta;
            if (Math.Abs(r.Falta) > Tolerancia)
                r.Errores.Add(new Observacion { Mensaje = "Los movimientos suman " + M(r.TotalCuenta) + " y el total de la adecuación es " + M(a.Total) +
                    (r.Falta > 0 ? " (faltan " + M(r.Falta) + ")." : " (sobran " + M(-r.Falta) + ").") });
            if ((tipo == "EA" || tipo == "ER") && !a.Movimientos.Any(m => m.EsContraparte))
                r.Avisos.Add(new Observacion { Mensaje = "No trae la contraparte de Hacienda (T/O " + (tipo == "EA" ? "4" : "3") + ")." });

            // Recalendarización: misma clave y suma cero por clave
            if (tipo == "EC")
                foreach (var g in activos.GroupBy(m => m.Clave))
                {
                    decimal cede = g.Where(m => m.Papel == Papel.Cede).Sum(m => m.Importe);
                    decimal recibe = g.Where(m => m.Papel == Papel.Recibe).Sum(m => m.Importe);
                    if (Math.Abs(cede - recibe) > Tolerancia)
                        r.Errores.Add(new Observacion { Mensaje = "En la recalendarización la clave " + g.Key + " cede " + M(cede) + " y recibe " + M(recibe) + ": debe sumar cero." });
                }

            // 3. Saldos. El por liberar se revisa solo. Los meses, según la regla de saldo:
            //    PorMes:    lo que sale de un mes no puede pasar de lo disponible en ese mes.
            //    Acumulado: lo no ministrado de meses anteriores se suma al mes (como en SIAHE): para cada mes,
            //               lo que sale hasta ese mes no puede pasar de lo disponible acumulado hasta ese mes.
            foreach (var g in activos.Where(m => m.PresupuestoId.HasValue && !(cedeVirtual && m.Papel == Papel.Cede)).GroupBy(m => m.Clave))
            {
                var saldo = saldoDe(g.Key);
                var sale = new decimal[13];
                foreach (var m in g)
                {
                    var e = EfectoDe(m, tipo);
                    for (int i = 0; i < 13; i++) sale[i] += e.Sale[i];
                }
                if (sale[0] - saldo.Disponible(0) > Tolerancia)
                    r.Errores.Add(new Observacion { Secuencia = g.First().Secuencia, Mensaje = "La clave no tiene suficiente por liberar: se piden " + M(sale[0]) + " y hay " + M(saldo.Disponible(0)) + "." });
                decimal acumSale = 0, acumDisp = 0;
                for (int i = 1; i <= 12; i++)
                {
                    acumSale += sale[i]; acumDisp += saldo.Disponible(i);
                    if (sale[i] <= 0) continue;
                    bool falta = SaldoAcumulado ? acumSale - acumDisp > Tolerancia : sale[i] - saldo.Disponible(i) > Tolerancia;
                    if (!falta) continue;
                    r.Errores.Add(new Observacion
                    {
                        Secuencia = g.First().Secuencia,
                        Mensaje = SaldoAcumulado
                            ? "La clave no tiene suficiente acumulado a " + NombreMes[i] + ": se piden " + M(acumSale) + " (de enero a " + NombreMes[i] + ") y hay " + M(acumDisp) + "."
                            : "La clave no tiene suficiente en " + NombreMes[i] + ": se piden " + M(sale[i]) + " y hay " + M(saldo.Disponible(i)) +
                              (saldo.Ministrado[i] > 0 ? " (ya descontado lo ministrado, " + M(saldo.Ministrado[i]) + ")" : "") + "."
                    });
                }
            }
            return r;
        }
    }
}
