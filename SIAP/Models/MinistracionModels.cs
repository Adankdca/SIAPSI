using System;
using System.Collections.Generic;
using System.Linq;

namespace SIAP.Models
{
    public static class EstatusMinistracion
    {
        public const int Borrador = 1, Registrada = 2, Cancelada = 3;
        public static string Nombre(int id) { return id == 1 ? "Borrador" : id == 2 ? "Registrada" : id == 3 ? "Cancelada" : "?"; }
    }

    public class FolioMinistracion
    {
        public string Folio { get; set; }
        public int Anio { get; set; }
        public int Mes { get; set; }
        /// <summary>MM, MD, MV ...</summary>
        public string Tipo { get; set; }
    }

    /// <summary>Renglón de enlace del volante: TR FTE SFTE RM PF DM PROY(GA).</summary>
    public class EnlaceMinistracion
    {
        public string TR { get; set; }
        public string FF { get; set; }
        public string SFF { get; set; }
        public string RA { get; set; }
        public string PF { get; set; }
        public string DM { get; set; }
        public string GA { get; set; }
        public decimal Importe { get; set; }
        public string Descripcion { get; set; }
        public string Llave { get { return string.Join("|", TR, FF, SFF, RA, PF, DM, GA); } }
        /// <summary>Como viene en el volante: 1 5 S 28 C001-00 2 A</summary>
        public string Texto { get { return string.Join(" ", TR, FF, SFF, RA, PF, DM, GA); } }
    }

    /// <summary>De dónde viene el recurso: el oficio del presupuesto inicial o el oficio de autorización de adecuaciones.</summary>
    public class FuenteMinistracion
    {
        public const string Inicial = "INICIAL", Adecuacion = "ADECUACION";
        /// <summary>Solo en el encabezado de la ministración: las claves vienen de dos o más oficios.</summary>
        public const string Varios = "VARIOS";
        public string Tipo { get; set; }
        public int? CargaId { get; set; }
        public int? OficioId { get; set; }
        public string NumOficio { get; set; }
        public DateTime? FechaOficio { get; set; }
        /// <summary>I:carga · O:oficio · S:adecuación sin oficio (solo informativo, no se ministra).</summary>
        public string Llave { get { return Tipo == Inicial ? "I:" + (CargaId ?? 0) : OficioId.HasValue ? "O:" + OficioId : "S:"; } }
        public string Descripcion
        {
            get { return (Tipo == Inicial ? "Presupuesto inicial" : "Adecuaciones") + (string.IsNullOrEmpty(NumOficio) ? "" : " · oficio " + NumOficio); }
        }
    }

    /// <summary>Lo que el cálculo necesita de una clave: su calendario, lo que le aplicaron las adecuaciones por oficio y lo ministrado.</summary>
    public class ClaveSaldoMinistracion
    {
        public int Id { get; set; }
        public string Clave { get; set; }
        public int? CargaId { get; set; }
        /// <summary>Índice 0 = por liberar, 1..12 = meses (valor actual en presupuestocalendarizado).</summary>
        public decimal[] Meses { get; set; } = new decimal[13];
        /// <summary>Por fuente: lo que las adecuaciones APLICADAS sumaron o restaron en cada mes.</summary>
        public Dictionary<string, decimal[]> AplicadoPorFuente { get; set; } = new Dictionary<string, decimal[]>();
        /// <summary>Lo ministrado (registrado, sin cancelaciones) por mes, de cualquier fuente.</summary>
        public decimal[] Ministrado { get; set; } = new decimal[13];
        public Dictionary<string, decimal[]> MinistradoPorFuente { get; set; } = new Dictionary<string, decimal[]>();
    }

    public class ClavePropuestaMinistracion
    {
        public int? Id { get; set; }
        public int PresupuestoCalendarizadoId { get; set; }
        public string Clave { get; set; }
        public int Mes { get; set; }
        public decimal CalendarizadoMes { get; set; }
        public decimal AsignadoFuente { get; set; }
        public decimal MinistradoFuente { get; set; }
        public decimal MinistradoMes { get; set; }
        public decimal DisponibleMes { get; set; }
        /// <summary>Máximo que puede recibir con esta fuente en el mes.</summary>
        public decimal Propuesto { get; set; }
        /// <summary>Lo que va a recibir (por omisión, lo propuesto).</summary>
        public decimal Importe { get; set; }
        public decimal Cancelado { get; set; }
        /// <summary>Oficio con el que recibe esta clave (una ministración puede traer varios oficios).</summary>
        public string FuenteTipo { get; set; }
        public int? CargaId { get; set; }
        public int? OficioId { get; set; }
        public string NumOficio { get; set; }
        /// <summary>I:carga · O:oficio (igual que FuenteMinistracion.Llave).</summary>
        public string FuenteLlave
        {
            get { return FuenteTipo == FuenteMinistracion.Inicial ? "I:" + (CargaId ?? 0) : OficioId.HasValue ? "O:" + OficioId : ""; }
        }
    }

    public class FuenteConRecurso
    {
        public FuenteMinistracion Fuente { get; set; }
        public int Claves { get; set; }
        public decimal Importe { get; set; }
        /// <summary>El total de la fuente es igual al importe del renglón del volante.</summary>
        public bool Coincide { get; set; }
    }

    public class RenglonMinistracionDto
    {
        public int? Id { get; set; }
        public int Renglon { get; set; }
        public EnlaceMinistracion Enlace { get; set; } = new EnlaceMinistracion();
        public decimal Importe { get; set; }
        public List<ClavePropuestaMinistracion> Claves { get; set; } = new List<ClavePropuestaMinistracion>();
        public decimal SumaClaves { get { return Claves.Sum(c => c.Importe); } }
        public decimal Diferencia { get { return Importe - SumaClaves; } }
        public List<string> Avisos { get; set; } = new List<string>();
        /// <summary>Por qué no cuadra (adecuaciones por registrar, ya ministrado, etc.).</summary>
        public List<DiagnosticoMinistracion> Diagnostico { get; set; } = new List<DiagnosticoMinistracion>();
        public List<FuenteConRecurso> Fuentes { get; set; } = new List<FuenteConRecurso>();
        /// <summary>Rastreo del mes cuando no cuadra: por clave del enlace, de dónde sale lo que tiene el mes.</summary>
        public List<RastreoClaveDto> Rastreo { get; set; } = new List<RastreoClaveDto>();
        /// <summary>
        /// Oficios (llaves I:/O:) con los que recibe este renglón. Si vienen al buscar, se usan esos;
        /// si no, el oficio del encabezado, el acumulado o los que el sistema identifica (los que cuadran).
        /// </summary>
        public List<string> FuentesElegidas { get; set; } = new List<string>();
    }

    public class DiagnosticoMinistracion
    {
        /// <summary>DIFERENCIA, TRAMITE, FORMULACION, MINISTRADO, OTRA_FUENTE, COMBINACION, MOVIMIENTO (traspaso entre claves), SALE, ENTRA</summary>
        public string Tipo { get; set; }
        public string Mensaje { get; set; }
        public string Clave { get; set; }
        public decimal Importe { get; set; }
        public int? AdecuacionId { get; set; }
        public string NumSolicitud { get; set; }
        public int? MinistracionId { get; set; }
        public string Folio { get; set; }
    }

    /// <summary>Ministración completa (encabezado + renglones + claves), para capturar, buscar y guardar.</summary>
    public class MinistracionDto
    {
        public int? Id { get; set; }
        public int Ejercicio { get; set; }
        public string Folio { get; set; }
        public string TipoFolio { get; set; }
        public int Mes { get; set; }
        public string TipoClave { get; set; }
        public string TipoDescripcion { get; set; }
        public DateTime? FechaVolante { get; set; }
        public decimal Importe { get; set; }
        public string Concepto { get; set; }
        /// <summary>
        /// Al buscar: INICIAL/ADECUACION = usar ese oficio en todos los renglones; vacío = automático.
        /// Al guardar queda INICIAL/ADECUACION si todo es de un oficio, o VARIOS (NumOficio trae la lista).
        /// </summary>
        public string FuenteTipo { get; set; }
        public int? CargaId { get; set; }
        public int? OficioId { get; set; }
        public string NumOficio { get; set; }
        /// <summary>Al buscar: traer en cada renglón el acumulado de todos los oficios con recurso en el mes.</summary>
        public bool Acumulado { get; set; }
        public int EstatusId { get; set; }
        public string Estatus { get { return EstatusMinistracion.Nombre(EstatusId); } }
        public bool TieneVolante { get; set; }
        public DateTime? FechaRegistro { get; set; }
        public DateTime? FechaCancelacion { get; set; }
        public string MotivoCancelacion { get; set; }
        public List<RenglonMinistracionDto> Renglones { get; set; } = new List<RenglonMinistracionDto>();
        public decimal SumaClaves { get { return Renglones.Sum(r => r.SumaClaves); } }
        public bool Cuadra { get; set; }
        public List<string> Errores { get; set; } = new List<string>();
        public List<string> Avisos { get; set; } = new List<string>();
    }

    public class MinistracionResumenDto
    {
        public int Id { get; set; }
        public int Ejercicio { get; set; }
        public string Folio { get; set; }
        public string TipoFolio { get; set; }
        public int Mes { get; set; }
        public string TipoClave { get; set; }
        public string TipoDescripcion { get; set; }
        public decimal Importe { get; set; }
        public decimal Cancelado { get; set; }
        public string FuenteTipo { get; set; }
        public string NumOficio { get; set; }
        public int EstatusId { get; set; }
        public string Estatus { get { return EstatusMinistracion.Nombre(EstatusId); } }
        public int Renglones { get; set; }
        public int Claves { get; set; }
        public string Enlaces { get; set; }
        public bool TieneVolante { get; set; }
        public DateTime FechaCreacion { get; set; }
    }

    /// <summary>Corrección del número de ministración (folio) mal capturado. Solo Administrador.</summary>
    public class CorregirFolioRequest
    {
        public string Folio { get; set; }
        public string Motivo { get; set; }
    }

    public class CorregirFolioResultado
    {
        public int Id { get; set; }
        public string Anterior { get; set; }
        public string Folio { get; set; }
        /// <summary>Registros de otras tablas (cancelaciones, gastos...) que mostraban el folio y se actualizaron.</summary>
        public int CancelacionesActualizadas { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
    }

    public class CancelarMinistracionRequest
    {
        public string Motivo { get; set; }
        /// <summary>Vacío = cancelación total. Con claves = cancelación parcial de esas claves.</summary>
        public List<CancelarClaveItem> Claves { get; set; } = new List<CancelarClaveItem>();
    }

    public class CancelarClaveItem
    {
        public int ClaveId { get; set; }
        public decimal Importe { get; set; }
    }

    /// <summary>Resumen del mes por enlace: calendarizado, ministrado y por ministrar.</summary>
    public class ResumenEnlaceMesDto
    {
        public EnlaceMinistracion Enlace { get; set; }
        public int Claves { get; set; }
        public decimal Calendarizado { get; set; }
        public decimal Ministrado { get; set; }
        public decimal PorMinistrar { get; set; }
        /// <summary>De adecuaciones en trámite: llega al registrarlas.</summary>
        public decimal PorRecibir { get; set; }
        /// <summary>False para el dígito 3 (No ministrable).</summary>
        public bool Ministrable { get; set; }
    }

    public class FondoMinistracionDto
    {
        /// <summary>TR + FF + RA + PF, p. ej. 1528C001-00</summary>
        public string ClaveCompuesta { get; set; }
        public string Clave { get; set; }
        public string Descripcion { get; set; }
    }

    public class TipoMinistracionUsadoDto
    {
        public string Clave { get; set; }
        public string Descripcion { get; set; }
        public int Veces { get; set; }
    }

    /// <summary>Un renglón del analítico de ministraciones y claves (reporte tipo tabla dinámica).</summary>
    public class AnaliticoMinistracionFila
    {
        /// <summary>TR-FTE-SFTE-RM-PF-DM-PROY, p. ej. 2-5-S-23-U093-00-1-B.</summary>
        public string Enlace { get; set; }
        /// <summary>Programa fondo (cat_programafondo por TR+FF+RA+PF).</summary>
        public string Fondo { get; set; }
        public int Mes { get; set; }
        public string MesNombre { get; set; }
        /// <summary>Oficio de autorización (presupuesto inicial o adecuación).</summary>
        public string Oficio { get; set; }
        public string FuenteTipo { get; set; }
        /// <summary>Número de la adecuación (NumSolicitud) que dio el recurso; "(presupuesto inicial)" si viene del inicial.</summary>
        public string Adecuacion { get; set; }
        /// <summary>Folio de la orden de ministración; null = falta ministrar.</summary>
        public string Orden { get; set; }
        /// <summary>MM, MD o MV.</summary>
        public string Tipo { get; set; }
        public string Clave { get; set; }
        public decimal Ministrado { get; set; }
        public decimal PorMinistrar { get; set; }
        public decimal Calendarizado { get; set; }
    }

    /// <summary>
    /// Rastreo de una clave del enlace en el mes del volante:
    ///   Inicial + movimientos de adecuaciones = Calendarizado;  Calendarizado − ya ministrado = Por ministrar.
    /// </summary>
    public class RastreoClaveDto
    {
        public int PresupuestoCalendarizadoId { get; set; }
        public string Clave { get; set; }
        public decimal Inicial { get; set; }
        public List<RastreoMovimientoDto> Movimientos { get; set; } = new List<RastreoMovimientoDto>();
        public decimal Calendarizado { get; set; }
        public decimal YaMinistrado { get; set; }
        /// <summary>Folios con los que ya se ministró el mes a esta clave.</summary>
        public List<string> Folios { get; set; } = new List<string>();
        public decimal PorMinistrar { get; set; }
        /// <summary>Lo que recibe en este volante.</summary>
        public decimal Recibe { get; set; }
    }

    public class RastreoMovimientoDto
    {
        public int AdecuacionId { get; set; }
        public string NumSolicitud { get; set; }
        public string TipoClave { get; set; }
        public string NumOficio { get; set; }
        public System.DateTime? Fecha { get; set; }
        public decimal Importe { get; set; }
        /// <summary>El oficio de esta adecuación está marcado en el renglón.</summary>
        public bool OficioMarcado { get; set; }
        /// <summary>A dónde fue o de dónde vino (las otras claves de la adecuación en el mes).</summary>
        public string Contraparte { get; set; }
    }
}
