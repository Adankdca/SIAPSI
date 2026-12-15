using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Dapper;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using SIAP.Models;
using SIAP.Repositories;

namespace SIAP.Services
{
    /// <summary>
    /// Archivo maestro: cómo están los recursos de cada clave (presupuestocalendarizado) en el ejercicio.
    /// El ministrado se toma del detalle por clave de las ministraciones registradas (vista vw_ministrado_clave_mes, script 15).
    /// </summary>
    public class ArchivoMaestroService
    {
        /// <summary>Segmentos con los que se filtra y se agrupa en la pantalla.</summary>
        public static readonly string[] Segmentos = { "UR", "PP", "PF", "FF", "OG", "MPIO" };

        private static readonly string[] Meses = { "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre" };

        private const string SqlFilas = @"
            SELECT p.Id, p.ClavePresupuestal,
                   ISNULL(p.Aprobado,0) AS Aprobado, ISNULL(p.PorLiberar,0) AS PorLiberar, ISNULL(p.Liberado,0) AS Liberado,
                   ISNULL(p.Enero,0) AS Enero, ISNULL(p.Febrero,0) AS Febrero, ISNULL(p.Marzo,0) AS Marzo, ISNULL(p.Abril,0) AS Abril,
                   ISNULL(p.Mayo,0) AS Mayo, ISNULL(p.Junio,0) AS Junio, ISNULL(p.Julio,0) AS Julio, ISNULL(p.Agosto,0) AS Agosto,
                   ISNULL(p.Septiembre,0) AS Septiembre, ISNULL(p.Octubre,0) AS Octubre, ISNULL(p.Noviembre,0) AS Noviembre, ISNULL(p.Diciembre,0) AS Diciembre,
                   ISNULL(p.Aumentos,0) AS Aumentos, ISNULL(p.Disminuciones,0) AS Disminuciones, ISNULL(p.Modificado,0) AS Modificado,
                   ISNULL(m.Ministrado,0) AS Ministrado,
                   ISNULL(p.Devengado,0) AS Devengado, ISNULL(p.Pagado,0) AS Pagado, ISNULL(p.Disponibilidad,0) AS Disponibilidad,
                   ISNULL(p.Economias,0) AS Economias, p.Ejercicio,
                   ISNULL(r.PorRecibir,0) AS PorRecibir
            FROM dbo.presupuestocalendarizado p
            OUTER APPLY (SELECT SUM(x.Ministrado) AS Ministrado FROM dbo.vw_ministrado_clave_mes x
                         WHERE x.PresupuestoCalendarizadoId = p.Id AND x.Ejercicio = p.Ejercicio) m
            OUTER APPLY (SELECT SUM(f.PorLiberar + f.Enero + f.Febrero + f.Marzo + f.Abril + f.Mayo + f.Junio + f.Julio + f.Agosto
                                    + f.Septiembre + f.Octubre + f.Noviembre + f.Diciembre) AS PorRecibir
                         FROM dbo.presupuesto_afectaciones f WHERE f.PresupuestoCalendarizadoId = p.Id AND f.Estado = N'PENDIENTE') r
            WHERE p.Ejercicio = @anio";

        public MaestroDto Datos(int anio)
        {
            var dto = new MaestroDto { Ejercicio = anio, FechaCorte = DateTime.Now };
            using (var db = DbConnectionFactory.GetSqlConnection())
            {
                db.Open();
                dto.Filas = db.Query<MaestroFilaDto>(SqlFilas + " ORDER BY p.ClavePresupuestal", new { anio }).ToList();
                var porId = dto.Filas.ToDictionary(f => f.Id);
                foreach (var s in db.Query(@"
                        SELECT s.PresupuestoCalendarizadoId AS Id, s.Abreviatura, s.Valor
                        FROM dbo.presupuesto_segmentos s
                        JOIN dbo.presupuestocalendarizado p ON p.Id = s.PresupuestoCalendarizadoId
                        WHERE p.Ejercicio = @anio AND s.Abreviatura IN @Segmentos", new { anio, Segmentos }))
                {
                    MaestroFilaDto f;
                    if (porId.TryGetValue((int)s.Id, out f)) f.Seg[(string)s.Abreviatura] = (string)s.Valor;
                }
                // Lo ministrado por mes de cada clave (ministraciones registradas) y lo que falta por ministrar
                foreach (var m in db.Query("SELECT PresupuestoCalendarizadoId AS Id, CAST(Mes AS INT) AS Mes, Ministrado FROM dbo.vw_ministrado_clave_mes WHERE Ejercicio = @anio", new { anio }))
                {
                    MaestroFilaDto f; int mes = (int)m.Mes;
                    if (porId.TryGetValue((int)m.Id, out f) && mes >= 1 && mes <= 12) f.MinistradoMeses[mes - 1] += (decimal)m.Ministrado;
                }
                foreach (var f in dto.Filas) f.PorMinistrar = f.Liberado - f.Ministrado;
                dto.AdecuacionesEnTramite = db.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.adecuaciones WHERE Ejercicio = @anio AND EstatusId = 2", new { anio });
            }
            var consulta = new PresupuestoConsultaService();
            var estructura = new EstructuraClaveRepository().ObtenerEstructura(anio);
            foreach (var abrev in Segmentos)
            {
                var est = estructura.FirstOrDefault(e => e.Abreviatura == abrev);
                if (est != null) dto.NombresSegmento[abrev] = est.Nombre;
                try
                {
                    dto.Catalogos[abrev] = consulta.OpcionesSegmento(anio, abrev)
                        .GroupBy(o => o.Valor).ToDictionary(g => g.Key, g => g.First().Descripcion);
                }
                catch { dto.Catalogos[abrev] = new Dictionary<string, string>(); }
            }
            return dto;
        }

        // ------------------------------------------------------------------ Excel

        /// <summary>
        /// Excel del archivo maestro con las claves indicadas (las que están en pantalla), en ese orden.
        /// Hoja "Archivo maestro": los campos de presupuestocalendarizado, con totales que se recalculan al filtrar en Excel.
        /// Hoja "Resumen": totales generales y calendario por mes (calendarizado, ministrado y por ministrar).
        /// Hoja "Calendario vs ministrado": por clave, cada mes con lo calendarizado y lo ministrado, y los totales del año.
        /// </summary>
        public byte[] Excel(MaestroExcelRequest req, string usuario)
        {
            var datos = Datos(req.Anio);
            var orden = (req.Ids ?? new List<int>()).Select((id, i) => new { id, i }).GroupBy(x => x.id).ToDictionary(g => g.Key, g => g.First().i);
            var filas = orden.Count == 0 ? datos.Filas
                : datos.Filas.Where(f => orden.ContainsKey(f.Id)).OrderBy(f => orden[f.Id]).ToList();

            var guinda = Color.FromArgb(0x9F, 0x22, 0x41);
            var verde = Color.FromArgb(0x23, 0x5B, 0x4E);
            var dorado = Color.FromArgb(0xBC, 0x95, 0x5C);
            var crema = Color.FromArgb(0xF8, 0xF5, 0xEF);
            const string formato = "#,##0.00;[Red]-#,##0.00";

            using (var p = new ExcelPackage())
            {
                // ---------------------------------------------------------- Hoja 1: Archivo maestro
                var ws = p.Workbook.Worksheets.Add("Archivo maestro");
                string[] enc = { "Id", "ClavePresupuestal", "Aprobado", "PorLiberar", "Liberado", "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio",
                                 "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre", "Aumentos", "Disminuciones", "Modificado",
                                 "Ministrado", "Devengado", "Pagado", "Disponibilidad", "Economias", "Ejercicio", "PorMinistrar" };
                int nc = enc.Length;
                ws.Cells[1, 1].Value = "SECRETARÍA DE INFRAESTRUCTURA · SIAP";
                ws.Cells[2, 1].Value = "ARCHIVO MAESTRO DEL PRESUPUESTO · EJERCICIO " + req.Anio;
                ws.Cells[3, 1].Value = "Corte: " + datos.FechaCorte.ToString("dd/MM/yyyy HH:mm") + "  ·  Generó: " + (usuario ?? "") +
                                       "  ·  Claves: " + filas.Count + (string.IsNullOrWhiteSpace(req.Filtros) ? "" : "  ·  Filtros: " + req.Filtros);
                ws.Cells[1, 1, 1, nc].Merge = true; ws.Cells[2, 1, 2, nc].Merge = true; ws.Cells[3, 1, 3, nc].Merge = true;
                ws.Cells[1, 1].Style.Font.Bold = true; ws.Cells[1, 1].Style.Font.Size = 12; ws.Cells[1, 1].Style.Font.Color.SetColor(guinda);
                ws.Cells[2, 1].Style.Font.Bold = true; ws.Cells[2, 1].Style.Font.Size = 14;
                ws.Cells[3, 1].Style.Font.Italic = true; ws.Cells[3, 1].Style.Font.Color.SetColor(Color.DimGray);

                const int filaEnc = 5;
                for (int c = 0; c < nc; c++) ws.Cells[filaEnc, c + 1].Value = enc[c];
                var cab = ws.Cells[filaEnc, 1, filaEnc, nc];
                cab.Style.Font.Bold = true; cab.Style.Font.Color.SetColor(Color.White);
                cab.Style.Fill.PatternType = ExcelFillStyle.Solid; cab.Style.Fill.BackgroundColor.SetColor(guinda);
                cab.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                // Grupos de columnas con otro tono: meses en dorado, ejercido en verde
                var meses = ws.Cells[filaEnc, 6, filaEnc, 17]; meses.Style.Fill.BackgroundColor.SetColor(dorado);
                var ejercido = ws.Cells[filaEnc, 21, filaEnc, 25]; ejercido.Style.Fill.BackgroundColor.SetColor(verde);

                int r = filaEnc + 1;
                foreach (var f in filas)
                {
                    object[] v = { f.Id, f.ClavePresupuestal, f.Aprobado, f.PorLiberar, f.Liberado, f.Enero, f.Febrero, f.Marzo, f.Abril, f.Mayo, f.Junio,
                                   f.Julio, f.Agosto, f.Septiembre, f.Octubre, f.Noviembre, f.Diciembre, f.Aumentos, f.Disminuciones, f.Modificado,
                                   f.Ministrado, f.Devengado, f.Pagado, f.Disponibilidad, f.Economias, f.Ejercicio, f.PorMinistrar };
                    for (int c = 0; c < nc; c++) ws.Cells[r, c + 1].Value = v[c];
                    r++;
                }
                int ultima = r - 1;
                if (filas.Count > 0)
                {
                    ws.Cells[filaEnc + 1, 3, ultima, 25].Style.Numberformat.Format = formato;
                    ws.Cells[filaEnc + 1, 27, ultima, 27].Style.Numberformat.Format = formato;
                    ws.Cells[filaEnc + 1, 2, ultima, 2].Style.Font.Name = "Consolas";
                }
                // Totales: SUBTOTAL(109, ...) suma solo lo visible, así se recalculan al filtrar en Excel
                int filaTot = ultima + 1;
                ws.Cells[filaTot, 2].Value = "TOTAL (" + filas.Count + " claves)";
                for (int c = 3; c <= 25; c++)
                {
                    string col = Columna(c);
                    ws.Cells[filaTot, c].Formula = filas.Count == 0 ? "0" : "SUBTOTAL(109," + col + (filaEnc + 1) + ":" + col + ultima + ")";
                }
                ws.Cells[filaTot, 27].Formula = filas.Count == 0 ? "0" : "SUBTOTAL(109,AA" + (filaEnc + 1) + ":AA" + ultima + ")";
                ws.Cells[filaTot, 27].Style.Numberformat.Format = formato;
                var encPm = ws.Cells[filaEnc, 27]; encPm.Style.Fill.BackgroundColor.SetColor(verde);
                var tot = ws.Cells[filaTot, 1, filaTot, nc];
                tot.Style.Font.Bold = true; tot.Style.Fill.PatternType = ExcelFillStyle.Solid; tot.Style.Fill.BackgroundColor.SetColor(crema);
                tot.Style.Border.Top.Style = ExcelBorderStyle.Thin; tot.Style.Border.Bottom.Style = ExcelBorderStyle.Double;
                ws.Cells[filaTot, 3, filaTot, 25].Style.Numberformat.Format = formato;

                if (filas.Count > 0) ws.Cells[filaEnc, 1, ultima, nc].AutoFilter = true;
                ws.View.FreezePanes(filaEnc + 1, 3);
                ws.Column(1).Width = 8; ws.Column(2).Width = 66;
                for (int c = 3; c <= 25; c++) ws.Column(c).Width = 17;
                ws.Column(26).Width = 10; ws.Column(27).Width = 17;

                // ---------------------------------------------------------- Hoja 2: Resumen
                var rs = p.Workbook.Worksheets.Add("Resumen");
                rs.Cells[1, 1].Value = "ARCHIVO MAESTRO · RESUMEN · EJERCICIO " + req.Anio;
                rs.Cells[1, 1].Style.Font.Bold = true; rs.Cells[1, 1].Style.Font.Size = 14; rs.Cells[1, 1].Style.Font.Color.SetColor(guinda);
                rs.Cells[2, 1].Value = ws.Cells[3, 1].Value;
                rs.Cells[2, 1].Style.Font.Italic = true; rs.Cells[2, 1].Style.Font.Color.SetColor(Color.DimGray);

                Func<Func<MaestroFilaDto, decimal>, decimal> S = sel => filas.Sum(sel);
                decimal modificado = S(f => f.Modificado);
                var conceptos = new List<Tuple<string, decimal, string>>
                {
                    Tuple.Create("Aprobado", S(f => f.Aprobado), "Presupuesto inicial"),
                    Tuple.Create("Aumentos", S(f => f.Aumentos), "Por adecuaciones registradas"),
                    Tuple.Create("Disminuciones", S(f => f.Disminuciones), "Por adecuaciones"),
                    Tuple.Create("Modificado", modificado, "Aprobado + aumentos − disminuciones"),
                    Tuple.Create("Liberado (calendarizado en meses)", S(f => f.Liberado), "% del modificado"),
                    Tuple.Create("Por liberar", S(f => f.PorLiberar), "% del modificado"),
                    Tuple.Create("Ministrado", S(f => f.Ministrado), "% del modificado"),
                    Tuple.Create("Devengado", S(f => f.Devengado), "% del modificado"),
                    Tuple.Create("Pagado", S(f => f.Pagado), "% del modificado"),
                    Tuple.Create("Disponibilidad", S(f => f.Disponibilidad), "Modificado − devengado"),
                    Tuple.Create("Economías", S(f => f.Economias), ""),
                    Tuple.Create("Por recibir (adecuaciones en trámite)", S(f => f.PorRecibir), "Aún no se puede ministrar")
                };
                rs.Cells[4, 1].Value = "Concepto"; rs.Cells[4, 2].Value = "Importe"; rs.Cells[4, 3].Value = "% del modificado"; rs.Cells[4, 4].Value = "Nota";
                int rr = 5;
                foreach (var cpt in conceptos)
                {
                    rs.Cells[rr, 1].Value = cpt.Item1; rs.Cells[rr, 2].Value = cpt.Item2; rs.Cells[rr, 4].Value = cpt.Item3;
                    if (cpt.Item3.StartsWith("%") && modificado != 0) rs.Cells[rr, 3].Value = (double)(cpt.Item2 / modificado);
                    if (cpt.Item1 == "Modificado") rs.Cells[rr, 1, rr, 4].Style.Font.Bold = true;
                    rr++;
                }
                Encabezado(rs.Cells[4, 1, 4, 4], guinda);
                rs.Cells[5, 2, rr - 1, 2].Style.Numberformat.Format = formato;
                rs.Cells[5, 3, rr - 1, 3].Style.Numberformat.Format = "0.0%";

                rr += 1;
                int filaCal = rr;
                rs.Cells[rr, 1].Value = "Calendario"; rs.Cells[rr, 2].Value = "Importe"; rs.Cells[rr, 3].Value = "Acumulado";
                rs.Cells[rr, 4].Value = "Ministrado"; rs.Cells[rr, 5].Value = "Por ministrar";
                Encabezado(rs.Cells[rr, 1, rr, 5], dorado);
                rr++;
                decimal acum = 0;
                rs.Cells[rr, 1].Value = "Por liberar"; rs.Cells[rr, 2].Value = S(f => f.PorLiberar); rr++;
                var porMes = new Func<MaestroFilaDto, decimal>[] { f => f.Enero, f => f.Febrero, f => f.Marzo, f => f.Abril, f => f.Mayo, f => f.Junio,
                                                                   f => f.Julio, f => f.Agosto, f => f.Septiembre, f => f.Octubre, f => f.Noviembre, f => f.Diciembre };
                for (int i = 0; i < 12; i++)
                {
                    decimal v = S(porMes[i]); acum += v;
                    decimal mi = filas.Sum(f => f.MinistradoMeses[i]);
                    rs.Cells[rr, 1].Value = Meses[i]; rs.Cells[rr, 2].Value = v; rs.Cells[rr, 3].Value = acum;
                    rs.Cells[rr, 4].Value = mi; rs.Cells[rr, 5].Value = v - mi; rr++;
                }
                rs.Cells[rr, 1].Value = "Total"; rs.Cells[rr, 2].Formula = "SUM(B" + (filaCal + 1) + ":B" + (rr - 1) + ")";
                rs.Cells[rr, 4].Formula = "SUM(D" + (filaCal + 1) + ":D" + (rr - 1) + ")";
                rs.Cells[rr, 5].Formula = "SUM(E" + (filaCal + 2) + ":E" + (rr - 1) + ")";
                rs.Cells[rr, 1, rr, 5].Style.Font.Bold = true; rs.Cells[rr, 1, rr, 5].Style.Border.Top.Style = ExcelBorderStyle.Thin;
                rs.Cells[filaCal + 1, 2, rr, 5].Style.Numberformat.Format = formato;
                rs.Column(1).Width = 40; rs.Column(2).Width = 22; rs.Column(3).Width = 20; rs.Column(4).Width = 36; rs.Column(5).Width = 20;

                // ---------------------------------------------------------- Hoja 3: Calendario vs ministrado (por clave y mes)
                var cv = p.Workbook.Worksheets.Add("Calendario vs ministrado");
                cv.Cells[1, 1].Value = "CALENDARIZADO Y MINISTRADO POR MES · EJERCICIO " + req.Anio;
                cv.Cells[1, 1].Style.Font.Bold = true; cv.Cells[1, 1].Style.Font.Size = 14; cv.Cells[1, 1].Style.Font.Color.SetColor(guinda);
                cv.Cells[2, 1].Value = ws.Cells[3, 1].Value;
                cv.Cells[2, 1].Style.Font.Italic = true; cv.Cells[2, 1].Style.Font.Color.SetColor(Color.DimGray);
                const int e1 = 4, e2 = 5;          // dos renglones de encabezado: mes / calendarizado-ministrado
                cv.Cells[e1, 1].Value = "Id"; cv.Cells[e1, 2].Value = "ClavePresupuestal";
                cv.Cells[e1, 1, e2, 1].Merge = true; cv.Cells[e1, 2, e2, 2].Merge = true;
                for (int i = 0; i < 12; i++)
                {
                    int c0 = 3 + i * 2;
                    cv.Cells[e1, c0].Value = Meses[i]; cv.Cells[e1, c0, e1, c0 + 1].Merge = true;
                    cv.Cells[e2, c0].Value = "Calendarizado"; cv.Cells[e2, c0 + 1].Value = "Ministrado";
                }
                int cl = 27;                        // totales del año
                cv.Cells[e1, cl].Value = "Total del año"; cv.Cells[e1, cl, e1, cl + 2].Merge = true;
                cv.Cells[e2, cl].Value = "Liberado"; cv.Cells[e2, cl + 1].Value = "Ministrado"; cv.Cells[e2, cl + 2].Value = "Por ministrar";
                var cab2 = cv.Cells[e1, 1, e2, cl + 2];
                cab2.Style.Font.Bold = true; cab2.Style.Font.Color.SetColor(Color.White); cab2.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                cab2.Style.Fill.PatternType = ExcelFillStyle.Solid; cab2.Style.Fill.BackgroundColor.SetColor(guinda);
                for (int i = 0; i < 12; i++) cv.Cells[e2, 4 + i * 2].Style.Fill.BackgroundColor.SetColor(verde);
                cv.Cells[e1, cl, e2, cl + 2].Style.Fill.BackgroundColor.SetColor(dorado);
                var porMesCal = new Func<MaestroFilaDto, decimal>[] { f => f.Enero, f => f.Febrero, f => f.Marzo, f => f.Abril, f => f.Mayo, f => f.Junio,
                                                                      f => f.Julio, f => f.Agosto, f => f.Septiembre, f => f.Octubre, f => f.Noviembre, f => f.Diciembre };
                int rc = e2 + 1;
                foreach (var f in filas)
                {
                    cv.Cells[rc, 1].Value = f.Id; cv.Cells[rc, 2].Value = f.ClavePresupuestal;
                    for (int i = 0; i < 12; i++) { cv.Cells[rc, 3 + i * 2].Value = porMesCal[i](f); cv.Cells[rc, 4 + i * 2].Value = f.MinistradoMeses[i]; }
                    cv.Cells[rc, cl].Value = f.Liberado; cv.Cells[rc, cl + 1].Value = f.Ministrado; cv.Cells[rc, cl + 2].Value = f.PorMinistrar;
                    rc++;
                }
                int ultCv = rc - 1;
                cv.Cells[rc, 2].Value = "TOTAL (" + filas.Count + " claves)";
                for (int c = 3; c <= cl + 2; c++)
                    cv.Cells[rc, c].Formula = filas.Count == 0 ? "0" : "SUBTOTAL(109," + Columna(c) + (e2 + 1) + ":" + Columna(c) + ultCv + ")";
                var tot2 = cv.Cells[rc, 1, rc, cl + 2];
                tot2.Style.Font.Bold = true; tot2.Style.Fill.PatternType = ExcelFillStyle.Solid; tot2.Style.Fill.BackgroundColor.SetColor(crema);
                tot2.Style.Border.Top.Style = ExcelBorderStyle.Thin;
                cv.Cells[e2 + 1, 3, rc, cl + 2].Style.Numberformat.Format = formato;
                if (filas.Count > 0) { cv.Cells[e2, 1, ultCv, cl + 2].AutoFilter = true; cv.Cells[e2 + 1, 2, ultCv, 2].Style.Font.Name = "Consolas"; }
                cv.View.FreezePanes(e2 + 1, 3);
                cv.Column(1).Width = 8; cv.Column(2).Width = 66;
                for (int c = 3; c <= cl + 2; c++) cv.Column(c).Width = 15;

                return p.GetAsByteArray();
            }
        }

        private static void Encabezado(ExcelRange rango, Color color)
        {
            rango.Style.Font.Bold = true; rango.Style.Font.Color.SetColor(Color.White);
            rango.Style.Fill.PatternType = ExcelFillStyle.Solid; rango.Style.Fill.BackgroundColor.SetColor(color);
        }

        /// <summary>Letra de columna de Excel (1 = A, 27 = AA).</summary>
        private static string Columna(int n)
        {
            string s = "";
            while (n > 0) { int m = (n - 1) % 26; s = (char)('A' + m) + s; n = (n - 1) / 26; }
            return s;
        }
    }
}
