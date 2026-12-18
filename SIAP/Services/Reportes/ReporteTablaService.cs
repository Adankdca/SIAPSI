using System;
using System.Drawing;
using System.Linq;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using SIAP.Models;

namespace SIAP.Services.Reportes
{
    /// <summary>
    /// Excel de una tabla de reporte (tabla dinámica de la pantalla): título, filtros, encabezados, detalle,
    /// subtotales en negritas con agrupación (esquema de Excel para contraer/expandir) y total general.
    /// Queda lista para imprimir: horizontal, ajustada al ancho de la hoja y con los encabezados en cada página.
    /// Sirve para todos los reportes del módulo Reportes.
    /// </summary>
    public class ReporteTablaService
    {
        public byte[] Excel(ReporteTablaDto t, string usuario)
        {
            var guinda = Color.FromArgb(0x9F, 0x22, 0x41);
            var dorado = Color.FromArgb(0xBC, 0x95, 0x5C);
            var crema = Color.FromArgb(0xF8, 0xF5, 0xEF);
            var subt = Color.FromArgb(0xEE, 0xF4, 0xF2);
            const string formato = "#,##0.00;[Red]-#,##0.00";
            int nCampos = t.Campos.Count, nValores = t.Valores.Count, nc = Math.Max(1, nCampos + nValores);

            using (var p = new ExcelPackage())
            {
                string hoja = string.IsNullOrWhiteSpace(t.Hoja) ? "Reporte" : new string(t.Hoja.Where(ch => "[]:*?/\\".IndexOf(ch) < 0).ToArray());
                var ws = p.Workbook.Worksheets.Add(hoja.Length > 31 ? hoja.Substring(0, 31) : hoja);
                ws.Cells[1, 1].Value = "SECRETARÍA DE INFRAESTRUCTURA · SIAP";
                ws.Cells[2, 1].Value = (t.Titulo ?? "Reporte").ToUpperInvariant();
                ws.Cells[3, 1].Value = (t.Subtitulo ?? "") + "  ·  Generó: " + (usuario ?? "") + "  ·  " + DateTime.Now.ToString("dd/MM/yyyy HH:mm");
                ws.Cells[1, 1].Style.Font.Bold = true; ws.Cells[1, 1].Style.Font.Color.SetColor(guinda);
                ws.Cells[2, 1].Style.Font.Bold = true; ws.Cells[2, 1].Style.Font.Size = 14;
                ws.Cells[3, 1].Style.Font.Italic = true; ws.Cells[3, 1].Style.Font.Color.SetColor(Color.DimGray);

                const int fe = 5;
                for (int c = 0; c < nCampos; c++) ws.Cells[fe, c + 1].Value = t.Campos[c].ToUpperInvariant();
                for (int c = 0; c < nValores; c++) ws.Cells[fe, nCampos + c + 1].Value = t.Valores[c].ToUpperInvariant();
                var cab = ws.Cells[fe, 1, fe, nc];
                cab.Style.Font.Bold = true; cab.Style.Font.Color.SetColor(Color.White); cab.Style.WrapText = true;
                cab.Style.Fill.PatternType = ExcelFillStyle.Solid; cab.Style.Fill.BackgroundColor.SetColor(guinda);
                cab.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                ws.Row(fe).Height = 30;

                int r = fe + 1;
                foreach (var f in t.Filas)
                {
                    for (int c = 0; c < nCampos && c < f.Celdas.Count; c++) ws.Cells[r, c + 1].Value = f.Celdas[c];
                    for (int c = 0; c < nValores && c < f.Importes.Count; c++)
                        if (f.Importes[c].HasValue) ws.Cells[r, nCampos + c + 1].Value = f.Importes[c].Value;
                    var fila = ws.Cells[r, 1, r, nc];
                    if (f.Tipo == "s")
                    {
                        fila.Style.Font.Bold = true;
                        fila.Style.Fill.PatternType = ExcelFillStyle.Solid; fila.Style.Fill.BackgroundColor.SetColor(subt);
                        fila.Style.Border.Top.Style = ExcelBorderStyle.Hair;
                    }
                    else if (f.Tipo == "t")
                    {
                        fila.Style.Font.Bold = true;
                        fila.Style.Fill.PatternType = ExcelFillStyle.Solid; fila.Style.Fill.BackgroundColor.SetColor(crema);
                        fila.Style.Border.Top.Style = ExcelBorderStyle.Thin; fila.Style.Border.Bottom.Style = ExcelBorderStyle.Double;
                    }
                    // Esquema: el detalle y los subtotales internos se pueden contraer
                    int nivelEsquema = f.Tipo == "t" ? 0 : f.Tipo == "s" ? Math.Min(7, f.Nivel) : Math.Min(7, Math.Max(1, nCampos - 1));
                    if (nivelEsquema > 0) ws.Row(r).OutlineLevel = nivelEsquema;
                    r++;
                }
                int ultima = r - 1;
                if (nValores > 0 && ultima > fe) ws.Cells[fe + 1, nCampos + 1, ultima, nc].Style.Numberformat.Format = formato;
                if (ultima > fe) ws.Cells[fe, 1, ultima, nc].Style.Border.BorderAround(ExcelBorderStyle.Thin, dorado);
                ws.OutLineSummaryBelow = true;

                for (int c = 1; c <= nCampos; c++)
                {
                    bool clave = t.Campos[c - 1].IndexOf("clave", StringComparison.OrdinalIgnoreCase) >= 0;
                    ws.Column(c).Width = clave ? 62 : 24;
                    if (clave && ultima > fe) ws.Cells[fe + 1, c, ultima, c].Style.Font.Name = "Consolas";
                }
                for (int c = nCampos + 1; c <= nc; c++) ws.Column(c).Width = 18;
                ws.View.FreezePanes(fe + 1, 1);

                // Impresión
                ws.PrinterSettings.Orientation = eOrientation.Landscape;
                ws.PrinterSettings.PaperSize = ePaperSize.Letter;
                ws.PrinterSettings.FitToPage = true; ws.PrinterSettings.FitToWidth = 1; ws.PrinterSettings.FitToHeight = 0;
                ws.PrinterSettings.RepeatRows = ws.Cells[fe + ":" + fe];
                ws.PrinterSettings.TopMargin = 0.5; ws.PrinterSettings.BottomMargin = 0.6;   // EPPlus 8: double (pulgadas)
                ws.PrinterSettings.LeftMargin = 0.4; ws.PrinterSettings.RightMargin = 0.4;
                ws.HeaderFooter.OddFooter.LeftAlignedText = t.Titulo ?? "";
                ws.HeaderFooter.OddFooter.RightAlignedText = "Página " + ExcelHeaderFooter.PageNumber + " de " + ExcelHeaderFooter.NumberOfPages;
                return p.GetAsByteArray();
            }
        }
    }
}
