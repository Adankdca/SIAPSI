using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SIAP.Services.Adecuaciones
{
    /// <summary>Renglón de la cancelación de ministración: de qué ministración, clave y mes se quitó el recurso, y cuánto.</summary>
    public class OrigenCancelacion
    {
        /// <summary>Id del renglón (cancelacion_ministracion_det).</summary>
        public int DetalleId { get; set; }
        public int Renglon { get; set; }
        public int? MinistracionId { get; set; }
        public string Folio { get; set; }
        public string Clave { get; set; }
        public int Mes { get; set; }
        public decimal Importe { get; set; }
    }

    /// <summary>Clave que recibe en la adecuación (movimiento con papel Recibe) y lo que recibe en total.</summary>
    public class ReceptorProrrateo
    {
        public int Secuencia { get; set; }
        public string Clave { get; set; }
        public decimal Importe { get; set; }
    }

    /// <summary>Cuánto recibe una clave (movimiento) de cada renglón de la cancelación.</summary>
    public class ProrrateoCancelacionDto
    {
        /// <summary>Secuencia del movimiento que recibe.</summary>
        public int Secuencia { get; set; }
        public int CancelacionDetId { get; set; }
        public decimal Importe { get; set; }
        // Solo lectura (para mostrar y para las ministraciones virtuales)
        public string ClaveRecibe { get; set; }
        public int? MinistracionId { get; set; }
        public string Folio { get; set; }
        public string ClaveOrigen { get; set; }
        public int MesOrigen { get; set; }
    }

    /// <summary>
    /// Prorrateo del recurso de una cancelación de ministración entre las claves que lo reciben en un traspaso compensado,
    /// para saber cuánto se le quitó a cada ministración y a dónde fue (control para las ministraciones virtuales MV).
    /// Reglas: lo de cada clave que recibe suma lo que recibe; lo de cada renglón de la cancelación suma lo que se canceló.
    /// </summary>
    public static class ProrrateoCancelacion
    {
        private static readonly CultureInfo Mx = CultureInfo.GetCultureInfo("es-MX");
        private const decimal Tolerancia = 0.005m;
        private static string M(decimal v) { return v.ToString("C2", Mx); }

        /// <summary>
        /// Propuesta: recorre los renglones de la cancelación del mes más antiguo al más reciente y va llenando las claves que
        /// reciben en su orden. Así una ministración se reparte entre el menor número de claves posible.
        /// Una sola clave que recibe (uno a uno o muchos a uno): recibe cada renglón completo.
        /// </summary>
        public static List<ProrrateoCancelacionDto> Proponer(IEnumerable<OrigenCancelacion> origenes, IEnumerable<ReceptorProrrateo> receptores)
        {
            var o = origenes.Where(x => x.Importe > 0).OrderBy(x => x.Mes).ThenBy(x => x.Renglon).Select(x => new { x, resto = x.Importe }).ToList();
            var resto = o.Select(x => x.resto).ToArray();
            var res = new List<ProrrateoCancelacionDto>();
            int i = 0;
            foreach (var r in receptores.Where(x => x.Importe > 0).OrderBy(x => x.Secuencia))
            {
                decimal falta = r.Importe;
                while (falta > Tolerancia && i < o.Count)
                {
                    decimal toma = Math.Min(falta, resto[i]);
                    if (toma > 0)
                    {
                        var org = o[i].x;
                        res.Add(new ProrrateoCancelacionDto
                        {
                            Secuencia = r.Secuencia, CancelacionDetId = org.DetalleId, Importe = Math.Round(toma, 2), ClaveRecibe = r.Clave,
                            MinistracionId = org.MinistracionId, Folio = org.Folio, ClaveOrigen = org.Clave, MesOrigen = org.Mes
                        });
                    }
                    falta -= toma; resto[i] -= toma;
                    if (resto[i] <= Tolerancia) i++;
                }
            }
            return res;
        }

        /// <summary>Revisa el prorrateo. Devuelve los problemas (lista vacía = cuadra).</summary>
        public static List<string> Validar(IList<OrigenCancelacion> origenes, IList<ReceptorProrrateo> receptores, IList<ProrrateoCancelacionDto> filas)
        {
            var err = new List<string>();
            if (receptores.Count == 0) { err.Add("No hay claves que reciban el recurso de la cancelación."); return err; }
            var porDet = origenes.ToDictionary(x => x.DetalleId);
            var porSec = receptores.ToDictionary(x => x.Secuencia);
            foreach (var f in filas)
            {
                if (f.Importe < 0) err.Add("Hay un importe negativo en el prorrateo.");
                if (!porDet.ContainsKey(f.CancelacionDetId)) err.Add("Un renglón del prorrateo no es de esta cancelación.");
                if (!porSec.ContainsKey(f.Secuencia)) err.Add("El movimiento " + f.Secuencia + " no es una clave que recibe.");
            }
            if (err.Count > 0) return err.Distinct().ToList();
            foreach (var r in receptores.OrderBy(x => x.Secuencia))
            {
                decimal s = filas.Where(f => f.Secuencia == r.Secuencia).Sum(f => f.Importe);
                if (Math.Abs(s - r.Importe) > Tolerancia)
                    err.Add("Mov. " + r.Secuencia.ToString("00") + " (" + Corta(r.Clave) + ") recibe " + M(r.Importe) + " y el prorrateo le asigna " + M(s) + ".");
            }
            foreach (var o in origenes.OrderBy(x => x.Mes).ThenBy(x => x.Renglon))
            {
                decimal s = filas.Where(f => f.CancelacionDetId == o.DetalleId).Sum(f => f.Importe);
                if (Math.Abs(s - o.Importe) > Tolerancia)
                    err.Add("La ministración " + o.Folio + " (" + Corta(o.Clave) + ", " + AdecuacionCalculo.NombreMes[Math.Max(0, Math.Min(12, o.Mes))] +
                            ") se canceló por " + M(o.Importe) + " y el prorrateo reparte " + M(s) + ".");
            }
            return err;
        }

        private static string Corta(string clave)
        {
            clave = clave ?? "";
            return clave.Length > 16 ? "…" + clave.Substring(clave.Length - 16) : clave;
        }
    }
}
