using System;
using System.Collections.Generic;
using SIAP.Services.Adecuaciones;

namespace SIAP.Models
{
    public static class EstatusAdecuacion
    {
        public const int Formulacion = 1, Tramite = 2, Registrada = 3, Cancelada = 4;
        public static string Nombre(int id)
        {
            switch (id) { case 1: return "En formulación"; case 2: return "En trámite"; case 3: return "Registrada"; case 4: return "Cancelada"; }
            return "";
        }
        /// <summary>Texto para la columna Estatus anterior (pantallas que todavía la leen).</summary>
        public static string Texto(int id)
        {
            switch (id) { case 1: return "EN FORMULACION"; case 2: return "EN TRAMITE"; case 3: return "REGISTRADA"; case 4: return "CANCELADA"; }
            return "";
        }
    }

    public class OficioAdecuacionDto
    {
        public int Id { get; set; }
        public int Ejercicio { get; set; }
        public string NumOficio { get; set; }
        public DateTime? Fecha { get; set; }
        public string Asunto { get; set; }
        public string OficioSolicitud { get; set; }
        public decimal? MontoAutorizado { get; set; }
        public string Observaciones { get; set; }
        public string ArchivoCaratula { get; set; }
        // Solo lectura
        public int Adecuaciones { get; set; }
        public decimal MontoAdecuaciones { get; set; }
    }

    /// <summary>Adecuación como la captura la pantalla o la entrega el importador de PDF.</summary>
    public class AdecuacionGuardarDto
    {
        public int Id { get; set; }                 // 0 = nueva
        public int? OficioId { get; set; }
        /// <summary>Si no viene OficioId: número del oficio de autorización; se busca y, si no existe, se da de alta.</summary>
        public string NumOficio { get; set; }
        public DateTime? FechaOficio { get; set; }
        public int Ejercicio { get; set; }
        public string TipoClave { get; set; }       // ET, EA, ER, EL, EC
        public string NumSolicitud { get; set; }
        public DateTime Fecha { get; set; }
        public decimal Total { get; set; }
        public string Concepto { get; set; }
        public string Origen { get; set; }          // MANUAL o PDF
        public string ArchivoPdf { get; set; }
        /// <summary>Solo para importación: 2 = en trámite, 3 = registrada. La captura manual siempre queda en formulación.</summary>
        public int? EstatusDestino { get; set; }
        /// <summary>
        /// Cancelación de ministración cuyo recurso usa esta adecuación (traspaso compensado ET o reducción líquida ER).
        /// Lo que cede es virtual (ya salió con la cancelación) y la adecuación debe ser por el total de la cancelación.
        /// </summary>
        public int? CancelacionId { get; set; }
        /// <summary>Si no viene CancelacionId: número del documento de cancelación (p. ej. 21111206OM10008).</summary>
        public string NumCancelacion { get; set; }
        public List<MovimientoAdecuacion> Movimientos { get; set; } = new List<MovimientoAdecuacion>();
        /// <summary>
        /// Con cancelación en un traspaso compensado: cuánto recibe cada clave (Secuencia del movimiento) de cada renglón
        /// de la cancelación (ministración, clave y mes de origen). Vacío = el sistema propone el prorrateo.
        /// </summary>
        public List<ProrrateoCancelacionDto> Prorrateo { get; set; } = new List<ProrrateoCancelacionDto>();
    }

    public class AdecuacionDetalleDto
    {
        public int Id { get; set; }
        public int? OficioId { get; set; }
        public string NumOficio { get; set; }
        public int Ejercicio { get; set; }
        public string TipoClave { get; set; }
        public string TipoNombre { get; set; }
        public string NumSolicitud { get; set; }
        public DateTime Fecha { get; set; }
        public decimal Total { get; set; }
        public string Concepto { get; set; }
        public string Origen { get; set; }
        public int EstatusId { get; set; }
        public string Estatus { get { return EstatusAdecuacion.Nombre(EstatusId); } }
        public DateTime? FechaTramite { get; set; }
        public DateTime? FechaRegistro { get; set; }
        public DateTime? FechaCancelacion { get; set; }
        public string MotivoCancelacion { get; set; }
        public bool TienePdf { get; set; }
        public DateTime? FechaOficio { get; set; }
        public bool OficioTieneCaratula { get; set; }
        /// <summary>Cancelación de ministración de la que sale el recurso (traspaso compensado o reducción líquida).</summary>
        public int? CancelacionId { get; set; }
        public string NumCancelacion { get; set; }
        public decimal? ImporteCancelacion { get; set; }
        public List<MovimientoAdecuacion> Movimientos { get; set; } = new List<MovimientoAdecuacion>();
        public List<ProrrateoCancelacionDto> Prorrateo { get; set; } = new List<ProrrateoCancelacionDto>();
    }

    public class ResultadoAdecuacion
    {
        public int Id { get; set; }
        public int EstatusId { get; set; }
        public string Estatus { get { return EstatusAdecuacion.Nombre(EstatusId); } }
        public ResultadoCalculo Validacion { get; set; }
        public List<string> ClavesNuevas { get; set; } = new List<string>();
    }

    public class AsignarOficioRequest
    {
        public string NumOficio { get; set; }
        public DateTime? FechaOficio { get; set; }
    }

    public class CancelarAdecuacionRequest
    {
        public int Id { get; set; }
        public string Motivo { get; set; }
    }

    /// <summary>Saldo de una clave para la captura: lo que tiene, lo ministrado y lo que está en camino.</summary>
    public class SaldoClaveDto
    {
        public int Id { get; set; }
        public string Clave { get; set; }
        public bool Existe { get; set; }
        public decimal[] Meses { get; set; } = new decimal[13];
        public decimal[] Ministrado { get; set; } = new decimal[13];
        public decimal[] Disponible { get; set; } = new decimal[13];
        /// <summary>Lo que llegará al registrar adecuaciones que están en trámite (aún no se puede ministrar).</summary>
        public decimal[] PorRecibir { get; set; } = new decimal[13];
    }

    public class AfectacionClaveDto
    {
        public int Id { get; set; }
        public int AdecuacionId { get; set; }
        public string NumSolicitud { get; set; }
        public string NumOficio { get; set; }
        public string TipoClave { get; set; }
        public int EstatusId { get; set; }
        public string EstatusAdecuacion { get { return Models.EstatusAdecuacion.Nombre(EstatusId); } }
        public string Etapa { get; set; }
        public string Estado { get; set; }
        public DateTime FechaAdecuacion { get; set; }
        public DateTime? FechaAplicacion { get; set; }
        public decimal PorLiberar { get; set; }
        public decimal[] Meses { get; set; } = new decimal[12];
        public decimal Total { get; set; }
        public decimal Aumentos { get; set; }
        public decimal Disminuciones { get; set; }
    }

    /// <summary>Lo que se sabe de una clave al revisar una importación.</summary>
    public class InfoClaveDto
    {
        public string Clave { get; set; }
        public bool Existe { get; set; }
        public bool EsContraparte { get; set; }
        public bool LargoCorrecto { get; set; }
        public decimal[] Meses { get; set; } = new decimal[13];
        public decimal[] Disponible { get; set; } = new decimal[13];
        /// <summary>Si la clave no existe: el proyecto y la acción en BDSICOFIN.</summary>
        public string ObraSicofin { get; set; }
        public string AvisoSicofin { get; set; }
    }

    public class ResultadoLoteItem
    {
        public int Indice { get; set; }        // posición en la lista que se envió
        public int Orden { get; set; }         // orden en que se aplicaría (por fecha)
        public string NumSolicitud { get; set; }
        public ResultadoCalculo Validacion { get; set; }
    }

    public class ResultadoLote
    {
        /// <summary>Regla de saldo vigente: true = acumulado (lo no ministrado de meses anteriores cuenta).</summary>
        public bool SaldoAcumulado { get; set; }
        public List<ResultadoLoteItem> Resultados { get; set; } = new List<ResultadoLoteItem>();
        public Dictionary<string, InfoClaveDto> Claves { get; set; } = new Dictionary<string, InfoClaveDto>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Un PDF leído para la revisión: los datos como AdecuacionGuardarDto y lo que no se pudo leer.</summary>
    public class PdfLeidoDto
    {
        public string Archivo { get; set; }
        public string Token { get; set; }       // archivo temporal, para guardarlo al importar
        public string TipoTexto { get; set; }
        public bool Leido { get; set; }
        public string Error { get; set; }
        public List<SIAP.Services.Adecuaciones.Observacion> AvisosLectura { get; set; } = new List<SIAP.Services.Adecuaciones.Observacion>();
        public AdecuacionGuardarDto Adecuacion { get; set; }
    }

    // ---------------------------------------------------------------- Detalle de afectaciones

    public class AdecuacionResumenDto
    {
        public int Id { get; set; }
        public string NumOficio { get; set; }
        public string NumSolicitud { get; set; }
        public string TipoClave { get; set; }
        public string TipoNombre { get; set; }
        public DateTime Fecha { get; set; }
        public decimal Total { get; set; }
        public int EstatusId { get; set; }
        public string Estatus { get { return EstatusAdecuacion.Nombre(EstatusId); } }
        public string Origen { get; set; }
        public int Claves { get; set; }
        public int? OficioId { get; set; }
        public DateTime? FechaOficio { get; set; }
        public bool OficioTieneCaratula { get; set; }
        public bool TienePdf { get; set; }
        public string Concepto { get; set; }
        public int Movimientos { get; set; }
    }

    /// <summary>Clave encontrada al escribir en la captura (búsqueda dinámica).</summary>
    public class ClaveBuscadaDto
    {
        public int Id { get; set; }
        public string Clave { get; set; }
        public decimal Aprobado { get; set; }
        public decimal Modificado { get; set; }
        public decimal PorLiberar { get; set; }
        public decimal Meses { get; set; }       // suma de enero a diciembre
    }

    /// <summary>Un renglón de la tabla de una clave: antes, cada afectación, después.</summary>
    public class FilaAfectacionDto
    {
        public string Concepto { get; set; }      // Antes, Apartado, Por recibir, Después, Al registrar...
        public string Tipo { get; set; }          // SALDO, MOVIMIENTO, PROYECTADO
        public string Estado { get; set; }        // APLICADO, PENDIENTE, REVERTIDO, DESCARTADO (solo movimientos)
        public DateTime? Fecha { get; set; }
        public decimal[] Valores { get; set; } = new decimal[13];   // 0 = por liberar, 1..12 = meses
        public decimal Total { get; set; }
    }

    public class AfectacionClaveDetalleDto
    {
        public string Clave { get; set; }
        public int? PresupuestoId { get; set; }
        public bool Existe { get; set; }
        public bool ClaveNueva { get; set; }
        public List<string> Papeles { get; set; } = new List<string>();
        public decimal Importe { get; set; }      // lo que mueve la adecuación en esta clave (cede / recibe / libera)
        public List<FilaAfectacionDto> Filas { get; set; } = new List<FilaAfectacionDto>();
        public decimal? ModificadoAntes { get; set; }
        public decimal? ModificadoDespues { get; set; }
        public decimal Aumentos { get; set; }
        public decimal Disminuciones { get; set; }
        public string Nota { get; set; }
    }

    public class OrigenDestinoDto
    {
        public int Secuencia { get; set; }
        public string Clave { get; set; }
        public string Papel { get; set; }
        public int Operacion { get; set; }
        public decimal Importe { get; set; }
        public string Meses { get; set; }         // "jul, ago–sep" para mostrar
    }

    public class AfectacionesAdecuacionDto
    {
        public AdecuacionDetalleDto Adecuacion { get; set; }
        public List<OrigenDestinoDto> Origen { get; set; } = new List<OrigenDestinoDto>();
        public List<OrigenDestinoDto> Destino { get; set; } = new List<OrigenDestinoDto>();
        public List<OrigenDestinoDto> Contraparte { get; set; } = new List<OrigenDestinoDto>();
        public List<AfectacionClaveDetalleDto> Claves { get; set; } = new List<AfectacionClaveDetalleDto>();
        /// <summary>Formulación: lo que haría si se aplicara hoy (no hay afectaciones todavía).</summary>
        public bool EsProyeccion { get; set; }
    }
}
