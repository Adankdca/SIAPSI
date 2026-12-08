using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using SIAP.Models;

namespace SIAP.Services.Adecuaciones
{
    /// <summary>
    /// Reporte de adecuaciones para comparar con el control en Excel del área:
    /// ADECUACION, OFICIO DE AUTORIZACION, FECHA DE OFICIO, Fecha adecuación, Mes, Tipo, Tipo (nombre), Total.
    /// Las primeras 8 columnas van con los mismos nombres y en el mismo orden que su archivo,
    /// para cruzarlo con BUSCARV o pegarlo al lado. Estatus, movimientos y concepto van después.
    /// </summary>
    public static class AdecuacionReporteExcel
    {
        private static readonly string[] Meses = { "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre" };

        public static byte[] Generar(List<AdecuacionResumenDto> lista, int ejercicio, string filtros, string usuario)
        {
            var filas = lista.OrderBy(a => a.Fecha).ThenBy(a => a.NumSolicitud, StringComparer.OrdinalIgnoreCase).ToList();
            var guinda = Color.FromArgb(0x9F, 0x22, 0x41);
            var gris = Color.FromArgb(0x5F, 0x6B, 0x70);
            const string moneda = "#,##0.00";
            const string fecha = "dd/mm/yyyy";

            using (var p = new ExcelPackage())
            {
                // ---------------------------------------------------------- Hoja 1: Adecuaciones
                var ws = p.Workbook.Worksheets.Add("Adecuaciones");
                string[] enc = { "ADECUACION", "OFICIO DE AUTORIZACION", "FECHA DE OFICIO", "Fecha adecuación", "Mes", "Tipo", "Tipo (nombre)", "Total",
                                 "Estatus", "Movimientos", "Concepto" };
                for (int c = 0; c < enc.Length; c++) ws.Cells[1, c + 1].Value = enc[c];
                var cab = ws.Cells[1, 1, 1, 8];
                cab.Style.Font.Bold = true; cab.Style.Font.Color.SetColor(Color.White);
                cab.Style.Fill.PatternType = ExcelFillStyle.Solid; cab.Style.Fill.BackgroundColor.SetColor(guinda);
                var extra = ws.Cells[1, 9, 1, enc.Length];
                extra.Style.Font.Bold = true; extra.Style.Font.Color.SetColor(Color.White);
                extra.Style.Fill.PatternType = ExcelFillStyle.Solid; extra.Style.Fill.BackgroundColor.SetColor(gris);

                int r = 2;
                foreach (var a in filas)
                {
                    ws.Cells[r, 1].Value = a.NumSolicitud;
                    ws.Cells[r, 2].Value = string.IsNullOrWhiteSpace(a.NumOficio) ? null : a.NumOficio.Trim();
                    if (a.FechaOficio.HasValue) ws.Cells[r, 3].Value = a.FechaOficio.Value.Date;
                    ws.Cells[r, 4].Value = a.Fecha.Date;
                    ws.Cells[r, 5].Value = Meses[a.Fecha.Month - 1];
                    ws.Cells[r, 6].Value = a.TipoClave;
                    ws.Cells[r, 7].Value = Capitalizar(a.TipoNombre);
                    ws.Cells[r, 8].Value = a.Total;
                    ws.Cells[r, 9].Value = a.Estatus;
                    ws.Cells[r, 10].Value = a.Movimientos;
                    ws.Cells[r, 11].Value = a.Concepto;
                    r++;
                }
                int ultima = r - 1;
                if (filas.Count > 0)
                {
                    ws.Cells[2, 3, ultima, 4].Style.Numberformat.Format = fecha;
                    ws.Cells[2, 8, ultima, 8].Style.Numberformat.Format = moneda;
                    ws.Cells[1, 1, ultima, enc.Length].AutoFilter = true;
                }
                ws.View.FreezePanes(2, 2);
                double[] anchos = { 19, 26, 15, 16, 12, 7, 20, 17, 13, 12, 80 };
                for (int c = 0; c < anchos.Length; c++) ws.Column(c + 1).Width = anchos[c];

                // ---------------------------------------------------------- Hoja 2: Resumen
                var rs = p.Workbook.Worksheets.Add("Resumen");
                rs.Cells[1, 1].Value = "REPORTE DE ADECUACIONES · EJERCICIO " + ejercicio;
                rs.Cells[1, 1].Style.Font.Bold = true; rs.Cells[1, 1].Style.Font.Size = 14; rs.Cells[1, 1].Style.Font.Color.SetColor(guinda);
                rs.Cells[2, 1].Value = "Generado: " + DateTime.Now.ToString("dd/MM/yyyy HH:mm") + "  ·  Usuario: " + (usuario ?? "");
                rs.Cells[3, 1].Value = "Filtros: " + (string.IsNullOrWhiteSpace(filtros) ? "ninguno (todas las adecuaciones del ejercicio)" : filtros);
                rs.Cells[2, 1, 3, 1].Style.Font.Color.SetColor(gris);

                int rr = 5;
                rr = Tabla(rs, rr, "Por tipo", filas.GroupBy(a => a.TipoClave + " · " + Capitalizar(a.TipoNombre)).OrderBy(g => g.Key), guinda, moneda);
                rr = Tabla(rs, rr + 1, "Por estatus", filas.GroupBy(a => a.Estatus).OrderBy(g => g.Key), guinda, moneda);
                rr = Tabla(rs, rr + 1, "Por mes de la adecuación", filas.GroupBy(a => a.Fecha.Month).OrderBy(g => g.Key)
                                       .Select(g => new Agrupado(Meses[g.Key - 1], g)), guinda, moneda);
                int sinOficio = filas.Count(a => string.IsNullOrWhiteSpace(a.NumOficio));
                rs.Cells[rr + 1, 1].Value = "Sin oficio de autorización"; rs.Cells[rr + 1, 2].Value = sinOficio;
                rs.Cells[rr + 2, 1].Value = "Oficio sin fecha"; rs.Cells[rr + 2, 2].Value = filas.Count(a => !string.IsNullOrWhiteSpace(a.NumOficio) && !a.FechaOficio.HasValue);
                rs.Column(1).Width = 38; rs.Column(2).Width = 14; rs.Column(3).Width = 20;

                return p.GetAsByteArray();
            }
        }

        private class Agrupado
        {
            public string Key; public List<AdecuacionResumenDto> Items;
            public Agrupado(string k, IEnumerable<AdecuacionResumenDto> i) { Key = k; Items = i.ToList(); }
        }

        private static int Tabla(ExcelWorksheet rs, int fila, string titulo, IEnumerable<IGrouping<string, AdecuacionResumenDto>> grupos, Color color, string moneda)
        {
            return Tabla(rs, fila, titulo, grupos.Select(g => new Agrupado(g.Key, g)), color, moneda);
        }

        private static int Tabla(ExcelWorksheet rs, int fila, string titulo, IEnumerable<Agrupado> grupos, Color color, string moneda)
        {
            rs.Cells[fila, 1].Value = titulo; rs.Cells[fila, 2].Value = "Adecuaciones"; rs.Cells[fila, 3].Value = "Total";
            var h = rs.Cells[fila, 1, fila, 3];
            h.Style.Font.Bold = true; h.Style.Font.Color.SetColor(Color.White);
            h.Style.Fill.PatternType = ExcelFillStyle.Solid; h.Style.Fill.BackgroundColor.SetColor(color);
            int r = fila + 1, n = 0; decimal t = 0;
            foreach (var g in grupos)
            {
                rs.Cells[r, 1].Value = g.Key; rs.Cells[r, 2].Value = g.Items.Count; rs.Cells[r, 3].Value = g.Items.Sum(a => a.Total);
                rs.Cells[r, 3].Style.Numberformat.Format = moneda;
                n += g.Items.Count; t += g.Items.Sum(a => a.Total); r++;
            }
            rs.Cells[r, 1].Value = "Total"; rs.Cells[r, 2].Value = n; rs.Cells[r, 3].Value = t;
            rs.Cells[r, 3].Style.Numberformat.Format = moneda;
            rs.Cells[r, 1, r, 3].Style.Font.Bold = true; rs.Cells[r, 1, r, 3].Style.Border.Top.Style = ExcelBorderStyle.Thin;
            return r + 1;
        }

        /// <summary>"LIBERACIÓN" → "Liberación" (igual que en su archivo).</summary>
        private static string Capitalizar(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return s;
            s = s.Trim().ToLower(new CultureInfo("es-MX"));
            return char.ToUpper(s[0]) + s.Substring(1);
        }
    }
}
