using System.Collections.Generic;

namespace SIAP.Models
{
    /// <summary>
    /// Una tabla de reporte tal como se ve en pantalla (tabla dinámica ya agrupada, filtrada y con subtotales),
    /// para exportarla a Excel. La arma la pantalla; el servidor solo le da formato.
    /// </summary>
    public class ReporteTablaDto
    {
        public string Titulo { get; set; }
        /// <summary>Línea debajo del título: ejercicio, filtros aplicados, etc.</summary>
        public string Subtitulo { get; set; }
        public string Hoja { get; set; }
        /// <summary>Encabezados de las columnas de texto (los campos activos, en orden).</summary>
        public List<string> Campos { get; set; } = new List<string>();
        /// <summary>Encabezados de las columnas de importes.</summary>
        public List<string> Valores { get; set; } = new List<string>();
        public List<ReporteFilaDto> Filas { get; set; } = new List<ReporteFilaDto>();
    }

    public class ReporteFilaDto
    {
        /// <summary>d = detalle, s = subtotal de un grupo, t = total general.</summary>
        public string Tipo { get; set; }
        /// <summary>Nivel de agrupación (0 = primer campo).</summary>
        public int Nivel { get; set; }
        public List<string> Celdas { get; set; } = new List<string>();
        public List<decimal?> Importes { get; set; } = new List<decimal?>();
    }
}
