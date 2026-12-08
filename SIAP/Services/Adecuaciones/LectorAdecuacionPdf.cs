using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SIAP.Services.Adecuaciones
{
    /// <summary>Una letra del PDF con su posición (puntos; Y = línea base medida desde arriba).</summary>
    public class LetraPdf
    {
        public string T { get; set; }
        public double X0 { get; set; }
        public double X1 { get; set; }
        public double Y { get; set; }
    }

    public class AdecuacionPdfLeida
    {
        public string Archivo { get; set; }
        public string NumSolicitud { get; set; }
        public string TipoClave { get; set; }       // ET, EA, ER, EL, EC (de la solicitud)
        public string TipoTexto { get; set; }       // TRASPASO, AMPLIACIÓN... (del encabezado)
        public DateTime? Fecha { get; set; }
        public decimal? Total { get; set; }
        public string Concepto { get; set; }
        public List<MovimientoAdecuacion> Movimientos { get; set; } = new List<MovimientoAdecuacion>();
        /// <summary>Problemas de lectura (no de reglas): campos que no se encontraron, claves de largo raro...</summary>
        public List<Observacion> Avisos { get; set; } = new List<Observacion>();
    }

    /// <summary>
    /// Lee el formato de adecuación de SIAHE ("No. de Solicitud", tabla SEC. / CLAVE PRESUPUESTAL /
    /// OPERACIÓN / DE / AL / MES, "TOTAL DE ADECUACIÓN" y "CONCEPTO").
    /// Trabaja con las letras y su posición: arma sus propias palabras y ubica cada una en la columna
    /// según los títulos de la tabla. La clave y el T/O vienen pegados: los 58 primeros caracteres son
    /// la clave y lo que sigue el T/O. Los renglones sin SEC. son más líneas DE–AL del movimiento anterior.
    /// </summary>
    public static class LectorAdecuacionPdf
    {
        private const double SeparacionPalabra = 3.0;   // puntos entre letras para separar palabras
        private const double ToleranciaRenglon = 2.0;

        private class Palabra { public string T; public double X0, X1, Y; public double Cx { get { return (X0 + X1) / 2; } } }

        /// <summary>Letras de cada página con PdfPig.</summary>
        public static List<List<LetraPdf>> LetrasDe(Stream pdf)
        {
            var paginas = new List<List<LetraPdf>>();
            using (var doc = UglyToad.PdfPig.PdfDocument.Open(pdf))
            {
                foreach (var p in doc.GetPages())
                {
                    double alto = p.Height;
                    paginas.Add(p.Letters.Select(l => new LetraPdf
                    {
                        T = l.Value,
                        X0 = l.StartBaseLine.X,
                        X1 = Math.Max(l.EndBaseLine.X, l.StartBaseLine.X + 0.01),
                        Y = alto - l.StartBaseLine.Y
                    }).ToList());
                }
            }
            return paginas;
        }

        public static AdecuacionPdfLeida Leer(Stream pdf, int largoClave)
        {
            return Interpretar(LetrasDe(pdf), largoClave);
        }

        public static AdecuacionPdfLeida Interpretar(List<List<LetraPdf>> paginas, int largoClave)
        {
            var r = new AdecuacionPdfLeida();
            var texto = new StringBuilder();
            var porPagina = paginas.Select(Palabras).ToList();
            foreach (var palabras in porPagina)
                foreach (var renglon in Renglones(palabras))
                    texto.AppendLine(string.Join(" ", renglon.Select(w => w.T)));
            string t = texto.ToString();

            var m = Regex.Match(t, @"No\.\s*de\s*Solicitud:\s*(\S+)", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                r.NumSolicitud = m.Groups[1].Value.Trim().ToUpperInvariant();
                var tm = Regex.Match(r.NumSolicitud, @"^\d{8}([A-Z]{2})\d+$");
                if (tm.Success) r.TipoClave = tm.Groups[1].Value;
                else r.Avisos.Add(new Observacion { Mensaje = "No se reconoce el tipo en la solicitud " + r.NumSolicitud + "." });
            }
            else r.Avisos.Add(new Observacion { Mensaje = "No se encontró el número de solicitud." });

            m = Regex.Match(t, @"Fecha:\s*(\d{2}/\d{2}/\d{4})");
            DateTime f;
            if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out f)) r.Fecha = f;
            else r.Avisos.Add(new Observacion { Mensaje = "No se encontró la fecha." });

            m = Regex.Match(t, @"TOTAL\s+DE\s+ADECUACI.N:?\s*\$?\s*([\d,]+\.\d{2})", RegexOptions.IgnoreCase);
            if (m.Success) r.Total = Numero(m.Groups[1].Value);
            else r.Avisos.Add(new Observacion { Mensaje = "No se encontró el total de la adecuación." });

            if (porPagina.Count > 0) r.Concepto = Concepto(porPagina[porPagina.Count - 1]);

            var tipos = new[] { "AMPLIACION", "REDUCCION", "TRASPASO", "LIBERACION", "RECALENDARIZACION", "RETENCION" };
            r.TipoTexto = t.Split('\n').Select(l => SinAcentos(l.Trim()).ToUpperInvariant()).FirstOrDefault(l => tipos.Contains(l));

            // Tabla de movimientos, página por página
            for (int p = 0; p < porPagina.Count; p++) LeerTabla(porPagina[p], largoClave, r);
            if (r.Movimientos.Count == 0) r.Avisos.Add(new Observacion { Mensaje = "No se encontraron movimientos en la tabla." });
            return r;
        }

        private static void LeerTabla(List<Palabra> W, int largoClave, AdecuacionPdfLeida r)
        {
            var sec = W.FirstOrDefault(w => w.T == "SEC.");
            if (sec == null) return;
            Func<string, Palabra> titulo = s => W.FirstOrDefault(w => SinAcentos(w.T).ToUpperInvariant() == s && Math.Abs(w.Y - sec.Y) < 4);
            var op = titulo("OPERACION"); var de = titulo("DE"); var al = titulo("AL"); var mes = titulo("MES");
            if (op == null || de == null || al == null || mes == null)
            {
                r.Avisos.Add(new Observacion { Mensaje = "No se reconocieron los títulos de la tabla (OPERACIÓN, DE, AL, MES)." });
                return;
            }
            double medioDeAl = (de.X1 + al.X0) / 2;
            var zonas = new[]
            {
                new { N = "SEC", A = double.MinValue, B = sec.X1 + 3 },
                new { N = "CLAVE", A = sec.X1 + 3, B = op.X0 - 2 },
                new { N = "IMPORTE", A = op.X0 - 2, B = de.X0 - 3 },
                new { N = "DE", A = de.X0 - 3, B = medioDeAl },
                new { N = "AL", A = medioDeAl, B = al.X1 + 6 },
                new { N = "MES", A = al.X1 + 6, B = double.MaxValue }
            };
            var concepto = W.FirstOrDefault(w => w.T.StartsWith("CONCEPTO", StringComparison.Ordinal) && w.Y > sec.Y);
            var total = W.FirstOrDefault(w => w.T.StartsWith("TOTAL", StringComparison.Ordinal) && w.Y > sec.Y);
            double yIni = sec.Y + 3;
            double yFin = new[] { concepto, total }.Where(x => x != null).Select(x => x.Y - 1).DefaultIfEmpty(double.MaxValue).Min();

            foreach (var renglon in Renglones(W.Where(w => w.Y > yIni && w.Y < yFin).ToList()))
            {
                var d = zonas.ToDictionary(z => z.N, z => "");
                foreach (var w in renglon)
                {
                    var z = zonas.First(x => w.Cx >= x.A && w.Cx < x.B);
                    d[z.N] += w.T;
                }
                if (Regex.IsMatch(d["SEC"], @"^\d{1,3}$") && d["CLAVE"].Length > 0)
                {
                    string cl = d["CLAVE"].ToUpperInvariant();
                    var mov = new MovimientoAdecuacion { Secuencia = int.Parse(d["SEC"]) };
                    if (cl.Length != largoClave + 1)
                        r.Avisos.Add(new Observacion { Secuencia = mov.Secuencia, Mensaje = "La clave y el T/O suman " + cl.Length + " caracteres (se esperaban " + (largoClave + 1) + "). Revise la clave." });
                    int to;
                    mov.Clave = cl.Length > largoClave ? cl.Substring(0, largoClave) : cl;
                    mov.Operacion = cl.Length > largoClave && int.TryParse(cl.Substring(largoClave), out to) ? to : 0;
                    mov.Importe = Numero(d["IMPORTE"]) ?? 0m;
                    if (d["IMPORTE"].Length == 0) r.Avisos.Add(new Observacion { Secuencia = mov.Secuencia, Mensaje = "No se leyó el importe." });
                    r.Movimientos.Add(mov);
                }
                if (r.Movimientos.Count > 0 && d["DE"].Length > 0)
                {
                    int a, b;
                    var ult = r.Movimientos[r.Movimientos.Count - 1];
                    decimal? imp = Numero(d["MES"]);
                    if (int.TryParse(d["DE"], out a) && int.TryParse(d["AL"], out b) && imp.HasValue)
                        ult.Calendario.Add(new LineaCalendario { MesDe = a, MesAl = b, ImporteMes = imp.Value });
                    else
                        r.Avisos.Add(new Observacion { Secuencia = ult.Secuencia, Mensaje = "Una línea del calendario no se pudo leer (DE '" + d["DE"] + "' AL '" + d["AL"] + "' importe '" + d["MES"] + "')." });
                }
            }
        }

        /// <summary>
        /// El concepto está en el recuadro de abajo a la izquierda, junto a las columnas de firmas (SOLICITA y
        /// AUTORIZA; las reducciones solo traen AUTORIZA). El borde del recuadro se calcula con el centro de esos
        /// títulos: cada columna de firma está centrada bajo su título. Se usa la última hoja (la que trae firmas).
        /// </summary>
        private static string Concepto(List<Palabra> W)
        {
            var etiqueta = W.Where(w => w.T.StartsWith("CONCEPTO", StringComparison.Ordinal)).OrderByDescending(w => w.Y).FirstOrDefault();
            if (etiqueta == null) return null;
            var abajo = W.Where(w => w.Y > etiqueta.Y + 2).ToList();
            var sol = abajo.Where(w => w.T == "SOLICITA").OrderBy(w => w.Y).FirstOrDefault();
            var aut = abajo.Where(w => w.T == "AUTORIZA").OrderBy(w => w.Y).FirstOrDefault();
            double derecha = W.Count > 0 ? W.Max(w => w.X1) : double.MaxValue;
            double limite = double.MaxValue;
            if (sol != null && aut != null) limite = sol.Cx - ((sol.Cx + aut.Cx) / 2 - sol.Cx);      // inicio de la columna SOLICITA
            else if (aut != null) limite = aut.Cx - (derecha - aut.Cx);                              // inicio de la columna AUTORIZA
            else if (sol != null) limite = sol.Cx - (derecha - sol.Cx);
            var texto = Renglones(abajo.Where(w => w.X0 < limite && w != sol && w != aut).ToList())
                .Select(ren => string.Join(" ", ren.Select(w => w.T)));
            var c = Regex.Replace(string.Join(" ", texto), @"\s+", " ").Trim();
            return c.Length == 0 ? null : c;
        }

        /// <summary>Arma palabras: letras del mismo renglón separadas por menos de 3 puntos y sin espacio.</summary>
        private static List<Palabra> Palabras(List<LetraPdf> letras)
        {
            var res = new List<Palabra>();
            var porRenglon = new List<List<LetraPdf>>();
            foreach (var l in letras.OrderBy(x => x.Y))
            {
                var ult = porRenglon.LastOrDefault();
                if (ult != null && l.Y - ult[0].Y <= ToleranciaRenglon) ult.Add(l);
                else porRenglon.Add(new List<LetraPdf> { l });
            }
            foreach (var ren in porRenglon)
            {
                Palabra w = null;
                foreach (var l in ren.OrderBy(x => x.X0))
                {
                    if (string.IsNullOrWhiteSpace(l.T)) { w = null; continue; }
                    if (w == null || l.X0 - w.X1 > SeparacionPalabra)
                    {
                        w = new Palabra { T = l.T, X0 = l.X0, X1 = l.X1, Y = ren[0].Y };
                        res.Add(w);
                    }
                    else { w.T += l.T; w.X1 = Math.Max(w.X1, l.X1); }
                }
            }
            return res;
        }

        private static List<List<Palabra>> Renglones(List<Palabra> palabras)
        {
            var res = new List<List<Palabra>>();
            foreach (var w in palabras.OrderBy(x => x.Y))
            {
                var ult = res.LastOrDefault();
                if (ult != null && w.Y - ult[0].Y <= ToleranciaRenglon) ult.Add(w);
                else res.Add(new List<Palabra> { w });
            }
            return res.Select(x => x.OrderBy(w => w.X0).ToList()).ToList();
        }

        private static decimal? Numero(string s)
        {
            decimal d;
            s = (s ?? "").Replace("$", "").Replace(",", "").Trim();
            return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out d) ? d : (decimal?)null;
        }

        private static string SinAcentos(string s)
        {
            var n = (s ?? "").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in n) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
