using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using SIAP.Models;

namespace SIAP.Services.Ministraciones
{
    /// <summary>
    /// Cálculo de la ministración, sin base de datos (se prueba aparte).
    ///
    /// Una ministración (volante) trae uno o más renglones de enlace: TR FTE SFTE RM PF DM PROY(GA).
    /// Las claves que reciben son las que tienen esos segmentos, y lo que se propone para cada clave es
    /// lo DISPONIBLE DEL MES que puso el OFICIO elegido:
    ///
    ///   inicial del mes      = mes actual − todo lo que las adecuaciones aplicaron en ese mes
    ///   asignado (oficio X)  = inicial del mes            si X es el oficio del presupuesto inicial
    ///                        = lo que aplicaron en el mes las adecuaciones con el oficio X
    ///   disponible del mes   = mes actual − lo ya ministrado en el mes (de cualquier oficio)
    ///   propuesto            = mínimo(asignado − lo ya ministrado con el oficio X, disponible del mes), sin bajar de 0
    ///
    /// El tope del disponible del mes cubre los traspasos: si una clave cedió parte del mes con otro oficio,
    /// lo que queda del inicial ya es menos.
    ///
    /// Un renglón puede recibir de VARIOS oficios (p. ej. 202606-MM02859: SF/SUBE/0805 + SF/SUBE/1421).
    /// Con varios oficios cada clave recibe una fila por oficio, en el orden de los oficios (el inicial primero,
    /// luego por fecha), y entre todas no pasan de lo disponible del mes de la clave.
    /// </summary>
    public static class MinistracionCalculo
    {
        public static readonly string[] NombreMes = { "Por liberar", "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio",
                                                      "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre" };

        /// <summary>Segmentos del enlace y sus otros nombres (en el volante y en la integración de la clave).</summary>
        public static readonly string[][] SegmentosEnlace =
        {
            new[] { "TR" }, new[] { "FF", "FTE" }, new[] { "SFF", "SFTE" }, new[] { "RA", "RM" },
            new[] { "PF" }, new[] { "DM" }, new[] { "GA", "PROY" }
        };

        // ------------------------------------------------------------------ folio
        private static readonly Regex RxFolio = new Regex(@"^\s*(\d{4})(\d{2})-([A-Z]{2})(\d+)\s*$", RegexOptions.IgnoreCase);

        /// <summary>202601-MM00047 → año 2026, mes 1, tipo MM. Devuelve null si el folio no tiene esa forma.</summary>
        public static FolioMinistracion LeerFolio(string folio)
        {
            var m = RxFolio.Match(folio ?? "");
            if (!m.Success) return null;
            int mes = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            if (mes < 1 || mes > 12) return null;
            return new FolioMinistracion
            {
                Folio = folio.Trim().ToUpperInvariant(),
                Anio = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                Mes = mes,
                Tipo = m.Groups[3].Value.ToUpperInvariant()
            };
        }

        /// <summary>
        /// Regla del tipo de ministración contra el dígito de ministración (DM):
        /// MV (virtual) solo DM 9; las demás (MM, MD...) son en efectivo: nunca DM 9 ni DM 3 (No ministrable).
        /// Devuelve el mensaje de error, o null si es válido.
        /// </summary>
        public static string ValidarDigito(string tipoFolio, string dm)
        {
            dm = (dm ?? "").Trim().ToUpperInvariant();
            tipoFolio = (tipoFolio ?? "").Trim().ToUpperInvariant();
            if (dm == "3") return "El dígito de ministración 3 es No Ministrable: esas claves no reciben ministración.";
            if (tipoFolio == "MV" && dm != "9") return "Una ministración virtual (MV) solo aplica a claves con dígito de ministración 9.";
            if (tipoFolio != "MV" && dm == "9") return "El dígito 9 es Virtual: solo se ministra con folio MV.";
            return null;
        }

        // ------------------------------------------------------------------ enlace
        /// <summary>Posición (base 0) y longitud de cada segmento del enlace en la clave, según la estructura del año.</summary>
        public static Dictionary<string, Tuple<int, int>> PosicionesEnlace(IEnumerable<SegmentoEstructura> estructura)
        {
            var res = new Dictionary<string, Tuple<int, int>>();
            var lista = estructura.ToList();
            foreach (var nombres in SegmentosEnlace)
            {
                var s = lista.FirstOrDefault(x => nombres.Any(n => string.Equals(n, (x.Abreviatura ?? "").Trim(), StringComparison.OrdinalIgnoreCase)));
                if (s == null) throw new ArgumentException("La estructura de la clave del año no tiene el segmento " + string.Join("/", nombres) + ".");
                res[nombres[0]] = Tuple.Create(s.Posicion - 1, s.Longitud);
            }
            return res;
        }

        public static EnlaceMinistracion EnlaceDe(string clave, Dictionary<string, Tuple<int, int>> pos)
        {
            Func<string, string> s = n =>
            {
                var p = pos[n];
                return clave != null && clave.Length >= p.Item1 + p.Item2 ? clave.Substring(p.Item1, p.Item2).ToUpperInvariant() : "";
            };
            return new EnlaceMinistracion { TR = s("TR"), FF = s("FF"), SFF = s("SFF"), RA = s("RA"), PF = s("PF"), DM = s("DM"), GA = s("GA") };
        }

        /// <summary>Normaliza lo capturado del volante (mayúsculas, sin espacios; la O del PF que el OCR confunde con cero no se toca).</summary>
        public static EnlaceMinistracion Normalizar(EnlaceMinistracion e)
        {
            Func<string, string> n = v => Regex.Replace((v ?? "").ToUpperInvariant(), @"\s+", "");
            return new EnlaceMinistracion { TR = n(e.TR), FF = n(e.FF), SFF = n(e.SFF), RA = n(e.RA), PF = n(e.PF), DM = n(e.DM), GA = n(e.GA), Importe = e.Importe, Descripcion = e.Descripcion };
        }

        /// <summary>Compara el enlace de la clave con el del volante. Los segmentos se comparan completos.</summary>
        public static bool Coincide(EnlaceMinistracion clave, EnlaceMinistracion volante)
        {
            return clave.Llave == Normalizar(volante).Llave;
        }

        // ------------------------------------------------------------------ propuesta
        /// <summary>Lo que se le puede ministrar a la clave en el mes con la fuente indicada.</summary>
        public static decimal Propuesto(ClaveSaldoMinistracion c, int mes, FuenteMinistracion f, out decimal asignado, out decimal ministradoFuente, out decimal disponibleMes)
        {
            decimal actual = c.Meses[mes];
            decimal aplicadoTotal = c.AplicadoPorFuente.Values.Sum(v => v[mes]);
            decimal[] apl;
            if (f.Tipo == FuenteMinistracion.Inicial)
                asignado = (f.CargaId == null || c.CargaId == f.CargaId) ? actual - aplicadoTotal : 0m;
            else
                asignado = c.AplicadoPorFuente.TryGetValue(f.Llave, out apl) ? apl[mes] : 0m;

            decimal[] minF;
            ministradoFuente = c.MinistradoPorFuente.TryGetValue(f.Llave, out minF) ? minF[mes] : 0m;
            disponibleMes = actual - c.Ministrado[mes];
            decimal p = Math.Min(asignado - ministradoFuente, disponibleMes);
            return p > 0 ? Math.Round(p, 2) : 0m;
        }

        /// <summary>
        /// Claves de un renglón del volante con lo propuesto por la fuente. Solo devuelve las que tienen algo que recibir.
        /// </summary>
        public static List<ClavePropuestaMinistracion> ClavesDeRenglon(IEnumerable<ClaveSaldoMinistracion> claves, EnlaceMinistracion renglon,
                                                                         int mes, FuenteMinistracion fuente, Dictionary<string, Tuple<int, int>> pos)
        {
            return ClavesDeRenglon(claves, renglon, mes, new[] { fuente }, pos);
        }

        /// <summary>
        /// Claves de un renglón con lo propuesto por cada oficio elegido (una fila por clave y oficio).
        /// Lo de todos los oficios junto no pasa de lo disponible del mes de la clave.
        /// </summary>
        public static List<ClavePropuestaMinistracion> ClavesDeRenglon(IEnumerable<ClaveSaldoMinistracion> claves, EnlaceMinistracion renglon,
                                                                         int mes, IList<FuenteMinistracion> fuentes, Dictionary<string, Tuple<int, int>> pos)
        {
            var res = new List<ClavePropuestaMinistracion>();
            foreach (var c in claves)
            {
                if (!Coincide(EnlaceDe(c.Clave, pos), renglon)) continue;
                decimal queda = c.Meses[mes] - c.Ministrado[mes];
                foreach (var fuente in fuentes)
                {
                    decimal asignado, minF, disp;
                    decimal p = Propuesto(c, mes, fuente, out asignado, out minF, out disp);
                    if (p > queda) p = queda > 0 ? queda : 0m;
                    if (p <= 0 && asignado <= 0) continue;
                    queda -= p;
                    res.Add(new ClavePropuestaMinistracion
                    {
                        PresupuestoCalendarizadoId = c.Id, Clave = c.Clave, Mes = mes,
                        CalendarizadoMes = c.Meses[mes], AsignadoFuente = asignado, MinistradoFuente = minF,
                        MinistradoMes = c.Ministrado[mes], DisponibleMes = disp, Propuesto = p, Importe = p,
                        FuenteTipo = fuente.Tipo, CargaId = fuente.CargaId, OficioId = fuente.OficioId, NumOficio = fuente.NumOficio
                    });
                }
            }
            return res.OrderBy(x => x.Clave, StringComparer.Ordinal).ToList();
        }

        /// <summary>
        /// Qué oficios juntos dan exactamente el importe del renglón (al centavo). Prueba todas las combinaciones
        /// de hasta 12 oficios y devuelve las de menos oficios. Vacío = ninguna combinación cuadra.
        /// </summary>
        public static List<List<FuenteConRecurso>> CombinacionesQueCuadran(IList<FuenteConRecurso> fuentes, decimal importe)
        {
            var res = new List<List<FuenteConRecurso>>();
            int n = fuentes.Count;
            if (n == 0 || n > 12) return res;
            long objetivo = (long)Math.Round(importe * 100m);
            var cent = fuentes.Select(f => (long)Math.Round(f.Importe * 100m)).ToArray();
            int mejor = int.MaxValue;
            for (int mask = 1; mask < (1 << n); mask++)
            {
                int bits = 0; long suma = 0;
                for (int i = 0; i < n; i++) if ((mask & (1 << i)) != 0) { bits++; suma += cent[i]; }
                if (suma != objetivo || bits > mejor) continue;
                if (bits < mejor) { mejor = bits; res.Clear(); }
                var comb = new List<FuenteConRecurso>();
                for (int i = 0; i < n; i++) if ((mask & (1 << i)) != 0) comb.Add(fuentes[i]);
                res.Add(comb);
            }
            return res;
        }

        /// <summary>Por cada fuente (oficio), cuánto tendría disponible el renglón en el mes. Sirve para elegir el oficio.</summary>
        public static List<FuenteConRecurso> FuentesDeRenglon(IEnumerable<ClaveSaldoMinistracion> claves, EnlaceMinistracion renglon, int mes,
                                                             IEnumerable<FuenteMinistracion> fuentes, Dictionary<string, Tuple<int, int>> pos)
        {
            var delEnlace = claves.Where(c => Coincide(EnlaceDe(c.Clave, pos), renglon)).ToList();
            var res = new List<FuenteConRecurso>();
            foreach (var f in fuentes)
            {
                decimal total = 0; int n = 0;
                foreach (var c in delEnlace)
                {
                    decimal a, mf, d;
                    decimal p = Propuesto(c, mes, f, out a, out mf, out d);
                    if (p > 0) { total += p; n++; }
                }
                if (n > 0) res.Add(new FuenteConRecurso { Fuente = f, Claves = n, Importe = total });
            }
            return res;
        }

        /// <summary>Revisa que cada renglón y el total cuadren al centavo, y que ninguna clave pase de lo propuesto.</summary>
        public static List<string> Cuadre(decimal importeVolante, IList<RenglonMinistracionDto> renglones)
        {
            var err = new List<string>();
            decimal sumaRenglones = renglones.Sum(r => r.Importe);
            if (sumaRenglones != importeVolante)
                err.Add(string.Format(Mx, "La suma de los renglones ({0:C2}) no es igual al importe del volante ({1:C2}).", sumaRenglones, importeVolante));
            foreach (var r in renglones)
            {
                decimal s = r.Claves.Sum(c => c.Importe);
                if (s != r.Importe)
                    err.Add(string.Format(Mx, "Renglón {0} ({1}): las claves suman {2:C2} y el volante dice {3:C2}; diferencia {4:C2}.",
                        r.Renglon, r.Enlace.Texto, s, r.Importe, r.Importe - s));
                foreach (var c in r.Claves.Where(c => c.Importe > c.Propuesto))
                    err.Add(string.Format(Mx, "La clave {0} recibe {1:C2}, pero solo tiene {2:C2} por ministrar con el oficio {3} en {4}.",
                        c.Clave, c.Importe, c.Propuesto, string.IsNullOrEmpty(c.NumOficio) ? "elegido" : c.NumOficio, NombreMes[c.Mes]));
                foreach (var c in r.Claves.Where(c => c.Importe < 0))
                    err.Add("La clave " + c.Clave + " tiene importe negativo.");
            }
            return err;
        }

        public static readonly CultureInfo Mx = CultureInfo.GetCultureInfo("es-MX");
    }
}
