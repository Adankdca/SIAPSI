using System;
using System.Collections.Generic;

namespace SIAP.Models
{
    /// <summary>Un renglón del archivo maestro: una clave de presupuestocalendarizado con sus importes.</summary>
    public class MaestroFilaDto
    {
        public int Id { get; set; }
        public string ClavePresupuestal { get; set; }
        public decimal Aprobado { get; set; }
        public decimal PorLiberar { get; set; }
        public decimal Liberado { get; set; }
        public decimal Enero { get; set; }
        public decimal Febrero { get; set; }
        public decimal Marzo { get; set; }
        public decimal Abril { get; set; }
        public decimal Mayo { get; set; }
        public decimal Junio { get; set; }
        public decimal Julio { get; set; }
        public decimal Agosto { get; set; }
        public decimal Septiembre { get; set; }
        public decimal Octubre { get; set; }
        public decimal Noviembre { get; set; }
        public decimal Diciembre { get; set; }
        public decimal Aumentos { get; set; }
        public decimal Disminuciones { get; set; }
        public decimal Modificado { get; set; }
        public decimal Ministrado { get; set; }
        /// <summary>Comprometido, devengado (gastos) y pagado: del módulo de gastos (vista vw_ejercido_clave_mes, script 16).</summary>
        public decimal Comprometido { get; set; }
        public decimal Devengado { get; set; }
        public decimal Pagado { get; set; }
        /// <summary>Ministrado − devengado (= ministrado − (cancelado + gastos), igual que en el detalle de la clave).</summary>
        public decimal Disponibilidad { get; set; }
        public decimal Economias { get; set; }
        public int Ejercicio { get; set; }
        /// <summary>Liberado (calendarizado en meses) − ministrado: lo que falta de ministrar a la clave.</summary>
        public decimal PorMinistrar { get; set; }
        /// <summary>Lo ministrado en cada mes (0 = enero ... 11 = diciembre), de las ministraciones registradas.</summary>
        public decimal[] MinistradoMeses { get; set; } = new decimal[12];
        /// <summary>Lo que llegará al registrar adecuaciones que están en trámite (todavía no se puede ministrar).</summary>
        public decimal PorRecibir { get; set; }
        /// <summary>Valores de los segmentos principales (UR, PP, PF, FF, MPIO, OG) para filtrar y agrupar.</summary>
        public Dictionary<string, string> Seg { get; set; } = new Dictionary<string, string>();
    }

    public class MaestroDto
    {
        public int Ejercicio { get; set; }
        public DateTime FechaCorte { get; set; }
        public List<MaestroFilaDto> Filas { get; set; } = new List<MaestroFilaDto>();
        /// <summary>Por segmento: valor → descripción del catálogo (para filtros y gráficas).</summary>
        public Dictionary<string, Dictionary<string, string>> Catalogos { get; set; } = new Dictionary<string, Dictionary<string, string>>();
        /// <summary>Nombre de cada segmento (UR = Unidad Responsable, etc.).</summary>
        public Dictionary<string, string> NombresSegmento { get; set; } = new Dictionary<string, string>();
        public int AdecuacionesEnTramite { get; set; }
    }

    /// <summary>Exportación: las claves que están en pantalla (ya filtradas), en el orden de la pantalla.</summary>
    public class MaestroExcelRequest
    {
        public int Anio { get; set; }
        public List<int> Ids { get; set; } = new List<int>();
        /// <summary>Texto con los filtros aplicados, para el encabezado del Excel.</summary>
        public string Filtros { get; set; }
    }
}
