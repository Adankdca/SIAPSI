using System;
using System.Collections.Generic;
using System.Linq;
using SIAP.Models;

namespace SIAP.Services.Adecuaciones
{
    /// <summary>
    /// Validación de varias adecuaciones como si se aplicaran en orden de fecha (sin base de datos).
    /// Lo que aparta una lo ve la siguiente; lo que entra solo cuenta si la anterior queda registrada,
    /// porque en trámite todavía no se puede usar.
    /// </summary>
    public static class AdecuacionLote
    {
        /// <param name="saldos">Saldos de las claves; se modifican con la simulación (pasar una copia).</param>
        /// <param name="existentes">Solicitudes que ya están en la base (no canceladas).</param>
        public static List<ResultadoLoteItem> Simular(List<AdecuacionGuardarDto> lote, Dictionary<string, SaldoClave> saldos,
                                                      Func<string, bool> esContraparte, ICollection<string> existentes, int largoClave, int ejercicio)
        {
            var res = new List<ResultadoLoteItem>();
            var vistas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var par in lote.Select((d, i) => new { d, i }).OrderBy(x => x.d.Fecha).ThenBy(x => x.d.NumSolicitud).ThenBy(x => x.i))
            {
                var d = par.d;
                var entrada = new AdecuacionEntrada { TipoClave = d.TipoClave, NumSolicitud = d.NumSolicitud, Fecha = d.Fecha, Total = d.Total, Movimientos = d.Movimientos };
                var r = AdecuacionCalculo.Validar(entrada, c => { SaldoClave s; return saldos.TryGetValue(c, out s) ? s : null; }, esContraparte);

                if (string.IsNullOrEmpty(d.NumSolicitud)) r.Errores.Insert(0, new Observacion { Mensaje = "Falta el número de solicitud." });
                else if (existentes.Contains(d.NumSolicitud, StringComparer.OrdinalIgnoreCase))
                    r.Errores.Insert(0, new Observacion { Mensaje = "La solicitud " + d.NumSolicitud + " ya está importada." });
                else if (!vistas.Add(d.NumSolicitud))
                    r.Errores.Insert(0, new Observacion { Mensaje = "La solicitud " + d.NumSolicitud + " viene dos veces en esta carga." });
                if (d.Fecha == DateTime.MinValue) r.Errores.Insert(0, new Observacion { Mensaje = "Falta la fecha." });
                else if (d.Fecha.Year != ejercicio) r.Errores.Insert(0, new Observacion { Mensaje = "La fecha no corresponde al ejercicio " + ejercicio + "." });
                foreach (var m in d.Movimientos.Where(x => !string.IsNullOrEmpty(x.Clave) && x.Clave.Length != largoClave && !x.EsContraparte))
                    r.Errores.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "La clave tiene " + m.Clave.Length + " caracteres; deben ser " + largoClave + "." });
                foreach (var m in d.Movimientos.Where(x => string.IsNullOrEmpty(x.Clave)))
                    r.Errores.Add(new Observacion { Secuencia = m.Secuencia, Mensaje = "Falta la clave." });

                if (r.Valido)
                {
                    bool registrada = d.EstatusDestino == EstatusAdecuacion.Registrada;
                    foreach (var m in d.Movimientos.Where(x => x.Papel.HasValue && x.Papel != Papel.Contraparte))
                    {
                        SaldoClave s;
                        if (!saldos.TryGetValue(m.Clave, out s)) saldos[m.Clave] = s = new SaldoClave { Id = 0, Clave = m.Clave };
                        var e = AdecuacionCalculo.EfectoDe(m, d.TipoClave);
                        for (int i = 0; i < 13; i++) s.Meses[i] += (registrada ? e.Entra[i] : 0) - e.Sale[i];
                    }
                }
                res.Add(new ResultadoLoteItem { Indice = par.i, NumSolicitud = d.NumSolicitud, Orden = res.Count + 1, Validacion = r });
            }
            return res;
        }
    }
}
