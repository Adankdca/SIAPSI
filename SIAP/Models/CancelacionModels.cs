using System;
using System.Collections.Generic;
using System.Linq;

namespace SIAP.Models
{
    /// <summary>Estatus de una cancelación de ministración (los mismos que las adecuaciones).</summary>
    public static class EstatusCancelacion
    {
        public const int Formulacion = 1, Tramite = 2, Registrada = 3, Cancelada = 4;
        public static string Nombre(int id)
        {
            switch (id)
            {
                case Formulacion: return "EN FORMULACIÓN";
                case Tramite: return "EN TRÁMITE";
                case Registrada: return "REGISTRADA";
                case Cancelada: return "CANCELADA";
                default: return "";
            }
        }
    }

    /// <summary>
    /// Cancelación de ministración (documento OM de Finanzas). Desde EN TRÁMITE quita lo cancelado de la ministración
    /// y del calendario del mes de la ministración; el recurso queda en una posición virtual hasta que una adecuación
    /// (traspaso compensado o reducción líquida) lo usa por el total.
    /// </summary>
    public class CancelacionDto
    {
        public int Id { get; set; }
        public int Ejercicio { get; set; }
        public string NumDocumento { get; set; }
        public DateTime? Fecha { get; set; }
        /// <summary>ABONO del documento: debe ser igual a la suma de los renglones.</summary>
        public decimal Importe { get; set; }
        public string Concepto { get; set; }
        public int EstatusId { get; set; }
        public string Estatus { get { return EstatusCancelacion.Nombre(EstatusId); } }
        public string Origen { get; set; }
        public bool TienePdf { get; set; }
        /// <summary>Al guardar desde la lectura del PDF: el archivo temporal que se queda como PDF del documento.</summary>
        public string ArchivoTemporal { get; set; }
        public DateTime? FechaTramite { get; set; }
        public DateTime? FechaRegistro { get; set; }
        public DateTime? FechaCancelacion { get; set; }
        public string MotivoCancelacion { get; set; }
        /// <summary>Adecuación que usa el recurso (traspaso compensado o reducción líquida), si ya la hay.</summary>
        public int? AdecuacionId { get; set; }
        public string AdecuacionSolicitud { get; set; }
        public string AdecuacionTipo { get; set; }
        public string AdecuacionEstatus { get; set; }
        public List<CancelacionRenglonDto> Renglones { get; set; } = new List<CancelacionRenglonDto>();
        public decimal SumaRenglones { get { return Renglones.Sum(r => r.Importe); } }
        public List<string> Errores { get; set; } = new List<string>();
        public List<string> Avisos { get; set; } = new List<string>();
        public bool Valida { get { return Errores.Count == 0; } }
    }

    public class CancelacionRenglonDto
    {
        public int? Id { get; set; }
        public int Renglon { get; set; }
        public string Clave { get; set; }
        public int? PresupuestoCalendarizadoId { get; set; }
        /// <summary>Mes de la ministración que se cancela (no el mes actual).</summary>
        public int Mes { get; set; }
        /// <summary>Orden de ministración, p. ej. 202603-MM00859.</summary>
        public string Folio { get; set; }
        public int? MinistracionId { get; set; }
        public decimal Importe { get; set; }
        /// <summary>"Saldo del mes" del documento de Finanzas (informativo).</summary>
        public decimal? SaldoMesDocumento { get; set; }
        /// <summary>Lo ministrado con ese folio a la clave en el mes (sin lo cancelado).</summary>
        public decimal Ministrado { get; set; }
        /// <summary>Ministrado − (cancelado + gastos + reintegro). Gastos y reintegro en cero por ahora.</summary>
        public decimal Cancelable { get; set; }
        /// <summary>Saldo del mes según el sistema después de cancelar (para comparar con el del documento).</summary>
        public decimal SaldoMesSistema { get; set; }
        public List<string> Errores { get; set; } = new List<string>();
    }

    /// <summary>Lo que se puede cancelar de una clave: por mes (del más antiguo al más reciente) y orden de ministración.</summary>
    public class SaldoCancelableDto
    {
        public int Mes { get; set; }
        public string MesNombre { get; set; }
        public string Folio { get; set; }
        public int MinistracionId { get; set; }
        public string NumOficio { get; set; }
        public decimal Ministrado { get; set; }
        public decimal Cancelado { get; set; }
        public decimal Gastos { get; set; }
        public decimal Reintegro { get; set; }
        public decimal Cancelable { get { return Ministrado - (Cancelado + Gastos + Reintegro); } }
    }

    public class CancelacionResumenDto
    {
        public int Id { get; set; }
        public int Ejercicio { get; set; }
        public string NumDocumento { get; set; }
        public DateTime? Fecha { get; set; }
        public decimal Importe { get; set; }
        public string Concepto { get; set; }
        public int EstatusId { get; set; }
        public string Estatus { get { return EstatusCancelacion.Nombre(EstatusId); } }
        public int Renglones { get; set; }
        public string Folios { get; set; }
        public string Meses { get; set; }
        public int? AdecuacionId { get; set; }
        public string AdecuacionSolicitud { get; set; }
        public string AdecuacionTipo { get; set; }
        public string AdecuacionEstatus { get; set; }
        public bool TienePdf { get; set; }
    }

    public class CancelarCancelacionRequest
    {
        public string Motivo { get; set; }
    }
}
