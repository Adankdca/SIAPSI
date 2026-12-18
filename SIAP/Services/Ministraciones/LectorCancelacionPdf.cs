using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SIAP.Models;
using SIAP.Services.Adecuaciones;

namespace SIAP.Services.Ministraciones
{
    /// <summary>
    /// Lee el documento "CANCELACIÓN DE MINISTRACIÓN" de Finanzas (SIAHE):
    ///   No. Documento: 21111206OM10008 · fecha · ABONO: $1,228.82
    ///   Num. Sec | Clave Proyecto | Clave Partida | Importe Cancelación | Mes | Saldo del mes | Ministración
    ///   1 080032211H03901I11B003 068B00615010026225S23U093-0085120261 $1,228.82 03 1,022,727.36 202603-MM00859
    ///   Concepto: ...
    /// La clave viene partida en dos (proyecto + partida): se juntan.
    /// </summary>
    public static class LectorCancelacionPdf
    {
        private static readonly Regex Renglon = new Regex(
            @"^\s*(\d{1,4})\s+([0-9A-Z]{10,40})\s+([0-9A-Z][0-9A-Z\-]{10,50})\s+\$\s*([\d,]+\.\d{2})\s+(\d{1,2})\s+(-?[\d,]+\.\d{2})\s+(\d{6}-[A-Z]{2}\d+)\s*$",
            RegexOptions.Compiled);

        public static CancelacionDto Leer(Stream pdf)
        {
            return Interpretar(LectorAdecuacionPdf.LetrasDe(pdf));
        }

        /// <summary>Junta las letras de cada página en renglones de texto (palabras separadas por espacio).</summary>
        public static List<string> Lineas(List<List<LetraPdf>> paginas)
        {
            var res = new List<string>();
            foreach (var letras in paginas)
            {
                var orden = letras.Where(l => !string.IsNullOrWhiteSpace(l.T)).OrderBy(l => l.Y).ThenBy(l => l.X0).ToList();
                var grupos = new List<List<LetraPdf>>();
                foreach (var l in orden)
                {
                    var g = grupos.LastOrDefault();
                    if (g != null && Math.Abs(g[0].Y - l.Y) <= 2.0) g.Add(l); else grupos.Add(new List<LetraPdf> { l });
                }
                foreach (var g in grupos)
                {
                    var sb = new StringBuilder();
                    LetraPdf ant = null;
                    foreach (var l in g.OrderBy(x => x.X0))
                    {
                        if (ant != null && l.X0 - ant.X1 > 3.0) sb.Append(' ');
                        sb.Append(l.T);
                        ant = l;
                    }
                    res.Add(sb.ToString());
                }
            }
            return res;
        }

        public static CancelacionDto Interpretar(List<List<LetraPdf>> paginas)
        {
            return InterpretarTexto(Lineas(paginas));
        }

        public static CancelacionDto InterpretarTexto(List<string> lineas)
        {
            var r = new CancelacionDto { Origen = "PDF", EstatusId = EstatusCancelacion.Formulacion };
            string t = string.Join("\n", lineas);
            var m = Regex.Match(t, @"No\.\s*Documento:\s*(\S+)", RegexOptions.IgnoreCase);
            if (m.Success) r.NumDocumento = m.Groups[1].Value.Trim().ToUpperInvariant();
            else r.Avisos.Add("No se encontró el número de documento.");

            // La fecha del documento es la primera fecha dd/mm/aaaa
            m = Regex.Match(t, @"\b(\d{2}/\d{2}/\d{4})\b");
            DateTime f;
            if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out f))
            {
                r.Fecha = f;
                r.Ejercicio = f.Year;
            }
            else r.Avisos.Add("No se encontró la fecha del documento.");

            m = Regex.Match(t, @"ABONO:\s*\$?\s*([\d,]+\.\d{2})", RegexOptions.IgnoreCase);
            if (m.Success) r.Importe = Numero(m.Groups[1].Value);
            else r.Avisos.Add("No se encontró el ABONO (importe total).");

            int i = lineas.FindIndex(l => l.Trim().StartsWith("Concepto:", StringComparison.OrdinalIgnoreCase));
            if (i >= 0)
            {
                var c = lineas[i].Trim().Substring("Concepto:".Length).Trim();
                var resto = lineas.Skip(i + 1).Select(l => l.Trim()).Where(l => l.Length > 0).Take(3);
                r.Concepto = string.Join(" ", new[] { c }.Concat(resto).Where(x => x.Length > 0));
            }

            foreach (var l in lineas)
            {
                var x = Renglon.Match(l.Trim());
                if (!x.Success) continue;
                r.Renglones.Add(new CancelacionRenglonDto
                {
                    Renglon = int.Parse(x.Groups[1].Value),
                    Clave = (x.Groups[2].Value + x.Groups[3].Value).ToUpperInvariant(),
                    Importe = Numero(x.Groups[4].Value),
                    Mes = int.Parse(x.Groups[5].Value),
                    SaldoMesDocumento = Numero(x.Groups[6].Value),
                    Folio = x.Groups[7].Value.ToUpperInvariant()
                });
            }
            if (r.Renglones.Count == 0) r.Avisos.Add("No se encontraron renglones (clave, importe, mes, ministración) en el documento.");
            else if (r.Importe != r.SumaRenglones)
                r.Avisos.Add(string.Format(CultureInfo.GetCultureInfo("es-MX"), "El ABONO es {0:C2} y los renglones suman {1:C2}.", r.Importe, r.SumaRenglones));
            return r;
        }

        private static decimal Numero(string s)
        {
            return decimal.Parse(s.Replace(",", ""), NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        }
    }
}
