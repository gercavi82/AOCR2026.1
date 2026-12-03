using System;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Net;
using CapaModelo;
using CapaDatos.Services;
using CapaDatos.Constants;
using CapaDatos.DAOs;
using CapaDatos.Models;

namespace CapaNegocio.Services
{
    public sealed class RevisionDocumentalCoordinadorResultado
    {
        public bool Ok { get; set; }
        public string Mensaje { get; set; }
        public RevisionDocumentalCoordinadorRegistro Registro { get; set; }
    }

    public sealed class RevisionDocumentalCoordinadorService
    {
        private readonly RevisionDocumentalCoordinadorDAO _dao;
        private readonly UsuarioInternoRTDAO _usuarioDao;
        private readonly SolicitudAOCRDAO _solicitudDao;
        private SolicitudAocrInfraBL _infraBl;
        private readonly SolicitudAocrCorreoService _correoService;

        private SolicitudAocrInfraBL InfraBl
        {
            get
            {
                if (_infraBl == null)
                {
                    try
                    {
                        _infraBl = new SolicitudAocrInfraBL();
                    }
                    catch
                    {
                        // Entorno sin AS400 o pruebas unitarias
                    }
                }
                return _infraBl;
            }
        }

        public RevisionDocumentalCoordinadorService()
            : this(null, null, null, null)
        {
        }

        public RevisionDocumentalCoordinadorService(
            RevisionDocumentalCoordinadorDAO dao,
            SolicitudAOCRDAO solicitudDao,
            SolicitudAocrInfraBL infraBl,
            SolicitudAocrCorreoService correoService)
        {
            _dao = dao ?? new RevisionDocumentalCoordinadorDAO();
            _usuarioDao = new UsuarioInternoRTDAO();
            _solicitudDao = solicitudDao ?? new SolicitudAOCRDAO();
            _infraBl = infraBl;
            _correoService = correoService ?? new SolicitudAocrCorreoService();
        }

        public RevisionDocumentalCoordinadorRegistro ObtenerPorSolicitud(int solicitudId)
        {
            return _dao.ObtenerPorSolicitud(solicitudId);
        }

        public RevisionDocumentalCoordinadorResultado DevolverAlInspector(
            int solicitudId,
            int coordinadorId,
            string comentario,
            string usuarioLogin)
        {
            var texto = NormalizarObservacion(comentario);
            if (string.IsNullOrWhiteSpace(texto))
            {
                return Error("El comentario de devolucion al Inspector es obligatorio.");
            }

            if (solicitudId <= 0) return Error("Identificador de solicitud invalido.");
            if (coordinadorId <= 0) return Error("Identificador de coordinador invalido.");

            var solicitud = _solicitudDao.ObtenerPorId(solicitudId);
            if (solicitud == null) return Error("La solicitud no existe.");

            var estadoActual = (solicitud.Estado ?? string.Empty).Trim();
            if (!string.Equals(estadoActual, AocrEstadosProceso.PendienteCoordinador, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(estadoActual, EstadoSolicitud.AceptacionDocumental, StringComparison.OrdinalIgnoreCase))
            {
                return new RevisionDocumentalCoordinadorResultado
                {
                    Ok = false,
                    Mensaje = "La solicitud no se encuentra en estado PENDIENTE_COORDINADOR (estado actual: " + estadoActual + "). Puede haber sido gestionada previamente."
                };
            }

            var login = string.IsNullOrWhiteSpace(usuarioLogin) ? "coordinador" : usuarioLogin;
            var eventKey = "AOCR_REV_DOC_DEV_INSP_" + solicitudId + "_" + DateTime.UtcNow.ToString("yyyyMMddHHmmss");

            var resDao = _dao.EjecutarTransicionCoordinadorTransaccional(new TransicionCoordinadorParams
            {
                SolicitudId = solicitudId,
                CoordinadorId = coordinadorId,
                Accion = "COORDINADOR_DEVOLVER_INSPECTOR",
                EstadoSolicitudDestino = AocrEstadosProceso.DevueltoInspector,
                EstadoRevisionDestino = EstadoRevisionDocumentalCoordinador.ObservadaCoordinador,
                Observacion = "Devuelto a Inspector por Coordinacion: " + texto,
                UsuarioLogin = login,
                EventKey = eventKey,
                EmailDestinatario = solicitud.Email,
                EmailNombre = solicitud.TecnicoResponsableNombre,
                EmailAsunto = "AOCR - Revisión documental devuelta por Coordinador #" + solicitudId,
                EmailCuerpo = "La Coordinación ha devuelto la revisión documental con observaciones: " + texto,
                TipoNotificacion = "SOLICITUD_DEVUELTO_INSPECTOR"
            });

            if (!resDao.Exitoso)
            {
                return new RevisionDocumentalCoordinadorResultado
                {
                    Ok = false,
                    Mensaje = resDao.Mensaje
                };
            }

            if (InfraBl != null)
            {
                try
                {
                    InfraBl.RegistrarEventoHistorialRevision(
                        solicitudId,
                        null,
                        "DEVUELTO_INSPECTOR",
                        "Revision documental devuelta al Inspector por Coordinacion. Motivo: " + texto,
                        coordinadorId,
                        login);
                }
                catch (Exception exHist)
                {
                    Trace.TraceWarning("[HIST][DEVUELTO_INSPECTOR] SolicitudId=" + solicitudId + "; Error=" + exHist.Message);
                }
            }

            try
            {
                _correoService.NotificarEvento(solicitud, "DEVUELTO_INSPECTOR", texto);
            }
            catch (Exception exNotif)
            {
                Trace.TraceWarning("[NOTIF][DEVUELTO_INSPECTOR] SolicitudId=" + solicitudId + "; Error=" + exNotif.Message);
            }

            return new RevisionDocumentalCoordinadorResultado
            {
                Ok = true,
                Mensaje = "La revision documental fue devuelta al Inspector exitosamente con las observaciones indicadas.",
                Registro = resDao.Registro ?? _dao.ObtenerPorSolicitud(solicitudId)
            };
        }

        public RevisionDocumentalCoordinadorResultado RemitirADircav(
            int solicitudId,
            int coordinadorId,
            string observacion,
            string usuarioLogin)
        {
            if (solicitudId <= 0) return Error("Identificador de solicitud invalido.");
            if (coordinadorId <= 0) return Error("Identificador de coordinador invalido.");

            var errorDocumentos = ValidarDocumentosAceptados(solicitudId);
            if (errorDocumentos != null) return Error(errorDocumentos);

            var solicitud = _solicitudDao.ObtenerPorId(solicitudId);
            if (solicitud == null) return Error("La solicitud no existe.");

            var estadoActual = (solicitud.Estado ?? string.Empty).Trim();
            if (!string.Equals(estadoActual, AocrEstadosProceso.PendienteCoordinador, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(estadoActual, EstadoSolicitud.AceptacionDocumental, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(estadoActual, AocrEstadosProceso.DevueltoCoordinador, StringComparison.OrdinalIgnoreCase))
            {
                return new RevisionDocumentalCoordinadorResultado
                {
                    Ok = false,
                    Mensaje = "La solicitud no se encuentra en estado PENDIENTE_COORDINADOR (estado actual: " + estadoActual + "). Puede haber sido remitida previamente."
                };
            }

            if (new OrdenRecaudacionDAO().ListarCorreccionesFinancieras(solicitudId: solicitudId).Count > 0)
                return Error("La orden requiere correccion y nueva validacion financiera antes de remitir a DCAV.");
            var estaciones = new SolicitudEstacionDAO().ListarPorSolicitud(solicitudId);
            if (estaciones.Count > 0)
            {
                var errorFechas = SolicitudEstacionService.ValidarPlanificacionAcordada(estaciones);
                if (errorFechas != null) return Error(errorFechas);
            }

            var texto = NormalizarObservacion(observacion);
            if (texto == null) return Error("La observacion no puede contener HTML ni superar 2000 caracteres.");
            if (string.IsNullOrWhiteSpace(texto)) texto = "Remitido formalmente a DIRCAV por Coordinacion.";
            var login = string.IsNullOrWhiteSpace(usuarioLogin) ? "coordinador" : usuarioLogin;
            var eventKey = "AOCR_REV_DOC_REMIT_DIRCAV_" + solicitudId + "_" + Guid.NewGuid().ToString("N");
            List<Usuario> destinatariosDcav;
            try
            {
                // ListarPorRol filtra cuentas y asignaciones activas en la base.
                destinatariosDcav = UsuarioDAO.ListarPorRol("DIRCAV")
                    .Concat(UsuarioDAO.ListarPorRol("DCAV"))
                    .Where(u => u.Id > 0).GroupBy(u => u.Id).Select(g => g.First()).ToList();
            }
            catch (Exception ex)
            {
                Trace.TraceError("[REMITIR_DCAV][DESTINATARIOS] " + ex.Message);
                return Error("No se pudieron resolver los usuarios DCAV. La solicitud no fue remitida.");
            }
            if (destinatariosDcav.Count == 0 || !destinatariosDcav.Any(u => !string.IsNullOrWhiteSpace(u.Email)))
                return Error("Configure al menos un usuario activo DCAV/DIRCAV con correo antes de remitir.");
            var numeroVisible = string.IsNullOrWhiteSpace(solicitud.NumeroSolicitud) ? "#" + solicitudId : solicitud.NumeroSolicitud;
            var tituloDcav = "Documentos pendientes de aprobacion - " + numeroVisible;
            var compania = new[] { solicitud.RazonSocial, solicitud.NombreOperador }
                .FirstOrDefault(nombre => !string.IsNullOrWhiteSpace(nombre))?.Trim() ?? "No registrada";
            var mensajeDcav = "Coordinacion ha remitido el expediente " + numeroVisible
                + ". Compañía aérea: " + compania
                + ". Tiene documentos pendientes de aprobacion en la bandeja DCAV, seccion Documentacion. " + texto;
            var avisosDcav = destinatariosDcav.Select(u => new Notificacion
            {
                CodigoUsuario = u.Id, Titulo = tituloDcav, Mensaje = mensajeDcav, Tipo = "INFO",
                Url = System.Web.VirtualPathUtility.ToAbsolute("~/Dircav/Bandeja", System.Web.Hosting.HostingEnvironment.ApplicationVirtualPath ?? "/") + "?tab=documentacion", Modulo = "DIRCAV", EntidadId = solicitudId,
                TipoEntidad = "SOLICITUD", FechaCreacion = DateTime.Now, Leida = false
            }).ToList();
            var correosDcav = destinatariosDcav.Where(u => !string.IsNullOrWhiteSpace(u.Email))
                .GroupBy(u => u.Email.Trim(), StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .Select(u => new EmailQueueItem
                {
                    Para = u.Email.Trim(), ParaNombre = u.NombreUsuario,
                    Asunto = "AOCR - " + tituloDcav,
                    Cuerpo = "<p>" + WebUtility.HtmlEncode(mensajeDcav) + "</p><p>Ingrese al sistema AOCR y abra DCAV / Documentacion para revisar y aprobar el expediente.</p>",
                    EsHtml = true, SolicitudId = solicitudId, Estado = "PENDIENTE",
                    TipoNotificacion = "SOLICITUD_PENDIENTE_DIRCAV",
                    EventKey = eventKey + ":DCAV:" + u.Email.Trim().ToLowerInvariant()
                }).ToList();

            var resDao = _dao.EjecutarTransicionCoordinadorTransaccional(new TransicionCoordinadorParams
            {
                SolicitudId = solicitudId,
                InspectorOriginalId = solicitud.CodigoTecnico,
                CoordinadorId = coordinadorId,
                Accion = "COORDINADOR_REMITIR_DIRCAV",
                EstadoSolicitudDestino = AocrEstadosProceso.PendienteDircav,
                EstadoRevisionDestino = EstadoRevisionDocumentalCoordinador.PendienteDcav,
                Observacion = texto,
                UsuarioLogin = login,
                EventKey = eventKey,
                NotificacionesInternas = avisosDcav,
                CorreosAdicionales = correosDcav,
                EmailDestinatario = solicitud.Email,
                EmailNombre = solicitud.RazonSocial,
                EmailAsunto = "AOCR - Expediente documental remitido a DIRCAV #" + solicitudId,
                EmailCuerpo = "La Coordinación ha verificado la revisión documental y remitido el expediente a DIRCAV. " + texto,
                TipoNotificacion = "SOLICITUD_PENDIENTE_DIRCAV"
            });

            if (!resDao.Exitoso)
            {
                return new RevisionDocumentalCoordinadorResultado
                {
                    Ok = false,
                    Mensaje = resDao.Mensaje
                };
            }

            if (InfraBl != null)
            {
                try
                {
                    InfraBl.RegistrarEventoHistorialRevision(
                        solicitudId,
                        null,
                        "PENDIENTE_DIRCAV",
                        "Revision documental verificada por Coordinacion y remitida oficialmente a DIRCAV. " + texto,
                        coordinadorId,
                        login);
                }
                catch (Exception exHist)
                {
                    Trace.TraceWarning("[HIST][PENDIENTE_DIRCAV] SolicitudId=" + solicitudId + "; Error=" + exHist.Message);
                }
            }

            try
            {
                // El aviso DCAV y su correo ya quedaron persistidos junto con la remision.
                Trace.TraceInformation("[REMITIR_DCAV][AVISOS] SolicitudId=" + solicitudId
                    + "; Internos=" + avisosDcav.Count + "; CorreosEnCola=" + correosDcav.Count);
            }
            catch (Exception exNotif)
            {
                Trace.TraceWarning("[NOTIF][PENDIENTE_DIRCAV] SolicitudId=" + solicitudId + "; Error=" + exNotif.Message);
            }

            return new RevisionDocumentalCoordinadorResultado
            {
                Ok = true,
                Mensaje = "Expediente enviado a la bandeja DCAV (Documentacion). Aviso interno registrado y correo de documentos pendientes de aprobacion encolado.",
                Registro = resDao.Registro ?? _dao.ObtenerPorSolicitud(solicitudId)
            };
        }

        public RevisionDocumentalCoordinadorResultado FinalizarRevisionDocumentalInspector(
            int solicitudId,
            int inspectorId,
            string observacionGeneral)
        {
            Trace.TraceInformation("[REV_DOC][FINALIZAR_INSPECTOR_IN] SolicitudId={0}; InspectorId={1};", solicitudId, inspectorId);
            var errorDocumentos = ValidarDocumentosAceptados(solicitudId);
            if (errorDocumentos != null) return Error(errorDocumentos);
            var observacion = NormalizarObservacion(observacionGeneral);
            if (observacion == null)
            {
                return Error("La observacion general no puede contener HTML ni superar 2000 caracteres.");
            }

            var revisionExistente = _dao.ObtenerPorSolicitud(solicitudId);
            if (revisionExistente != null
                && (string.Equals(revisionExistente.Estado, EstadoRevisionDocumentalCoordinador.PendienteDcav, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(revisionExistente.Estado, EstadoRevisionDocumentalCoordinador.AceptadaDcav, StringComparison.OrdinalIgnoreCase)))
                return Error("La revision ya fue remitida a DCAV; no se puede volver a finalizar ni reemplazar su aceptacion.");

            var errorFechas = SolicitudEstacionService.ValidarPlanificacionAcordada(
                new SolicitudEstacionDAO().ListarPorSolicitud(solicitudId));
            if (errorFechas != null) return Error(errorFechas);
            if (new OrdenRecaudacionDAO().ListarCorreccionesFinancieras(solicitudId: solicitudId).Count > 0)
                return Error("La orden está devuelta a Financiero. Espere la corrección y nueva validación antes de finalizar la aceptación.");

            var registro = _dao.RegistrarFinalizacionInspector(solicitudId, inspectorId, observacion);
            Trace.TraceInformation(
                "[REV_DOC][OBSERVACION_GENERAL] SolicitudId={0}; TieneObservacion={1};",
                solicitudId,
                !string.IsNullOrWhiteSpace(observacion));

            return new RevisionDocumentalCoordinadorResultado
            {
                Ok = registro != null,
                Mensaje = registro != null
                    ? "Revision documental enviada a Coordinacion. LV e Informe Tecnico permanecen bloqueados."
                    : "No fue posible enviar la revision documental a Coordinacion.",
                Registro = registro
            };
        }

        public RevisionDocumentalCoordinadorResultado Observar(
            int solicitudId,
            int coordinadorId,
            string observacion)
        {
            var texto = NormalizarObservacion(observacion);
            if (string.IsNullOrWhiteSpace(texto))
            {
                return Error("La observacion del Coordinador es obligatoria.");
            }

            var actual = _dao.ObtenerPorSolicitud(solicitudId);
            if (actual == null || actual.DocumentoOficioId.GetValueOrDefault() <= 0)
            {
                return Error("No existe un oficio generado para esta revision documental.");
            }

            Trace.TraceInformation("[COORD][REV_DOC_DECISION_IN] SolicitudId={0}; Decision=OBSERVAR;", solicitudId);
            var ok = _dao.RegistrarDecision(
                solicitudId,
                coordinadorId,
                EstadoRevisionDocumentalCoordinador.ObservadaCoordinador,
                null,
                texto);
            if (ok)
            {
                Trace.TraceInformation("[COORD][REV_DOC_OBSERVADA] SolicitudId={0}; CoordinadorId={1};", solicitudId, coordinadorId);
            }

            return new RevisionDocumentalCoordinadorResultado
            {
                Ok = ok,
                Mensaje = ok ? "La revision fue devuelta al Inspector con la observacion registrada." : "No fue posible observar la revision documental.",
                Registro = ok ? _dao.ObtenerPorSolicitud(solicitudId) : actual
            };
        }

        public RevisionDocumentalCoordinadorResultado Aceptar(
            int solicitudId,
            int coordinadorId,
            int inspectorId,
            string observacion)
        {
            var errorDocumentos = ValidarDocumentosAceptados(solicitudId);
            if (errorDocumentos != null) return Error(errorDocumentos);
            var texto = NormalizarObservacion(observacion);
            if (texto == null) return Error("La observacion no puede contener HTML ni superar 2000 caracteres.");
            if (new OrdenRecaudacionDAO().ListarCorreccionesFinancieras(solicitudId: solicitudId).Count > 0)
                return Error("La orden está pendiente de corrección y nueva validación financiera.");
            var errorPlanificacion = SolicitudEstacionService.ValidarPlanificacionAcordada(new SolicitudEstacionDAO().ListarPorSolicitud(solicitudId));
            if (errorPlanificacion != null) return Error(errorPlanificacion);

            var actual = _dao.ObtenerPorSolicitud(solicitudId);
            if (actual == null || actual.DocumentoOficioId.GetValueOrDefault() <= 0)
            {
                return Error("No existe un oficio generado para esta revision documental.");
            }

            var inspector = _usuarioDao.ObtenerInspectorActivoPorTecnicoIdOUsuarioId(inspectorId);
            if (inspector == null || !inspector.Activo)
            {
                return Error("El inspector seleccionado no existe o ya no esta activo.");
            }

            var idPersistencia = inspector.UsuarioId.GetValueOrDefault() > 0
                ? inspector.UsuarioId.Value
                : inspector.TecnicoId.GetValueOrDefault();
            if (idPersistencia <= 0) return Error("El inspector seleccionado no tiene un identificador institucional valido.");

            Trace.TraceInformation("[COORD][REV_DOC_DECISION_IN] SolicitudId={0}; Decision=ACEPTAR;", solicitudId);
            Trace.TraceInformation("[LV_INFORME][HABILITAR_IN] SolicitudId={0}; InspectorId={1};", solicitudId, idPersistencia);
            var ok = _dao.RegistrarDecision(
                solicitudId,
                coordinadorId,
                EstadoRevisionDocumentalCoordinador.AceptadaCoordinador,
                idPersistencia,
                texto,
                inspector.UsuarioLogin,
                inspector.NombreVisual,
                inspector.Tipo);

            if (ok)
            {
                var mantenido = actual.InspectorOriginalId.GetValueOrDefault() == idPersistencia;
                Trace.TraceInformation(
                    mantenido ? "[COORD][INSPECTOR_MANTENIDO] SolicitudId={0}; InspectorId={1};" : "[COORD][INSPECTOR_REASIGNADO] SolicitudId={0}; InspectorAnteriorId={1}; InspectorNuevoId={2};",
                    mantenido ? new object[] { solicitudId, idPersistencia } : new object[] { solicitudId, actual.InspectorOriginalId.GetValueOrDefault(), idPersistencia });
                Trace.TraceInformation("[LV_INFORME][HABILITAR_OK] SolicitudId={0}; InspectorId={1};", solicitudId, idPersistencia);
            }

            return new RevisionDocumentalCoordinadorResultado
            {
                Ok = ok,
                Mensaje = ok
                    ? "Revision aceptada. LV e Informe Tecnico fueron habilitados exclusivamente para el inspector confirmado."
                    : "No fue posible aceptar la revision ni habilitar la fase operativa.",
                Registro = ok ? _dao.ObtenerPorSolicitud(solicitudId) : actual
            };
        }

        public bool RequiereAceptacionCoordinador(int solicitudId)
        {
            return solicitudId > 0 && _dao.ObtenerPorSolicitud(solicitudId) != null;
        }

        public bool EstaAceptadaParaInspector(int solicitudId, int inspectorId)
        {
            var registro = _dao.ObtenerPorSolicitud(solicitudId);
            var designacion = new AocrDesignacionDAO().ObtenerDesignacionVigente(solicitudId);
            return TieneAceptacionYDesignacionFirmada(registro, designacion, inspectorId);
        }

        public static bool TieneAceptacionYDesignacionFirmada(RevisionDocumentalCoordinadorRegistro registro,
            AocrDesignacionInspector designacion, int inspectorId)
        {
            return registro != null
                && string.Equals(registro.Estado, EstadoRevisionDocumentalCoordinador.AceptadaDcav, StringComparison.OrdinalIgnoreCase)
                && designacion != null && designacion.Vigente && designacion.Firmado
                && designacion.SolicitudId == registro.SolicitudId
                && inspectorId > 0 && designacion.InspectorId == inspectorId
                && designacion.FechaFirma.HasValue && !string.IsNullOrWhiteSpace(designacion.RutaDocumentoFirmado)
                && registro.InspectorConfirmadoId.GetValueOrDefault() == inspectorId
                && registro.FechaHabilitacionLv.HasValue
                && registro.FechaHabilitacionInforme.HasValue;
        }

        private string ValidarDocumentosAceptados(int solicitudId)
        {
            var estado = InfraBl != null ? InfraBl.ObtenerEstadoRevisionDocumental(solicitudId) : null;
            return estado == null
                ? "No se pudo verificar la revisión de todos los documentos. No se habilitó la siguiente fase."
                : RevisionDocumentalService.ValidarRevisionCompleta(estado.TotalDocumentosVigentes,
                    estado.DocumentosAceptados, estado.DocumentosObservadosDevueltos, requiereAceptacion: true);
        }

        public static string NormalizarObservacion(string valor)
        {
            var texto = (valor ?? string.Empty).Trim();
            if (texto.Length > 2000 || texto.IndexOf('<') >= 0 || texto.IndexOf('>') >= 0)
            {
                return null;
            }
            return texto;
        }

        private static RevisionDocumentalCoordinadorResultado Error(string mensaje)
        {
            return new RevisionDocumentalCoordinadorResultado { Ok = false, Mensaje = mensaje };
        }
    }
}
