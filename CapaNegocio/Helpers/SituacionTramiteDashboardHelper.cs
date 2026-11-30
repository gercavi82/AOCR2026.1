using System;
using CapaDatos.Constants;
using CapaDatos.Models;

namespace CapaNegocio.Helpers
{
    public sealed class SituacionTramiteDashboard
    {
        public int Etapa { get; set; }
        public string Situacion { get; set; }
        public string Responsable { get; set; }
    }

    public static class SituacionTramiteDashboardHelper
    {
        public static SituacionTramiteDashboard Resolver(string estadoSolicitud, bool tieneInspector,
            bool inspeccionHabilitada, bool documentosDevueltos, string estadoRevision, string responsableDocumental)
        {
            var estado = EstadoSolicitud.Normalizar(estadoSolicitud);
            var clave = (estadoSolicitud ?? string.Empty).Trim().ToUpperInvariant().Replace(' ', '_');
            int etapa;
            string responsable;
            if (clave.StartsWith("AOCR_") || clave.StartsWith("DOCUMENTOS_FINALES_")
                || clave.StartsWith("PAQUETE_") || clave.StartsWith("CONDICIONES_") || clave.StartsWith("CL_")
                || clave.StartsWith("PENDIENTE_REVISION_FINAL_") || clave.StartsWith("PENDIENTE_FIRMA_AOCR_")
                || clave.StartsWith("PENDIENTE_FIRMA_CONDICIONES_") || clave.Contains("_FINAL")
                || clave == AocrEstadosProceso.FirmasCompletas || clave == AocrEstadosProceso.ListoParaEntrega
                || clave == AocrEstadosProceso.Entregado || clave == AocrEstadosProceso.DocumentosEntregados
                || clave == AocrEstadosProceso.PendienteGeneracionAocr || clave == AocrEstadosProceso.PendienteGeneracionCyl
                || clave == AocrEstadosProceso.CylFirmadas || estado == EstadoSolicitud.Finalizado
                || estado == EstadoSolicitud.EnRevisionCoordinadorFinal)
            {
                etapa = 5;
                responsable = estado == EstadoSolicitud.Finalizado || estado == EstadoSolicitud.AOCR_EmitidoRecibido
                    || clave == AocrEstadosProceso.Entregado || clave == AocrEstadosProceso.DocumentosEntregados ? "FINALIZADO"
                    : clave == AocrEstadosProceso.FirmasCompletas || clave == AocrEstadosProceso.ListoParaEntrega
                        || estado == EstadoSolicitud.AOCR_Legalizado || clave == AocrEstadosProceso.AocrFirmadaDirdac
                        || clave == AocrEstadosProceso.AocrFirmadoDirdac ? "COORDINADOR"
                    : clave.Contains("DEVUELTO_INSPECTOR") ? "INSPECTOR"
                    : clave.Contains("COORDINADOR") || estado == EstadoSolicitud.EnRevisionCoordinadorFinal ? "COORDINADOR"
                    : clave.Contains("DCAV") || clave.Contains("DIRCAV") ? "DCAV"
                    : clave.Contains("DIRDAC") || estado == EstadoSolicitud.AOCR_Validado ? "DIRDAC"
                    : estado == EstadoSolicitud.AOCR_EnRevision ? "DIRECCION" : "INSPECTOR";
            }
            else if (documentosDevueltos || estado == EstadoSolicitud.Observada)
            {
                etapa = 3;
                responsable = "RT";
            }
            else if (inspeccionHabilitada)
            {
                etapa = 4;
                responsable = clave.Contains("COORDINADOR") ? "COORDINADOR"
                    : clave.Contains("DIRDAC") ? "DIRDAC"
                    : clave.Contains("DIRCAV") || clave.Contains("DCAV") ? "DCAV" : "INSPECTOR";
            }
            else if (!tieneInspector)
            {
                etapa = estado == EstadoSolicitud.Pendiente || estado == EstadoSolicitud.SolicitudCreada
                    || estado == EstadoSolicitud.PagoPendiente || clave == "SOLICITUD_AOCR_HABILITADA" ? 1 : 2;
                responsable = etapa == 1 ? "RT" : "COORDINADOR";
                if (estado == EstadoSolicitud.PagoPendiente || responsableDocumental == "FINANCIERO")
                    responsable = "FINANCIERO";
            }
            else
            {
                etapa = 3;
                responsable = estadoRevision == EstadoRevisionDocumentalCoordinador.PendienteDcav
                    || clave == AocrEstadosProceso.PendienteDircav || clave == AocrEstadosProceso.PendienteAceptacionDircav
                    || clave == AocrEstadosProceso.PendienteDesignacionDircav
                    || clave == AocrEstadosProceso.DesignacionPendienteFirmaDircav
                    || estadoRevision == EstadoRevisionDocumentalCoordinador.AceptadaDcav ? "DCAV"
                    : estadoRevision == EstadoRevisionDocumentalCoordinador.PendienteCoordinador
                        || clave == AocrEstadosProceso.PendienteCoordinador
                        || clave == AocrEstadosProceso.DevueltoCoordinadorPorDircav ? "COORDINADOR" : "INSPECTOR";
            }
            return new SituacionTramiteDashboard
            {
                Etapa = etapa,
                Situacion = etapa == 1 ? "Gestión de usuario (RT)"
                    : etapa == 2 ? "Asignación de trámite a Inspector"
                    : etapa == 3 ? "Aceptación de documentación y designación de Inspector para inspecciones solicitadas"
                    : etapa == 4 ? "Inspecciones" : "Emisión / Renovación / Modificación AOCR",
                Responsable = responsable
            };
        }
    }
}
