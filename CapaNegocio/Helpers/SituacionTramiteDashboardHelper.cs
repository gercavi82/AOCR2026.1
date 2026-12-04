using System;
using System.Collections.Generic;
using System.Linq;
using CapaDatos.Constants;
using CapaDatos.Models;
using CapaModelo;

namespace CapaNegocio.Helpers
{
    public sealed class SituacionTramiteDashboard
    {
        public int Etapa { get; set; }
        public string Situacion { get; set; }
        public string Responsable { get; set; }
        public bool PendienteRevisionFinalCoordinacion { get; set; }
        public HallazgoInspeccionFirmado HallazgoPendienteCoordinacion { get; set; }
    }

    public static class SituacionTramiteDashboardHelper
    {
        public static SituacionTramiteDashboard Resolver(string estadoSolicitud, bool tieneInspector,
            bool inspeccionHabilitada, bool documentosDevueltos, string estadoRevision, string responsableDocumental,
            string estadoProcesoActivo = null, SituacionTramiteDashboard situacionHallazgo = null)
        {
            var claveProceso = ClaveEstado(estadoProcesoActivo);
            var estadoSolicitudNormalizado = EstadoSolicitud.Normalizar(estadoSolicitud);
            var solicitudCerrada = estadoSolicitudNormalizado == EstadoSolicitud.Finalizado
                || estadoSolicitudNormalizado == EstadoSolicitud.AOCR_EmitidoRecibido
                || estadoSolicitudNormalizado == EstadoSolicitud.Anulada;
            var estadoActivo = !solicitudCerrada && EsEstadoDeEmision(claveProceso, EstadoSolicitud.Normalizar(estadoProcesoActivo))
                ? estadoProcesoActivo
                : estadoSolicitud;
            var estado = EstadoSolicitud.Normalizar(estadoActivo);
            var clave = ClaveEstado(estadoActivo);
            var pendienteRevisionFinalCoordinacion = clave == AocrEstadosProceso.DocumentosFinalesCoordinador
                || clave == AocrEstadosProceso.PendienteRevisionFinalCoordinador
                || estado == EstadoSolicitud.EnRevisionCoordinadorFinal;
            int etapa;
            string responsable;
            if (EsEstadoDeEmision(clave, estado))
            {
                etapa = 5;
                responsable = estado == EstadoSolicitud.Finalizado || estado == EstadoSolicitud.AOCR_EmitidoRecibido
                    || clave == AocrEstadosProceso.Entregado || clave == AocrEstadosProceso.DocumentosEntregados ? "FINALIZADO"
                    : clave == AocrEstadosProceso.FirmasCompletas || clave == AocrEstadosProceso.ListoParaEntrega
                        || estado == EstadoSolicitud.AOCR_Legalizado || clave == AocrEstadosProceso.AocrFirmadaDirdac
                        || clave == AocrEstadosProceso.AocrFirmadoDirdac ? "COORDINADOR"
                    : clave.Contains("DEVUELTO_INSPECTOR") || clave == AocrEstadosProceso.DocumentosFinalesDevueltos ? "INSPECTOR"
                    : clave.Contains("COORDINADOR") || pendienteRevisionFinalCoordinacion ? "COORDINADOR"
                    : clave.Contains("DCAV") || clave.Contains("DIRCAV") || clave == AocrEstadosProceso.DocumentosFinalesEnFirma ? "DCAV"
                    : clave.Contains("DIRDAC") || estado == EstadoSolicitud.AOCR_Validado ? "DIRDAC"
                    : estado == EstadoSolicitud.AOCR_EnRevision ? "DIRECCION" : "INSPECTOR";
            }
            else if (!solicitudCerrada && situacionHallazgo != null)
            {
                return situacionHallazgo;
            }
            else if (documentosDevueltos || estado == EstadoSolicitud.Observada)
            {
                etapa = 3;
                responsable = "RT";
            }
            else if (inspeccionHabilitada)
            {
                etapa = 4;
                responsable = clave == AocrEstadosProceso.DesignacionFirmadaDircav ? "INSPECTOR"
                    : clave.Contains("COORDINADOR") ? "COORDINADOR"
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
                PendienteRevisionFinalCoordinacion = pendienteRevisionFinalCoordinacion,
                Situacion = pendienteRevisionFinalCoordinacion ? "Pendiente de revisión final por Coordinación"
                    : clave == AocrEstadosProceso.DocumentosFinalesPorGenerar ? "Preparación y envío de documentos finales"
                    : etapa == 1 ? "Gestión de usuario (RT)"
                    : etapa == 2 ? "Asignación de trámite a Inspector"
                    : etapa == 3 ? DescribirPasoDocumental(clave, estadoRevision, responsable)
                    : etapa == 4 ? "Inspecciones" : "Emisión / Renovación / Modificación AOCR",
                Responsable = responsable
            };
        }

        public static bool NoConformidadPendienteCoordinacion(HallazgoInspeccionFirmado hallazgo)
        {
            return hallazgo != null && !hallazgo.TieneNuevaInspeccion
                && ClaveEstado(hallazgo.EstadoNoConformidad) == "FIRMADA_INSPECTOR";
        }

        public static SituacionTramiteDashboard ResolverSituacionHallazgos(IEnumerable<HallazgoInspeccionFirmado> hallazgos)
        {
            var vigentes = hallazgos.Where(h => !h.TieneNuevaInspeccion).ToList();
            var pendiente = vigentes.FirstOrDefault(NoConformidadPendienteCoordinacion)
                ?? vigentes.FirstOrDefault(h => h.PuedeRemitirInformeFirmado);
            if (pendiente != null)
                return new SituacionTramiteDashboard
                {
                    Etapa = 4,
                    Responsable = "COORDINADOR",
                    Situacion = pendiente.PuedeRemitirInformeFirmado ? "Informe insatisfactorio pendiente de remisión a DCAV"
                        : "No conformidad pendiente de revisión por Coordinación",
                    HallazgoPendienteCoordinacion = pendiente
                };

            var etapas = vigentes.Select(h => new { Estado = ClaveEstado(h.EstadoNoConformidad), Ruta = ClaveEstado(h.RutaNoConformidad) })
                .ToList();
            if (etapas.Any(h => h.Estado == NoConformidad.PendienteFirmaDcav))
                return new SituacionTramiteDashboard { Etapa = 4, Responsable = "DCAV", Situacion = "No conformidad pendiente de firma de DCAV" };
            if (etapas.Any(h => h.Ruta == "SIN_INSPECCION" &&
                (h.Estado == NoConformidad.FirmadaDcav || h.Estado == "FIRMADA_COORDINADOR" || h.Estado == "EN_SUBSANACION" || h.Estado == "SUBSANACION_DEVUELTA")))
                return new SituacionTramiteDashboard { Etapa = 3, Responsable = "RT", Situacion = "Pendiente de subsanación documental por el RT" };
            if (etapas.Any(h => h.Ruta == "CON_INSPECCION" && (h.Estado == NoConformidad.FirmadaDcav || h.Estado == "FIRMADA_COORDINADOR")))
                return new SituacionTramiteDashboard { Etapa = 3, Responsable = "RT", Situacion = "Pendiente de solicitar nueva inspección" };
            if (etapas.Any(h => h.Estado == "" || h.Estado == "BORRADOR" || h.Estado == "GENERADA" ||
                h.Estado == "DEVUELTA_INSPECTOR"))
                return new SituacionTramiteDashboard { Etapa = 4, Responsable = "INSPECTOR", Situacion = "Inspección insatisfactoria · pendiente de firma de la no conformidad por el inspector" };
            return null;
        }

        private static string DescribirPasoDocumental(string clave, string estadoRevision, string responsable)
        {
            switch (responsable)
            {
                case "DCAV":
                    if (clave == AocrEstadosProceso.PendienteDesignacionDircav)
                        return "Pendiente de designación de Inspector por DCAV";
                    if (clave == AocrEstadosProceso.DesignacionPendienteFirmaDircav
                        || estadoRevision == EstadoRevisionDocumentalCoordinador.AceptadaDcav)
                        return "Pendiente de firma de la designación por DCAV";
                    return "ENVIADO A DCAV";
                case "COORDINADOR":
                    return "Pendiente de revisión documental por Coordinación";
                case "RT":
                    return "Pendiente de subsanación documental por el RT";
                default:
                    return "Revisión documental del Inspector";
            }
        }

        private static string ClaveEstado(string estado)
        {
            return (estado ?? string.Empty).Trim().ToUpperInvariant().Replace(' ', '_');
        }

        private static bool EsEstadoDeEmision(string clave, string estado)
        {
            return clave.StartsWith("AOCR_") || clave.StartsWith("DOCUMENTOS_FINALES_")
                || clave.StartsWith("PAQUETE_") || clave.StartsWith("CONDICIONES_") || clave.StartsWith("CL_")
                || clave.StartsWith("PENDIENTE_REVISION_FINAL_") || clave.StartsWith("PENDIENTE_FIRMA_AOCR_")
                || clave.StartsWith("PENDIENTE_FIRMA_CONDICIONES_") || clave.Contains("_FINAL")
                || clave == AocrEstadosProceso.FirmasCompletas || clave == AocrEstadosProceso.ListoParaEntrega
                || clave == AocrEstadosProceso.Entregado || clave == AocrEstadosProceso.DocumentosEntregados
                || clave == AocrEstadosProceso.PendienteGeneracionAocr || clave == AocrEstadosProceso.PendienteGeneracionCyl
                || clave == AocrEstadosProceso.CylFirmadas || estado == EstadoSolicitud.Finalizado
                || estado == EstadoSolicitud.EnRevisionCoordinadorFinal;
        }
    }
}
