using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Transactions;
using System.Web;
using System.Web.Mvc;
using CapaDatos.Constants;
using CapaNegocio;
using CapaModelo;
using CapaModelo.Common;
using CapaDatos.DAOs;
using CapaDatos.Models;
using CapaDatos.Services;
using CapaNegocio.Helpers;
using CapaNegocio.Services;
using CapaUtilidades;
using CapaPresentacion.Filters;
using CapaPresentacion.Helpers;
using CapaPresentacion.Infrastructure;
using CapaPresentacion.Models;
using CapaPresentacion.Models.ViewModels;
using CapaPresentacion.Services;
using iTextSharp.text.pdf;
using Newtonsoft.Json;
using Rotativa;
using LoggingServiceType = CapaDatos.Services.ILoggingService;
using LoggingFactoryType = CapaDatos.Services.LoggingServiceFactory;
using SecureConfigType = CapaDatos.Services.SecureConfigurationService;
using ResultadoOperacion = CapaNegocio.Services.ResultadoOperacion;

namespace CapaPresentacion.Controllers
{
    [AocrAuthorize(Modulo = "Inspeccion")]
    public class InspeccionController : Controller
    {
        private readonly HallazgoBL _hallazgoBL;
        private readonly LoggingServiceType _logger;

        // ✅ Inyección simple (no static)
        private readonly InspeccionBL _inspeccionBL;
        private readonly InspeccionDAO _inspeccionDAO;
        private readonly InspeccionHistorialDAO _historialDAO;
        private readonly InspeccionInformeDAO _informeDAO;
        private readonly ListaVerificacionOperacionalEaeDAO _listaVerificacionOperacionalEaeDAO;
        private readonly ListaVerificacionService _listaVerificacionService;
        private readonly DocumentoInspeccionDAO _documentoDAO;
        private readonly UsuarioInternoRTDAO _usuarioInternoRTDAO;
        private readonly AocrFirmaPosicionDocumentoDAO _firmaPosicionDocumentoDAO;
        private readonly SolicitudAOCRDAO _solicitudDAO;
        private readonly InspeccionService _inspeccionService;
        private readonly InspeccionCorreoService _inspeccionCorreoService;
        private readonly FirmaDigitalService _firmaDigitalService;
        private readonly RevisionDocumentalService _revisionDocumentalService;
        private readonly SolicitudEstadoTransitionBL _solicitudEstadoTransitionBL;
        private readonly SolicitudAocrInfraBL _solicitudAocrInfraBL;
        private readonly GeneracionAOCRService _generacionAocrService;
        private readonly DireccionWorkflowRouter _direccionWorkflowRouter;

        private const string ROL_ADMIN = "Administrador";
        private const string ROL_COORD = "CoordinadorInspecciones";
        private const string ROL_COORD_ALIAS = "Coordinador";
        // Rol unificado/forzado de la cuenta institucional GEN_COORDINACION.
        private const string ROL_COORD_GRUPO = "Coordinacion";
        private const string ROL_INSPECTOR = "Inspector";
        private const string ROL_JEFATURA = "JefaturaTecnica";
        private const string ROL_JEFE = "Jefe";
        private const string ROL_DIRECCION = "Direccion";
        private const string ROL_DIRECCION_JEFATURA_TECNICA = "DireccionJefaturaTecnica";
        private const string ROL_DIRECTOR = "Director";
        private const string ROL_DIRECTOR_GENERAL = "DirectorGeneral";
        private const string ROL_DIRDAC = "DIRDAC";
        private const string ROL_DIRCAV = "DIRCAV";
        private const string ROL_DIRECTOR_CERTIFICACIONES_DCAV = "DirectorCertificacionesDcav";
        private const string ROL_LEGAL = "Legal";
        private const string ROL_COORD_LEGAL = "CoordinacionLegal";
        private const string ROL_COORDINADOR_LEGAL = "CoordinadorLegal";
        private const string ROL_SOLICITANTE = "Solicitante";

        private const string ROLES_COORDINACION_Y_JEFATURA =
            ROL_COORD + "," + ROL_COORD_ALIAS + "," + ROL_COORD_GRUPO + "," + ROL_JEFATURA + "," + ROL_JEFE + "," + ROL_DIRECCION + "," + ROL_DIRECCION_JEFATURA_TECNICA + "," + ROL_DIRECTOR + "," + ROL_LEGAL + "," + ROL_COORD_LEGAL + "," + ROL_COORDINADOR_LEGAL + "," + ROL_ADMIN;
        private const string ROLES_GESTION_INSPECCION =
            ROLES_COORDINACION_Y_JEFATURA + "," + ROL_INSPECTOR;
        private const string ROLES_GESTION_INSPECCION_CON_SOLICITANTE =
            ROLES_GESTION_INSPECCION + "," + ROL_SOLICITANTE;
        private const string ROLES_FIRMA_DIRDAC = ROL_DIRECTOR_CERTIFICACIONES_DCAV + "," + ROL_DIRECCION + "," + ROL_DIRECCION_JEFATURA_TECNICA + "," + ROL_DIRECTOR + "," + ROL_DIRECTOR_GENERAL + "," + ROL_JEFATURA + "," + ROL_JEFE + "," + ROL_ADMIN + "," + ROL_DIRDAC;
        // La decisión institucional final es exclusiva de DIRDAC/Dirección/Jefatura (más Administrador).
        // Inspector y Coordinador no deben tener acceso ni siquiera a nivel de atributo: el guard interno
        // EsRolDireccionOJefatura() ya los rechazaba, esto alinea la primera capa de autorización.
        // Los filtros MVC deben reconocer los mismos alias DIRCAV/DCAV que la
        // matriz central y la validacion del rol activo dentro de las acciones.
        private const string ROLES_ACCESO_DECISION_INSTITUCIONAL_FINAL = ROLES_FIRMA_DIRDAC + ",DIRCAV,DCAV";

        // Seguridad: tamaño máximo permitido para PDF (10MB)
        private const int MAX_PDF_BYTES = 10 * 1024 * 1024;

        // Carpeta de informes
        private const string CARPETA_VIRTUAL_INFORMES = "~/App_Data/Uploads/Inspecciones";
        private const string CARPETA_VIRTUAL_INFORMES_TECNICOS = "~/App_Data/Uploads/Inspecciones/InformesTecnicos";
        private const string CARPETA_VIRTUAL_INFORMES_TECNICOS_FIRMADOS = "~/App_Data/Uploads/Inspecciones/InformesTecnicos/Firmados";
        private const string CARPETA_VIRTUAL_LV_EAE = "~/App_Data/Uploads/Inspecciones/ListasVerificacionEae";
        private const string CARPETA_VIRTUAL_LV_EAE_FIRMADAS = "~/App_Data/Uploads/Inspecciones/ListasVerificacionEae/Firmadas";
        private const string CARPETA_STORAGE_LV_EAE = "Uploads/Inspecciones/ListasVerificacionEae";
        private const string CARPETA_STORAGE_LV_EAE_FIRMADAS = "Uploads/Inspecciones/ListasVerificacionEae/Firmadas";
        private const string CARPETA_STORAGE_INFORMES = "Uploads/Inspecciones";
        private const string CARPETA_STORAGE_INFORMES_TECNICOS = "Uploads/Inspecciones/InformesTecnicos";
        private const string CARPETA_STORAGE_INFORMES_TECNICOS_FIRMADOS = "Uploads/Inspecciones/InformesTecnicos/Firmados";
        private const string CARPETA_STORAGE_ADJUNTOS_INFORME = "Uploads/Inspecciones/InformesTecnicos/Adjuntos";
        private const string CARPETA_STORAGE_TEMP_PDF = "Uploads/TempPdf";
        private const string CARPETA_VIRTUAL_TEMP_PDF = "~/App_Data/TempPdf";
        private const string CARPETA_VIRTUAL_ADJUNTOS_INFORME = "~/App_Data/Uploads/Inspecciones/InformesTecnicos/Adjuntos";
        private const string CARPETA_VIRTUAL_DOCUMENTOS_SOLICITANTE = "~/App_Data/Uploads/Inspecciones/DocumentosSolicitante";
        private readonly CapaNegocio.Interfaces.IUsuarioContextoService _usuarioContexto = System.Web.Mvc.DependencyResolver.Current.GetService<CapaNegocio.Interfaces.IUsuarioContextoService>() ?? new CapaNegocio.Services.UsuarioContextoService();

        public InspeccionController()
        {
            _hallazgoBL = new HallazgoBL();
            _inspeccionBL = new InspeccionBL();
            _inspeccionDAO = new InspeccionDAO();
            _historialDAO = new InspeccionHistorialDAO();
            _informeDAO = new InspeccionInformeDAO();
            _listaVerificacionOperacionalEaeDAO = new ListaVerificacionOperacionalEaeDAO();
            _listaVerificacionService = new ListaVerificacionService();
            _documentoDAO = new DocumentoInspeccionDAO();
            _usuarioInternoRTDAO = new UsuarioInternoRTDAO();
            _firmaPosicionDocumentoDAO = new AocrFirmaPosicionDocumentoDAO();
            _solicitudDAO = new SolicitudAOCRDAO();
            _inspeccionService = new InspeccionService();
            _inspeccionCorreoService = new InspeccionCorreoService();
            _firmaDigitalService = new FirmaDigitalService();
            _revisionDocumentalService = new RevisionDocumentalService();
            _solicitudEstadoTransitionBL = new SolicitudEstadoTransitionBL();
            _solicitudAocrInfraBL = new SolicitudAocrInfraBL();
            _generacionAocrService = new GeneracionAOCRService();
            _direccionWorkflowRouter = new DireccionWorkflowRouter();
            _logger = LoggingFactoryType.Create();
        }

        private int ObtenerCodigoUsuario()
        {
            var ctx = _usuarioContexto.ObtenerContextoActual();
            return ctx.UsuarioId;
        }

        private int ObtenerIdUsuarioActual()
        {
            var ctx = _usuarioContexto.ObtenerContextoActual();
            return ctx.UsuarioId;
        }

        private string ObtenerCodigoUsuarioSesion()
        {
            var ctx = _usuarioContexto.ObtenerContextoActual();
            return ctx.CodigoInstitucional ?? string.Empty;
        }

        private bool EsAdmin() => User != null && User.IsInRole(ROL_ADMIN);

        private bool UsuarioTieneAlMenosUnRol(params string[] roles)
        {
            if (User == null || roles == null || roles.Length == 0)
            {
                return false;
            }

            return roles.Any(rol => !string.IsNullOrWhiteSpace(rol) && User.IsInRole(rol));
        }

        private bool EsRolCoordinacionYJefatura()
        {
            if (EsAdmin())
            {
                return true;
            }

            return UsuarioTieneAlMenosUnRol(
                ROL_COORD,
                ROL_COORD_ALIAS,
                ROL_COORD_GRUPO,
                ROL_JEFATURA,
                ROL_JEFE,
                ROL_DIRECCION,
                ROL_DIRECCION_JEFATURA_TECNICA,
                ROL_DIRECTOR,
                ROL_DIRDAC,
                ROL_DIRECTOR_CERTIFICACIONES_DCAV,
                ROL_LEGAL,
                ROL_COORD_LEGAL,
                ROL_COORDINADOR_LEGAL);
        }

        private bool EsRolDecisionCoordinacionJefatura()
        {
            if (EsAdmin())
            {
                return true;
            }

            return UsuarioTieneAlMenosUnRol(
                ROL_COORD,
                ROL_COORD_ALIAS,
                ROL_COORD_GRUPO,
                ROL_JEFATURA,
                ROL_JEFE,
                ROL_DIRECCION,
                ROL_DIRECCION_JEFATURA_TECNICA,
                ROL_DIRECTOR,
                ROL_DIRDAC);
        }

        private bool EsRolDireccionOJefatura()
        {
            var permisosRolActivo = SidebarPermissionHelper.Resolve(
                Session["Rol"] as string ?? string.Empty,
                Session["RolesRaw"] ?? Session["Roles"]);

            return permisosRolActivo.EsAdministrador
                || permisosRolActivo.EsDcavRol
                || permisosRolActivo.EsDirdacRol
                || permisosRolActivo.EsDirectorGeneralRol;
        }

        private bool EsRolInspector()
        {
            return User != null && User.IsInRole(ROL_INSPECTOR);
        }

        private bool EsRolDcavSeleccionado()
        {
            return SidebarPermissionHelper.Resolve(Session["Rol"] as string ?? string.Empty,
                Session["RolesRaw"] ?? Session["Roles"]).EsDcavRol;
        }

        private bool EsRolInspectorSeleccionado()
        {
            var rolActual = RoleGroupingHelper.NormalizeSelectedRole(Session["Rol"] as string ?? string.Empty);
            var rolesSesion = RoleGroupingHelper.ExtractRoles(Session["RolesRaw"] ?? Session["Roles"], Session["Rol"] as string);

            return RoleGroupingHelper.IsInspectorTecnico(rolActual)
                && (rolesSesion.Count == 0 || RoleGroupingHelper.HasAnyRawRole(rolesSesion, ROL_INSPECTOR, "Tecnico", "EvaluadorTecnico"));
        }

        private bool EsRolCoordinacionYJefaturaSeleccionado()
        {
            var rolActual = RoleGroupingHelper.NormalizeSelectedRole(Session["Rol"] as string ?? string.Empty);
            if (RoleGroupingHelper.IsAdministrador(rolActual) || RoleGroupingHelper.IsDireccionJefaturaTecnica(rolActual))
            {
                return true;
            }

            if (!RoleGroupingHelper.IsCoordinacion(rolActual))
            {
                return false;
            }

            var rolesSesion = RoleGroupingHelper.ExtractRoles(Session["RolesRaw"] ?? Session["Roles"], Session["Rol"] as string);
            return rolesSesion.Count == 0 || RoleGroupingHelper.HasAnyRawRole(
                rolesSesion,
                ROL_COORD,
                ROL_COORD_ALIAS,
                ROL_COORD_GRUPO,
                ROL_JEFATURA,
                ROL_JEFE,
                ROL_DIRECCION,
                ROL_DIRECCION_JEFATURA_TECNICA,
                ROL_DIRECTOR,
                ROL_DIRDAC,
                ROL_LEGAL,
                ROL_COORD_LEGAL,
                ROL_COORDINADOR_LEGAL);
        }

        private bool PuedeGestionarInformeTecnicoModal(Inspeccion inspeccion)
        {
            if (inspeccion == null || !PuedeAccederInspeccion(inspeccion))
            {
                return false;
            }

            return EsAdmin() || EsRolInspector() || EsRolDecisionCoordinacionJefatura();
        }

        private bool PuedeEditarInformeTecnicoModal(Inspeccion inspeccion)
        {
            if (inspeccion == null || !PuedeAccederInspeccion(inspeccion))
            {
                return false;
            }

            if (!EsAdmin() && !EsRolInspector())
            {
                return false;
            }

            return InspectorTieneRevisionDocumentalConfirmada(inspeccion);
        }

        private static string ObtenerEstadoInformeNormalizado(InspeccionInformeTecnico informe)
        {
            return ((informe != null ? informe.EstadoInforme : null) ?? string.Empty).Trim();
        }

        private static bool InformeEstaDevueltoParaCorreccion(InspeccionInformeTecnico informe)
        {
            var estado = ObtenerEstadoInformeNormalizado(informe);
            return string.Equals(estado, "DEVUELTO_DIRECCION", StringComparison.OrdinalIgnoreCase)
                || string.Equals(estado, AocrEstadosProceso.InformeTecnicoDevueltoInspector, StringComparison.OrdinalIgnoreCase)
                || string.Equals(estado, "RECHAZADO_DIRDAC", StringComparison.OrdinalIgnoreCase)
                || string.Equals(estado, "DEVUELTO_COORDINADOR", StringComparison.OrdinalIgnoreCase);
        }

        private static bool InformeEstaEnRevisionInstitucionalDirdac(InspeccionInformeTecnico informe)
        {
            var estado = ObtenerEstadoInformeNormalizado(informe);
            return InformeTecnicoEstadosInstitucionales.PuedeRevisarDireccion(estado);
        }

        private static bool InformeTieneDecisionInstitucionalFinal(InspeccionInformeTecnico informe)
        {
            var estado = ObtenerEstadoInformeNormalizado(informe);
            return informe != null
                && (informe.FirmadoDirdac
                    || informe.NotificadoRt
                    || string.Equals(estado, AocrEstadosProceso.InformeTecnicoAprobadoDirdac, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(estado, AocrEstadosProceso.InformeTecnicoAprobadoDcav, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(estado, "APROBADO_DIRECCION", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(estado, "FIRMADO_FINAL", StringComparison.OrdinalIgnoreCase));
        }

        private static bool InformePuedeTomarDecisionInstitucionalFinal(InspeccionInformeTecnico informe)
        {
            var estado = ObtenerEstadoInformeNormalizado(informe);
            return informe != null
                && !InformeTieneDecisionInstitucionalFinal(informe)
                && !InformeEstaDevueltoParaCorreccion(informe)
                && InformeTecnicoEstadosInstitucionales.PuedeRevisarDireccion(estado);
        }

        private static bool InformePuedeEditarsePorInspector(InspeccionInformeTecnico informe)
        {
            if (informe == null || !informe.FirmadoInspector || InformeEstaDevueltoParaCorreccion(informe))
            {
                return true;
            }

            var ncDao = new CapaDatos.DAOs.NoConformidadDAO();
            var nc = ncDao.ObtenerUltimaPorInforme(informe.CodigoInforme);
            if (nc != null && nc.Estado == "CERRADA" && informe.Resultado == "INSATISFACTORIO")
            {
                return true; // Reevaluación permitida tras cerrar NC
            }

            return false;
        }

        private string ObtenerMensajeBloqueoEdicionInformeTecnico(InspeccionInformeTecnico informe)
        {
            if (informe == null || InformePuedeEditarsePorInspector(informe))
            {
                return string.Empty;
            }

            if (InformeEstaEnRevisionInstitucionalDirdac(informe))
            {
                return "El Informe Técnico ya fue firmado y enviado a DIRDAC / Dirección - Jefatura. Solo podrá editarlo nuevamente si es devuelto para corrección.";
            }

            if (InformeTieneDecisionInstitucionalFinal(informe))
            {
                return "El Informe Técnico ya cuenta con decisión institucional final. No es posible editarlo desde el panel del inspector.";
            }

            return "El Informe Técnico ya fue firmado digitalmente. Solo podrá crear una nueva versión para reevaluación si la No Conformidad es subsanada y aceptada.";
        }

        private bool EsSolicitudAjaxInformeTecnico()
        {
            if (Request == null)
            {
                return false;
            }

            return Request.IsAjaxRequest()
                || string.Equals(Request["modalRequest"], "true", StringComparison.OrdinalIgnoreCase);
        }

        private bool EsSolicitudAjaxListaVerificacionOperacionalEae()
        {
            if (Request == null)
            {
                return false;
            }

            return Request.IsAjaxRequest();
        }

        private ActionResult DevolverResultadoModalInformeTecnico(int statusCode, string mensaje)
        {
            if (EsSolicitudAjaxInformeTecnico())
            {
                Response.StatusCode = statusCode;
                Response.TrySkipIisCustomErrors = true;
                Response.SuppressFormsAuthenticationRedirect = true;
                return Json(new { success = false, message = mensaje }, JsonRequestBehavior.AllowGet);
            }

            return new HttpStatusCodeResult(statusCode, mensaje);
        }

        private ActionResult DevolverResultadoListaVerificacionOperacionalEae(int statusCode, string mensaje)
        {
            if (EsSolicitudAjaxListaVerificacionOperacionalEae())
            {
                Response.StatusCode = statusCode;
                Response.TrySkipIisCustomErrors = true;
                Response.SuppressFormsAuthenticationRedirect = true;
                return Json(new { success = false, message = mensaje }, JsonRequestBehavior.AllowGet);
            }

            return new HttpStatusCodeResult(statusCode, mensaje);
        }

        private ActionResult DevolverPendientesLista(ValidacionListaVerificacionResultado resultado)
        {
            if (Response != null)
            {
                Response.StatusCode = 400;
                Response.TrySkipIisCustomErrors = true;
                Response.SuppressFormsAuthenticationRedirect = true;
            }
            return Json(new
            {
                success = false,
                message = resultado != null ? resultado.Mensaje : "Existen elementos obligatorios pendientes en la lista de verificación.",
                cantidadPendientes = resultado != null ? resultado.CantidadPendientes : 0,
                pendientes = resultado != null && resultado.Pendientes != null
                    ? resultado.Pendientes.Select(p => new { codigo = p.Codigo, etiqueta = p.Etiqueta, errores = p.Errores })
                    : Enumerable.Empty<object>(),
                erroresCabecera = resultado != null ? resultado.ErroresCabecera : new List<string>()
            }, JsonRequestBehavior.AllowGet);
        }

        private int ResolverCodigoInspeccionDesdeRequest(string valorPrincipal = null)
        {
            var candidatos = new[]
            {
                valorPrincipal,
                Request?.Unvalidated?.Form?["id"],
                Request?.Unvalidated?.Form?["codigoInspeccion"],
                Request?.Unvalidated?.Form?["lvCodigoInspeccion"],
                Request?.Unvalidated?.QueryString["id"],
                Request?.Unvalidated?.QueryString["codigoInspeccion"],
                Request?.Unvalidated?.QueryString["lvCodigoInspeccion"]
            };

            foreach (var candidato in candidatos)
            {
                int codigoInspeccion;
                if (int.TryParse(candidato, out codigoInspeccion) && codigoInspeccion > 0)
                {
                    return codigoInspeccion;
                }

                var referenciaDetalle = (candidato ?? string.Empty).Trim();
                if (referenciaDetalle.Length == 0)
                {
                    continue;
                }

                var inspeccion = _inspeccionDAO.ObtenerPorReferenciaDetalle(referenciaDetalle);
                if (inspeccion != null && inspeccion.CodigoInspeccion > 0)
                {
                    return inspeccion.CodigoInspeccion;
                }
            }

            return 0;
        }

        private JsonResult DevolverJsonErrorInformeTecnico(int statusCode, string mensaje)
        {
            Response.StatusCode = statusCode;
            Response.TrySkipIisCustomErrors = true;
            Response.SuppressFormsAuthenticationRedirect = true;
            return Json(new { success = false, code = statusCode, message = mensaje }, JsonRequestBehavior.AllowGet);
        }

        private HashSet<int> ObtenerIdsInspectorActual()
        {
            var ids = new HashSet<int>();
            var usuarioIdActual = ObtenerIdUsuarioActual();
            var codigoUsuarioTexto = ObtenerCodigoUsuarioSesion();
            var codigoUsuarioNumerico = ObtenerCodigoUsuario();

            if (usuarioIdActual > 0)
            {
                ids.Add(usuarioIdActual);
            }

            if (!EsRolInspector())
            {
                if (codigoUsuarioNumerico > 0)
                {
                    ids.Add(codigoUsuarioNumerico);
                }

                return ids;
            }

            try
            {
                UsuarioInternoRTRegistro inspectorActual = null;

                if (usuarioIdActual > 0)
                {
                    inspectorActual = _usuarioInternoRTDAO.ObtenerInspectorActivoPorTecnicoIdOUsuarioId(usuarioIdActual);
                }

                if (inspectorActual == null && !string.IsNullOrWhiteSpace(codigoUsuarioTexto))
                {
                    inspectorActual = _usuarioInternoRTDAO.ObtenerActivoPorCodigoUsuario(codigoUsuarioTexto)
                        ?? _usuarioInternoRTDAO.ObtenerInspectorAsignableActivo(codigoUsuarioTexto);
                }

                if (inspectorActual == null && codigoUsuarioNumerico > 0)
                {
                    inspectorActual = _usuarioInternoRTDAO.ObtenerInspectorActivoPorTecnicoIdOUsuarioId(codigoUsuarioNumerico);
                }

                if (inspectorActual != null)
                {
                    if (inspectorActual.UsuarioId.HasValue && inspectorActual.UsuarioId.Value > 0)
                    {
                        ids.Add(inspectorActual.UsuarioId.Value);
                    }

                    if (inspectorActual.TecnicoId.HasValue && inspectorActual.TecnicoId.Value > 0)
                    {
                        ids.Add(inspectorActual.TecnicoId.Value);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[InspeccionesController] No se pudieron resolver ids equivalentes del inspector actual. Usuario=" + ObtenerUsuarioActual() + ", UserIdSesion=" + usuarioIdActual + ", CodigoUsuarioSesion=" + (string.IsNullOrWhiteSpace(codigoUsuarioTexto) ? "N/D" : codigoUsuarioTexto) + ", Error=" + ex.Message);
            }

            if (codigoUsuarioNumerico > 0)
            {
                ids.Add(codigoUsuarioNumerico);
            }

            return ids;
        }

        private bool PuedeConsultarDocumentosTecnicosInstitucionales()
        {
            var permisos = SidebarPermissionHelper.Resolve(Session["Rol"] as string ?? string.Empty,
                Session["RolesRaw"] ?? Session["Roles"]);
            return permisos.EsCoordinadorRol || permisos.EsDcavRol || permisos.EsDirdacRol;
        }

        private bool PuedeAccederInspeccion(Inspeccion ins)
        {
            if (ins == null) return false;
            if (EsAdmin()) return true;

            if (User.IsInRole(ROL_SOLICITANTE))
            {
                return PuedeAccederSolicitante(ins);
            }

            if (EsRolCoordinacionYJefatura())
                return true;

            if (EsRolInspector())
            {
                var inspectorIds = ObtenerIdsInspectorActual();
                if (ins.CodigoInspector.HasValue && inspectorIds.Contains(ins.CodigoInspector.Value))
                {
                    return true;
                }

                var codigoUsuarioTexto = ObtenerCodigoUsuarioSesion();
                return InspectorTextoCoincide(ins.InspectorPrincipalCedula, codigoUsuarioTexto)
                    || InspectorTextoCoincide(ins.InspectorApoyoCedula, codigoUsuarioTexto);
            }

            return false;
        }

        private bool ValidarAutorizacionFlujoInspeccion(int codigoInspeccion, string accion, out string motivo, int? codigoInforme = null)
        {
            return AocrPresentacionAuthorizationHelper.EsPermitido(
                HttpContext,
                "Inspeccion",
                accion,
                out motivo,
                codigoInspeccion: codigoInspeccion > 0 ? codigoInspeccion : (int?)null,
                codigoInforme: codigoInforme);
        }

        private static bool InspectorTextoCoincide(string valorAsignado, string codigoUsuarioSesion)
        {
            return !string.IsNullOrWhiteSpace(valorAsignado)
                && !string.IsNullOrWhiteSpace(codigoUsuarioSesion)
                && string.Equals(valorAsignado.Trim(), codigoUsuarioSesion.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private static List<Inspeccion> FiltrarInspeccionesPorEstadoMenu(IEnumerable<Inspeccion> inspecciones, string estadoFiltro)
        {
            var lista = (inspecciones ?? Enumerable.Empty<Inspeccion>()).Where(ins => ins != null).ToList();
            if (string.IsNullOrWhiteSpace(estadoFiltro))
            {
                return lista;
            }

            return lista.Where(ins => CoincideFiltroEstadoInspeccion(ins.Estado, estadoFiltro)).ToList();
        }

        private static bool CoincideFiltroEstadoInspeccion(string estadoInspeccion, string estadoFiltro)
        {
            var filtro = (estadoFiltro ?? string.Empty).Trim().ToUpperInvariant()
                .Replace(" ", "_")
                .Replace("-", "_");

            if (string.IsNullOrWhiteSpace(filtro))
            {
                return true;
            }

            var estado = EstadosInspeccion.NormalizarEstado(estadoInspeccion);
            switch (filtro)
            {
                case "ASIGNADA":
                case "ASIGNADO":
                case "ACEPTADA":
                    return string.Equals(estado, EstadosInspeccion.ACEPTADA, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(estado, EstadosInspeccion.VERIFICACION_SOLICITUD, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(estado, EstadosInspeccion.SUBSANADA, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(estado, EstadosInspeccion.PAGO_VALIDADO, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(estado, EstadosInspeccion.VIATICOS_REQUERIDOS, StringComparison.OrdinalIgnoreCase);
                case "EN_INSPECCION":
                case "FASE_INSPECCION":
                case "EN_CURSO":
                case "EN_PROCESO":
                    return string.Equals(estado, EstadosInspeccion.EN_INSPECCION, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(estado, EstadosInspeccion.INFORME_ELABORADO, StringComparison.OrdinalIgnoreCase);
                case "OBSERVADA":
                case "OBSERVADAS":
                case "OBSERVACION":
                    return string.Equals(estado, EstadosInspeccion.OBSERVADA, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(estado, EstadosInspeccion.OBSERVACION_DOCUMENTAL, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(estado, EstadosInspeccion.RESULTADO_NO_SATISFACTORIO, StringComparison.OrdinalIgnoreCase);
                case "FINALIZADA":
                case "FINALIZADAS":
                case "CERRADA":
                    return string.Equals(estado, EstadosInspeccion.RESULTADO_SATISFACTORIO, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(estado, EstadosInspeccion.CERRADA, StringComparison.OrdinalIgnoreCase);
                default:
                    return string.Equals(estado, EstadosInspeccion.NormalizarEstado(filtro), StringComparison.OrdinalIgnoreCase);
            }
        }

        private void LogInspeccionIndexSidebarCompare(IEnumerable<Inspeccion> inspecciones, string estadoFiltro, IEnumerable<int> inspectorIds)
        {
            try
            {
                var lista = (inspecciones ?? Enumerable.Empty<Inspeccion>()).Where(ins => ins != null).ToList();
                _logger.LogInfo("[INSPECCION_INDEX][SIDEBAR_COMPARE] Cantidad=" + lista.Count
                    + "; IDs=" + string.Join(",", lista.Select(ins => ins.CodigoInspeccion).OrderBy(id => id))
                    + "; Estados=" + string.Join(", ", lista.GroupBy(ins => EstadosInspeccion.NormalizarEstado(ins.Estado)).OrderBy(g => g.Key).Select(g => g.Key + ":" + g.Count()))
                    + "; Usuario=" + ObtenerUsuarioActual()
                    + "; UserIdSesion=" + ObtenerIdUsuarioActual()
                    + "; CodigoUsuarioSesion=" + (string.IsNullOrWhiteSpace(ObtenerCodigoUsuarioSesion()) ? "N/D" : ObtenerCodigoUsuarioSesion())
                    + "; Rol=" + ObtenerRolActual()
                    + "; EstadoFiltro=" + (estadoFiltro ?? string.Empty)
                    + "; IdsFiltroInspector=" + string.Join(",", inspectorIds ?? Enumerable.Empty<int>()));
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[INSPECCION_INDEX][SIDEBAR_COMPARE] No se pudo registrar comparativo. Error=" + ex.Message);
            }
        }

        // ============================================================
        // ✅ LISTADO (POR ROL)
        // ============================================================
        [Authorize(Roles = ROLES_GESTION_INSPECCION)]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "Index")]
        public ActionResult Index(string vista = null, string estado = null)
        {
            var esBandejaInspector = EsRolInspectorSeleccionado();
            var estadoFiltro = (estado ?? string.Empty).Trim();
            var inspectorIdsLog = new List<int>();
            if (string.Equals((vista ?? string.Empty).Trim(), "revision-documental", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction("Index", "RevisionDocumental");
            }

            _logger.LogInfo("[InspeccionesController] Inicio pantalla gestion inspecciones. Usuario=" + ObtenerUsuarioActual() + ", Rol=" + ObtenerRolActual());

            List<Inspeccion> lista;

            if (EsRolCoordinacionYJefaturaSeleccionado())
            {
                lista = _inspeccionBL.ListarTodas();
            }
            else
            {
                var inspectorIds = ObtenerIdsInspectorActual().Where(id => id > 0).ToList();
                inspectorIdsLog = inspectorIds;
                var inspeccionesNoHabilitadas = 0;
                _logger.LogInfo("[InspeccionesController] Inspector actual. UserIdSesion=" + ObtenerIdUsuarioActual() + ", CodigoUsuarioSesion=" + (string.IsNullOrWhiteSpace(ObtenerCodigoUsuarioSesion()) ? "N/D" : ObtenerCodigoUsuarioSesion()) + ", IdsFiltro=" + string.Join(",", inspectorIds));

                var contextoBandeja = AocrUserContextService.ToBandejaRoleContext(
                    AocrUserContextService.FromHttpContext(HttpContext));
                var inspeccionesAsignadas = new InspectorBandejaService()
                    .ObtenerInspeccionesAsignadas(contextoBandeja, incluirApoyoLv: esBandejaInspector)
                    .ToList();

                if (esBandejaInspector)
                {
                    var inspeccionesHabilitadasPorId = new Dictionary<int, bool>();
                    foreach (var inspeccion in inspeccionesAsignadas)
                    {
                        if (inspeccion == null || inspeccion.CodigoInspeccion <= 0)
                        {
                            continue;
                        }

                        var habilitada = _revisionDocumentalService.PuedeInspectorAbrirFaseOperativaLv(inspeccion);
                        inspeccionesHabilitadasPorId[inspeccion.CodigoInspeccion] = habilitada;
                        if (!habilitada)
                        {
                            inspeccionesNoHabilitadas++;
                        }
                    }

                    lista = inspeccionesAsignadas;
                    ViewBag.InspeccionesHabilitadasPorId = inspeccionesHabilitadasPorId;
                }
                else
                {
                    lista = inspeccionesAsignadas;
                }

                ViewBag.CantidadInspeccionesNoHabilitadas = inspeccionesNoHabilitadas;
            }

            lista = FiltrarInspeccionesPorEstadoMenu(lista, estadoFiltro);
            LogInspeccionIndexSidebarCompare(lista, estadoFiltro, inspectorIdsLog);

            if (lista == null)
            {
                _logger.LogWarning("[InspeccionesController] Lista de inspecciones vino NULL.");
            }
            else if (lista.Count == 0)
            {
                _logger.LogWarning("[InspeccionesController] No hay inspecciones para el usuario actual.");
            }
            else
            {
                _logger.LogInfo("[InspeccionesController] Inspecciones recibidas=" + lista.Count);
            }

            // Resolver nombres de inspector por fila (cat·logo RT + solicitud).
            var nombresInspector = new Dictionary<int, string>();
            var solicitudesPorInspeccion = new Dictionary<int, SolicitudAOCR>();
            if (lista != null)
            {
                foreach (var insp in lista)
                {
                    if (insp == null) { continue; }
                    SolicitudAOCR solicitudFila = null;
                    try { solicitudFila = _solicitudDAO.ObtenerPorId(insp.CodigoSolicitud); } catch { }
                    nombresInspector[insp.CodigoInspeccion] = ResolverInspectorAsignadoNombre(insp, solicitudFila);
                    if (solicitudFila != null) { solicitudesPorInspeccion[insp.CodigoInspeccion] = solicitudFila; }
                }
            }
            var estadosRevisionPorInspeccion = new Dictionary<int, EstadoRevisionDocumental>();
            if (lista != null)
            {
                foreach (var insp in lista)
                {
                    if (insp == null || insp.CodigoInspeccion <= 0)
                    {
                        continue;
                    }

                    estadosRevisionPorInspeccion[insp.CodigoInspeccion] = ObtenerEstadoRevisionDocumentalSeguro(insp.CodigoSolicitud);
                }
            }
            ViewBag.InspectoresNombres = nombresInspector;
            ViewBag.SolicitudesPorInspeccion = solicitudesPorInspeccion;
            ViewBag.EstadosRevisionDocumentalPorInspeccion = estadosRevisionPorInspeccion;
            ViewBag.EsBandejaInspector = esBandejaInspector;
            ViewBag.VistaActualInspeccion = vista ?? string.Empty;
            ViewBag.EstadoFiltroInspeccion = estadoFiltro;

            return View("~/Views/Inspeccion/Index.cshtml", lista);
        }

        // ============================================================
        // ✅ DETALLE
        // ============================================================
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "Detalle")]
        [AocrAuthorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE)]
        public ActionResult Detalle(string id)
        {
            var referenciaDetalle = string.IsNullOrWhiteSpace(id) ? string.Empty : id.Trim();
            if (string.IsNullOrWhiteSpace(referenciaDetalle))
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            var inspeccion = ResolverInspeccionDetalle(referenciaDetalle);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");

            SolicitudAOCR solicitudDetalle = null;
            try
            {
                if (inspeccion.CodigoSolicitud > 0)
                {
                    solicitudDetalle = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] Error cargando solicitud para ruta amigable. Referencia="
                    + referenciaDetalle + ", InspeccionId=" + inspeccion.CodigoInspeccion + ", Error=" + ex.Message);
            }

            if ((EsRolInspector() || EsAdmin())
                && !PuedeInspectorAccederDetalleDocumental(inspeccion, solicitudDetalle, out var mensajeAccesoDetalleDocumental))
            {
                return new HttpStatusCodeResult(403, mensajeAccesoDetalleDocumental);
            }

            var referenciaCanonica = ObtenerReferenciaDetalle(inspeccion, solicitudDetalle);
            var rutaCanonica = ConstruirRutaDetalle(referenciaCanonica);
            var rutaActual = Request != null && Request.Url != null ? Request.Url.AbsolutePath : string.Empty;
            var estacionesUrl = Request?.QueryString.GetValues("estacionId");
            if (estacionesUrl != null && estacionesUrl.Length > 1)
            {
                var valores = estacionesUrl.Distinct(StringComparer.Ordinal).ToList();
                if (valores.Count != 1) return new HttpStatusCodeResult(400, "La URL contiene estaciones distintas. Seleccione una sola estación.");
                return Redirect(CombinarParametrosNavegacion(rutaCanonica + Request.Url.Query,
                    new Dictionary<string, string> { { "estacionId", valores[0] } }));
            }
            if (!string.IsNullOrWhiteSpace(rutaCanonica)
                && (!string.Equals(referenciaDetalle, referenciaCanonica, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(rutaActual, rutaCanonica, StringComparison.OrdinalIgnoreCase)))
            {
                // La estación y la apertura de LV pertenecen a la navegación actual.
                // Perder la consulta vuelve a la primera estación (incluso si ya firmó).
                return Redirect(rutaCanonica + (Request.Url?.Query ?? string.Empty));
            }

            var codigoInspeccion = inspeccion.CodigoInspeccion;

            _logger.LogInfo("[GestionInspeccion] Inicio Detalle. Referencia=" + referenciaCanonica + ", InspeccionId=" + codigoInspeccion + ", Usuario=" + ObtenerUsuarioActual() + ", Rol=" + ObtenerRolActual());

            _logger.LogInfo("[GestionInspeccion] InspeccionId=" + inspeccion.CodigoInspeccion + ", SolicitudId=" + inspeccion.CodigoSolicitud + ", EstadoActual=" + (inspeccion.Estado ?? "") + ", InspectorAsignado=" + (inspeccion.CodigoInspector.HasValue ? inspeccion.CodigoInspector.Value.ToString() : "null"));

            var esApoyoLv = EsInspectorApoyoLv(inspeccion);
            ViewBag.EsInspectorApoyoLv = esApoyoLv;
            if (!PuedeAccederInspeccion(inspeccion) && !esApoyoLv)
            {
                _logger.LogWarning("[GestionInspeccion] PuedeGestionar=False, Motivo=Rol sin permisos para detalle. Usuario=" + ObtenerUsuarioActual() + ", Rol=" + ObtenerRolActual() + ", InspeccionId=" + codigoInspeccion);
                return new HttpStatusCodeResult(403, "No autorizado para ver esta inspección.");
            }

            _logger.LogInfo("[GestionInspeccion] PuedeGestionar=True para detalle. InspeccionId=" + codigoInspeccion);
            ViewBag.OrdenesParaCorreccion = solicitudDetalle != null
                ? new OrdenRecaudacionDAO().ListarPorUsuarioModel(solicitudDetalle.CodigoUsuario, null)
                    .Where(o => o.CodigoSolicitud == inspeccion.CodigoSolicitud.ToString()).ToList()
                : new List<CapaDatos.Models.OrdenRecaudacionModel>();

            try
            {
                ViewBag.Hallazgos = _hallazgoBL.ObtenerPorInspeccion(codigoInspeccion);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] Error cargando hallazgos en Detalle. InspeccionId=" + codigoInspeccion + ", Error=" + ex.Message);
                ViewBag.Hallazgos = new List<Hallazgo>();
            }

            try
            {
                ViewBag.HistorialEstados = _historialDAO.ObtenerPorInspeccion(codigoInspeccion);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] Error cargando historial en Detalle. InspeccionId=" + codigoInspeccion + ", Error=" + ex.Message);
                ViewBag.HistorialEstados = new List<InspeccionHistorialEstado>();
            }

            try
            {
                ViewBag.InformeTecnico = ObtenerInformeEstacionActual(codigoInspeccion);
                ViewBag.InformesHistoricosSinEstacion = _informeDAO.ListarUltimosPorEstacion(codigoInspeccion)
                    .Where(i => !i.EstacionId.HasValue && i.Finalizado).ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] Error cargando informe tecnico en Detalle. InspeccionId=" + codigoInspeccion + ", Error=" + ex.Message);
                ViewBag.InformeTecnico = null;
            }

            var informeRevisionInstitucional = ViewBag.InformeTecnico as InspeccionInformeTecnico;
            var vistaOperativaForzada = string.Equals(Request != null ? Request.QueryString["vista"] : null, "operativa", StringComparison.OrdinalIgnoreCase);
            if (!vistaOperativaForzada
                && !EsAdmin()
                && EsRolDireccionOJefatura()
                && informeRevisionInstitucional != null
                && informeRevisionInstitucional.CodigoInforme > 0)
            {
                return RedirectToAction("RevisionDireccion", new { codigoInforme = informeRevisionInstitucional.CodigoInforme });
            }

            try
            {
                ViewBag.DocumentosSolicitante = _documentoDAO.ObtenerPorInspeccion(codigoInspeccion);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] Error cargando documentos en Detalle. InspeccionId=" + codigoInspeccion + ", Error=" + ex.Message);
                ViewBag.DocumentosSolicitante = new List<DocumentoInspeccion>();
            }

            CerrarRevisionDocumentalAutomaticamenteSiCorresponde(inspeccion);
            inspeccion = _inspeccionDAO.ObtenerPorId(codigoInspeccion) ?? inspeccion;
            ViewBag.EstadoRevisionDocumental = ObtenerEstadoRevisionDocumentalSeguro(inspeccion.CodigoSolicitud);
            ViewBag.RevisionDocumentalGuardadaParaPlanificar = _revisionDocumentalService.PuedeRegistrarPlanificacionDocumental(inspeccion.CodigoSolicitud);
            ViewBag.PuedeAbrirFaseOperativaLv = _revisionDocumentalService.PuedeInspectorAbrirFaseOperativaLv(inspeccion, solicitudDetalle);
            try
            {
                ViewBag.PendienteCargaDocumentalRt = new AocrPostPagoWorkflowService()
                    .SolicitudTienePendienteCargaDocumentalRt(inspeccion.CodigoSolicitud);
            }
            catch
            {
                ViewBag.PendienteCargaDocumentalRt = false;
            }

            try
            {
                ViewBag.Solicitud = solicitudDetalle ?? _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);

                var solicitud = ViewBag.Solicitud as SolicitudAOCR;
                if (solicitud != null)
                {
                    NormalizarDatosOperadorSolicitud(solicitud);

                    if (!inspeccion.CodigoInspector.HasValue && solicitud.CodigoTecnico.HasValue)
                    {
                        inspeccion.CodigoInspector = solicitud.CodigoTecnico;
                    }

                    if (string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalCedula))
                    {
                        inspeccion.InspectorPrincipalCedula = solicitud.TecnicoResponsableCedula;
                    }

                    if (string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalNombre))
                    {
                        inspeccion.InspectorPrincipalNombre = solicitud.TecnicoResponsableNombre;
                    }

                    if (string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalTipo))
                    {
                        inspeccion.InspectorPrincipalTipo = solicitud.TecnicoResponsableTipo;
                    }

                    if (string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoCedula))
                    {
                        inspeccion.InspectorApoyoCedula = solicitud.InspectorApoyoCedula;
                    }

                    if (string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoNombre))
                    {
                        inspeccion.InspectorApoyoNombre = solicitud.InspectorApoyoNombre;
                    }

                    if (string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoTipo))
                    {
                        inspeccion.InspectorApoyoTipo = solicitud.InspectorApoyoTipo;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] Error cargando solicitud en Detalle. InspeccionId=" + codigoInspeccion + ", SolicitudId=" + inspeccion.CodigoSolicitud + ", Error=" + ex.Message);
                ViewBag.Solicitud = null;
            }

            AplicarPosicionesFirmaInformeTecnicoDetalle(
                inspeccion,
                ViewBag.Solicitud as SolicitudAOCR,
                ViewBag.InformeTecnico as InspeccionInformeTecnico);

            var informeDetalle = ViewBag.InformeTecnico as InspeccionInformeTecnico;
            if (!esApoyoLv && (EsRolInspector() || EsAdmin())
                && (informeDetalle == null || !informeDetalle.Finalizado || string.IsNullOrWhiteSpace(informeDetalle.RutaPdf)))
            {
                try
                {
                    var usuarioId = ObtenerCodigoUsuario();
                    var informeFirmable = AsegurarInformeTecnicoFirmable(inspeccion, informeDetalle, usuarioId);
                    if (informeFirmable != null)
                    {
                        ViewBag.InformeTecnico = informeFirmable;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning("[GestionInspeccion] No se pudo normalizar informe técnico para firma. InspeccionId="
                        + codigoInspeccion + ", Error=" + ex.Message);
                }
            }

            informeDetalle = ViewBag.InformeTecnico as InspeccionInformeTecnico;
            ViewBag.RutaInformeTecnicoDisponible = ResolverRutaRelativaInformeDisponible(
                informeDetalle != null ? informeDetalle.RutaDocumentoFirmado : null,
                RutaInformeGeneralCompatible(inspeccion),
                informeDetalle != null ? informeDetalle.RutaPdf : null);

            EnriquecerInspectoresInformeTecnico(inspeccion, ViewBag.Solicitud as SolicitudAOCR);
            ViewBag.InspectorAsignadoNombre = ResolverInspectorAsignadoNombre(inspeccion, ViewBag.Solicitud as SolicitudAOCR);

            solicitudDetalle = ViewBag.Solicitud as SolicitudAOCR;
            ViewBag.RevisionDocumentalInspectorConfirmada = InspectorTieneRevisionDocumentalConfirmada(inspeccion);
            ViewBag.MensajeBloqueoRevisionDocumentalInspector = _revisionDocumentalService.ObtenerMensajeInspeccionNoHabilitada(inspeccion, solicitudDetalle);
            ViewBag.PuedeFirmarNcInspector = EsRolInspectorSeleccionado()
                && !EsInspectorApoyoLv(inspeccion)
                && InformeHabilitadoParaFirmaNc(informeDetalle)
                && EstadoNcPermiteFirmaInspector(new NoConformidadDAO().ObtenerUltimaPorInforme(informeDetalle.CodigoInforme));

            try
            {
                if (_listaVerificacionService.EsRolAutorizadoLectura(ObtenerRolActual()))
                {
                    var solicitudLv = solicitudDetalle;
                    var estacionesSolicitud = new SolicitudEstacionDAO().ListarPorSolicitud(inspeccion.CodigoSolicitud)
                        .Where(e => !e.InspeccionId.HasValue || e.InspeccionId == codigoInspeccion).ToList();

                    ViewBag.EstacionesInspeccion = estacionesSolicitud;

                    // Resolver estación seleccionada (desde query string o la primera)
                    int? estacionId = null;
                    var qEstacion = Request?.QueryString["estacionId"];
                    if (!string.IsNullOrWhiteSpace(qEstacion) && int.TryParse(qEstacion, out var qEstId) && qEstId > 0)
                    {
                        estacionId = qEstId;
                    }
                    else if (estacionesSolicitud != null && estacionesSolicitud.Any())
                    {
                        estacionId = estacionesSolicitud.First().Id;
                    }
                    if (!string.IsNullOrWhiteSpace(qEstacion)
                        && (!int.TryParse(qEstacion, out var seleccion) || seleccion <= 0
                            || !estacionesSolicitud.Any(e => e.Id == seleccion)))
                        return new HttpStatusCodeResult(400, "La estación seleccionada no pertenece a esta inspección.");
                    ViewBag.EstacionSeleccionadaId = estacionId;
                    var estacionSeleccionada = estacionesSolicitud.FirstOrDefault(e => e.Id == estacionId);
                    ViewBag.PuedeOperarLvEstacion = !esApoyoLv && _listaVerificacionService.EsRolAutorizadoOperacion(ObtenerRolActual())
                        && (!(estacionSeleccionada?.InspectorId > 0)
                            || ObtenerIdsInspectorActual().Contains(estacionSeleccionada.InspectorId.Value));

                    // Calcular estado de la LV para cada estación
                    var estadosLvsPorEstacion = new Dictionary<int, string>();
                    if (estacionesSolicitud != null)
                    {
                        foreach (var est in estacionesSolicitud)
                        {
                            var lvEst = _listaVerificacionOperacionalEaeDAO.ObtenerUltimaPorInspeccion(codigoInspeccion, est.Id);
                            estadosLvsPorEstacion[est.Id] = lvEst != null
                                ? (lvEst.FirmadoTecnico ? CapaDatos.Constants.AocrEstadosListaVerificacion.Firmada : (lvEst.Finalizado ? CapaDatos.Constants.AocrEstadosListaVerificacion.Completa : CapaDatos.Constants.AocrEstadosListaVerificacion.Borrador))
                                : CapaDatos.Constants.AocrEstadosListaVerificacion.NoCreada;
                        }
                    }
                    ViewBag.EstadosLvsPorEstacion = estadosLvsPorEstacion;

                    var listaVerificacion = _listaVerificacionOperacionalEaeDAO.ObtenerUltimaPorInspeccion(codigoInspeccion, estacionId);
                    ViewBag.PuedeEditarLvEstacionComoApoyo = esApoyoLv
                        && EsEstacionDeLaDesignacionPrincipal(inspeccion, estacionSeleccionada)
                        && listaVerificacion?.Finalizado != true;
                    if (listaVerificacion == null && UsaFlujoListaVerificacionOperacionalEae(solicitudLv))
                    {
                        var estacionActual = estacionesSolicitud?.FirstOrDefault(e => e.Id == (estacionId ?? 0));
                        listaVerificacion = new ListaVerificacionOperacionalEae
                        {
                            CodigoInspeccion = codigoInspeccion,
                            SolicitudId = inspeccion.CodigoSolicitud,
                            EstacionId = estacionId,
                            EstacionCodigo = estacionActual?.EstacionCodigo ?? string.Empty,
                            EstacionNombre = estacionActual?.EstacionNombre ?? string.Empty,
                            EstadoLista = CapaDatos.Constants.AocrEstadosListaVerificacion.Borrador
                        };
                    }
                    HidratarListaVerificacionOperacionalEae(listaVerificacion, solicitudLv, inspeccion);
                    ViewBag.ListaVerificacionOperacionalEae = listaVerificacion;
                    ViewBag.UsaFlujoListaVerificacionOperacionalEae = UsaFlujoListaVerificacionOperacionalEae(solicitudLv);
                    ViewBag.RutaListaVerificacionOperacionalEaeDisponible = ResolverRutaRelativaInformeDisponible(
                        listaVerificacion != null ? listaVerificacion.RutaDocumentoFirmado : null,
                        listaVerificacion != null ? listaVerificacion.RutaPdf : null);
                }
                else
                {
                    ViewBag.ListaVerificacionOperacionalEae = null;
                    ViewBag.UsaFlujoListaVerificacionOperacionalEae = false;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] Error cargando lista verificacion operacional EAE en Detalle. InspeccionId=" + codigoInspeccion + ", Error=" + ex.Message);
                return new HttpStatusCodeResult(503, "No se pudo cargar la lista de verificación. Vuelva a intentar; sus respuestas guardadas se conservan.");
            }

            ViewBag.DireccionJefaturaPanelVm = ConstruirDireccionJefaturaPanelViewModel(
                inspeccion,
                ViewBag.InformeTecnico as InspeccionInformeTecnico);

            return View("~/Views/Inspeccion/Detalle.cshtml", inspeccion);
        }

        [HttpGet]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "ModalInformeTecnico", CodigoInspeccionParameter = "codigoInspeccion")]
        [AocrAuthorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE)]
        public ActionResult ModalInformeTecnico(int codigoInspeccion)
        {
            if (codigoInspeccion <= 0)
            {
                return DevolverResultadoModalInformeTecnico(400, "Código de inspección inválido para cargar el Informe Técnico.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(codigoInspeccion);
            if (inspeccion == null)
            {
                return DevolverResultadoModalInformeTecnico(404, "La inspección solicitada no existe.");
            }

            if (!PuedeGestionarInformeTecnicoModal(inspeccion))
            {
                return DevolverResultadoModalInformeTecnico(403, "No autorizado para abrir el Informe Técnico de esta inspección.");
            }

            if ((EsRolInspector() || EsAdmin()) && !InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                return DevolverResultadoModalInformeTecnico(403, ObtenerMensajeBloqueoRevisionDocumentalInspector());
            }

            string mensajeBloqueoDocumentalRt;
            if (!new AocrPostPagoWorkflowService().PuedeInspectorIniciarRevisionDocumental(codigoInspeccion, out mensajeBloqueoDocumentalRt))
            {
                return DevolverResultadoModalInformeTecnico(409, mensajeBloqueoDocumentalRt);
            }

            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            NormalizarDatosOperadorSolicitud(solicitud);

            ListaVerificacionOperacionalEae listaVerificacion;
            string mensajeLista;
            if (!ValidarPrecondicionInformeTecnico(inspeccion, solicitud, true, out listaVerificacion, out mensajeLista))
            {
                _logger.LogWarning("[GestionInspeccion] Apertura modal informe bloqueada. InspeccionId=" + codigoInspeccion + ", Mensaje=" + (mensajeLista ?? string.Empty));
                return DevolverResultadoModalInformeTecnico(409, mensajeLista);
            }

            IList<DocumentoInspeccion> documentosSolicitante;
            try
            {
                documentosSolicitante = _documentoDAO.ObtenerPorInspeccion(codigoInspeccion) ?? new List<DocumentoInspeccion>();
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] Error cargando documentos para modal informe. InspeccionId=" + codigoInspeccion + ", Error=" + ex.Message);
                documentosSolicitante = new List<DocumentoInspeccion>();
            }
            var informe = ObtenerInformeEstacionActual(codigoInspeccion);
            var estacionId = informe != null ? informe.EstacionId
                : listaVerificacion?.EstacionId ?? ResolverEstacionInforme(codigoInspeccion);
            var estacion = ObtenerEstacionInforme(inspeccion, estacionId);
            var listaDeLaEstacion = listaVerificacion?.EstacionId == estacionId ? listaVerificacion : null;
            var estacionVisible = FirstNonEmpty(estacion?.EstacionCodigo, listaDeLaEstacion?.EstacionCodigo,
                estacion?.EstacionNombre, listaDeLaEstacion?.EstacionNombre, inspeccion.Lugar);

            if (informe == null && PuedeEditarInformeTecnicoModal(inspeccion))
            {
                var usuarioId = ObtenerCodigoUsuario();
                informe = _informeDAO.GuardarBorrador(new InspeccionInformeTecnico
                {
                    CodigoInspeccion = codigoInspeccion,
                    EstacionId = estacionId,
                    EstacionesInspeccionManual = estacionVisible,
                    Titulo = "INFORME TÉCNICO AOCR",
                    EstadoInforme = "BORRADOR_INFORME"
                }, usuarioId);

                _logger.LogInfo("[GestionInspeccion] Borrador inicial de informe técnico creado al abrir modal. InspeccionId="
                    + codigoInspeccion
                    + ", InformeId=" + (informe != null ? informe.CodigoInforme : 0)
                    + ", UsuarioId=" + usuarioId);
            }

            EnriquecerInspectoresInformeTecnico(inspeccion, solicitud);

            var ncDao = new CapaDatos.DAOs.NoConformidadDAO();
            var ultimaNc = informe != null ? ncDao.ObtenerUltimaPorInforme(informe.CodigoInforme) : null;
            if (ultimaNc != null && ultimaNc.Estado == "CERRADA" && informe != null && informe.Resultado == "INSATISFACTORIO")
            {
                ViewBag.EsReevaluacion = true;
                ViewBag.MensajeReevaluacion = "La No Conformidad anterior ha sido subsanada y cerrada. Está a punto de generar una nueva versión (Reevaluación) del Informe Técnico. Por favor, modifique el resultado y la información que considere necesaria.";
            }

            var vm = ConstruirInformeTecnicoModalViewModel(inspeccion, solicitud, informe, listaVerificacion, documentosSolicitante);
            vm.Estacion = estacionVisible;
            _logger.LogInfo("[GestionInspeccion] ModalInformeTecnico cargado. InspeccionId=" + codigoInspeccion
                + ", InformeId=" + (vm.CodigoInformeTecnico.HasValue ? vm.CodigoInformeTecnico.Value.ToString() : "0")
                + ", EstadoInforme=" + (vm.EstadoInformeTecnico ?? string.Empty)
                + ", EstadoLv=" + (vm.EstadoListaVerificacion ?? string.Empty));

            return PartialView("~/Views/InformeTecnico/_ModalInformeTecnico.cshtml", vm);
        }

        [Authorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE)]
        public ActionResult VerHallazgo(int id)
        {
            if (id <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            var hallazgo = _hallazgoBL.ObtenerPorId(id);
            if (hallazgo == null)
            {
                return HttpNotFound("Hallazgo no encontrado.");
            }

            return RedirectToAction("Detalle", new { id = hallazgo.CodigoInspeccion });
        }

        [HttpGet]
        [Authorize(Roles = ROLES_FIRMA_DIRDAC)]
        public ActionResult PendientesFirmaDirdac()
        {
            return RedirectToAction("PendientesDireccion");
        }

        [HttpGet]
        [AocrAuthorize(Roles = ROLES_ACCESO_DECISION_INSTITUCIONAL_FINAL)]
        public ActionResult PendientesDireccion()
        {
            if (!EsRolDireccionOJefatura())
            {
                RegistrarIntentoNoAutorizadoDireccionSinContexto("PendientesDireccion");
                return new HttpStatusCodeResult(403, "No tiene permisos para revisar los informes técnicos institucionales.");
            }

            try
            {
                _logger.LogInfo("[INFTEC_DIR][BANDEJA_IN] Usuario=" + ObtenerUsuarioActual() + "; Rol=" + ObtenerRolActual() + ";");

                var pendientes = (_informeDAO.ListarPendientesRevisionInformeDirdac() ?? new List<InspeccionInformeTecnico>())
                    .Where(InformeTecnicoEstadosInstitucionales.EstaPendienteRevision)
                    .Select(informe =>
                    {
                        var inspeccion = _inspeccionDAO.ObtenerPorId(informe.CodigoInspeccion);
                        var solicitud = inspeccion != null ? _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud) : null;
                        return new
                        {
                            Inspeccion = inspeccion,
                            Solicitud = solicitud,
                            Informe = informe
                        };
                    })
                    .Where(x => x.Inspeccion != null)
                    .OrderByDescending(x => x.Informe.FechaEnvioDirdac ?? x.Informe.FechaFirma1 ?? x.Informe.FechaFinalizacion ?? x.Informe.UpdatedAt ?? DateTime.MinValue)
                    .Select(x => ConstruirPendienteRevisionDireccionItem(x.Inspeccion, x.Solicitud, x.Informe))
                    .ToList();

                _logger.LogInfo("[INFTEC_DIR][BANDEJA_OUT] Total=" + pendientes.Count
                    + "; Usuario=" + ObtenerUsuarioActual()
                    + "; Rol=" + ObtenerRolActual() + ";");

                foreach (var item in pendientes.Where(p => p != null))
                {
                    _logger.LogInfo("[INFTEC_DIR][BANDEJA_ROW] InformeId=" + item.CodigoInforme
                        + "; SolicitudId=" + item.CodigoSolicitud
                        + "; InspeccionId=" + item.CodigoInspeccion
                        + "; Estado=" + (item.EstadoInforme ?? string.Empty)
                        + "; UrlRevision=" + (item.UrlRevision ?? string.Empty)
                        + ";");
                }

                return View("~/Views/InformeTecnico/PendientesDireccion.cshtml", pendientes);
            }
            catch (Exception ex)
            {
                _logger.LogError("[GestionInspeccion] Error cargando pendientes DIRDAC: " + ex);
                TempData["Error"] = "No se pudo cargar el listado de documentos pendientes de revision Direccion/Jefatura.";
                return RedirectToAction("Index");
            }
        }

        [HttpGet]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "RevisionDireccion", CodigoInformeParameter = "codigoInforme")]
        [AocrAuthorize(Roles = ROLES_ACCESO_DECISION_INSTITUCIONAL_FINAL)]
        public ActionResult RevisionDireccion(int codigoInforme)
        {
            _logger.LogInfo("[INFTEC_DIR][AUTH_IN] InformeId=" + codigoInforme + "; Usuario=" + ObtenerUsuarioActual() + "; Rol=" + ObtenerRolActual() + ";");
            if (codigoInforme <= 0)
            {
                return new HttpStatusCodeResult(400, "Código de informe inválido.");
            }

            var informe = _informeDAO.ObtenerPorId(codigoInforme);
            if (informe == null)
            {
                return HttpNotFound("Informe técnico no encontrado.");
            }

            var estadoInformeRevision = InformeTecnicoEstadosInstitucionales.NormalizarToken(informe.EstadoInforme);
            var puedeRevisarDireccion = InformeTecnicoEstadosInstitucionales.PuedeRevisarDireccion(informe.EstadoInforme)
                && informe.FirmadoInspector
                && !informe.FirmadoDirdac;
            _logger.LogInfo("[INFTEC_DIR][AUTH_ESTADO] InformeId=" + codigoInforme
                + "; Estado=" + estadoInformeRevision
                + "; PuedeRevisar=" + puedeRevisarDireccion
                + "; FirmadoInspector=" + informe.FirmadoInspector
                + "; FirmadoDireccion=" + informe.FirmadoDirdac
                + ";");

            var inspeccion = _inspeccionDAO.ObtenerPorId(informe.CodigoInspeccion);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada para el informe técnico.");
            }

            if (!EsRolDireccionOJefatura())
            {
                RegistrarIntentoNoAutorizadoDecisionFinal(inspeccion, informe, "RevisionDireccion");
                return new HttpStatusCodeResult(403, "No tiene permisos para revisar el Informe Técnico institucional.");
            }

            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            NormalizarDatosOperadorSolicitud(solicitud);

            var historial = _historialDAO.ObtenerPorInspeccion(inspeccion.CodigoInspeccion) ?? new List<InspeccionHistorialEstado>();
            var vm = ConstruirRevisionInformeTecnicoDireccionViewModel(inspeccion, solicitud, informe, historial);

            RegistrarAperturaRevisionInstitucionalSiCorresponde(inspeccion, informe, historial);

            _logger.LogInfo("[INFTEC_DIR][REVISION_OPEN_OK] InformeId=" + codigoInforme
                + "; SolicitudId=" + inspeccion.CodigoSolicitud
                + "; InspeccionId=" + inspeccion.CodigoInspeccion
                + "; Estado=" + estadoInformeRevision
                + ";");

            return View("~/Views/InformeTecnico/RevisionDireccion.cshtml", vm);
        }

        [HttpGet]
        [Authorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE + "," + ROL_DIRDAC)]
        public ActionResult PreviewFirmaInformeTecnico(int id)
        {
            if (id <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            if (!PuedeAccederInspeccion(inspeccion)
                && !User.IsInRole(ROL_DIRECCION)
                && !User.IsInRole(ROL_DIRECCION_JEFATURA_TECNICA)
                && !User.IsInRole(ROL_DIRECTOR)
                && !User.IsInRole(ROL_DIRDAC)
                && !EsAdmin())
            {
                return new HttpStatusCodeResult(403, "No autorizado para visualizar la firma del informe técnico.");
            }

            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            NormalizarDatosOperadorSolicitud(solicitud);
            EnriquecerInspectoresInformeTecnico(inspeccion, solicitud);
            var informe = ObtenerInformeEstacionActual(id);
            var vm = new InformeTecnicoPdfViewModel
            {
                EstacionCodigo = ObtenerCodigoEstacionInforme(inspeccion, informe),
                Inspeccion = inspeccion,
                Solicitud = solicitud,
                Informe = informe
            };

            return View("~/Views/Inspeccion/InformeTecnicoFirmaPreview.cshtml", vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = ROLES_FIRMA_DIRDAC + "," + ROL_INSPECTOR)]
        public JsonResult GuardarPosicionFirmaInformeTecnico(int id, string rolFirmaVisual, int numeroPaginaFirma, string posicionFirmaX, string posicionFirmaY, string anchoFirma, string altoFirma)
        {
            try
            {
                if (id <= 0)
                {
                    Response.StatusCode = 400;
                    return Json(new { ok = false, mensaje = "Inspección inválida para guardar la posición de firma." });
                }

                var inspeccion = _inspeccionDAO.ObtenerPorId(id);
                if (inspeccion == null)
                {
                    Response.StatusCode = 404;
                    return Json(new { ok = false, mensaje = "Inspección no encontrada." });
                }

                if (!PuedeFirmarInformePorRol(inspeccion, rolFirmaVisual))
                {
                    Response.StatusCode = 403;
                    return Json(new { ok = false, mensaje = "No autorizado para configurar la posición de esta firma." });
                }

                if (User.IsInRole(ROL_INSPECTOR) && !InspectorTieneRevisionDocumentalConfirmada(inspeccion))
                {
                    Response.StatusCode = 403;
                    return Json(new { ok = false, mensaje = ObtenerMensajeBloqueoRevisionDocumentalInspector() });
                }

                var posicion = ConstruirPosicionFirmaVisualDesdeValores(numeroPaginaFirma, posicionFirmaX, posicionFirmaY, anchoFirma, altoFirma);
                if (posicion == null || !posicion.EsValida)
                {
                    Response.StatusCode = 400;
                    return Json(new { ok = false, mensaje = "Las coordenadas de firma del informe técnico son inválidas." });
                }

                GuardarPosicionFirmaInformeTecnico(inspeccion, rolFirmaVisual, posicion);
                return Json(new { ok = true, mensaje = "La posición de firma del informe técnico fue guardada correctamente." });
            }
            catch (Exception ex)
            {
                _logger.LogError("[GestionInspeccion] Error guardando posición de firma informe técnico. InspeccionId=" + id + ", Rol=" + (rolFirmaVisual ?? string.Empty) + ", Error=" + ex);
                Response.StatusCode = 500;
                return Json(new { ok = false, mensaje = "Ocurrió un error interno al guardar la posición de firma." });
            }
        }

        // ============================================================
        // ✅ CREAR (GET)
        // ============================================================
        [Authorize(Roles = ROL_COORD + "," + ROL_COORD_GRUPO + "," + ROL_ADMIN)]
        public ActionResult Crear(int codigoSolicitud)
        {
            if (codigoSolicitud <= 0) return new HttpStatusCodeResult(400, "Código de solicitud inválido.");

            var modelo = new Inspeccion { CodigoSolicitud = codigoSolicitud };
            return View("~/Views/Inspeccion/Crear.cshtml", modelo);
        }

        // ============================================================
        // ✅ CREAR (POST)
        // ============================================================
        [HttpPost]
        [Authorize(Roles = ROL_COORD + "," + ROL_COORD_GRUPO + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult Crear(Inspeccion model, string tipoInspector = "OPS")
        {
            if (model == null) return new HttpStatusCodeResult(400, "Modelo inválido.");

            if (!ModelState.IsValid)
                return View("~/Views/Inspeccion/Crear.cshtml", model);

            string mensajeInspector;
            if (!ResolverInspectoresAs400(model, tipoInspector, out mensajeInspector))
            {
                ViewBag.Error = mensajeInspector;
                return View("~/Views/Inspeccion/Crear.cshtml", model);
            }

            var codigoUsuario = ObtenerCodigoUsuario();
            if (codigoUsuario <= 0)
            {
                ViewBag.Error = "No se pudo identificar el usuario en sesión.";
                return View("~/Views/Inspeccion/Crear.cshtml", model);
            }

            // ✅ Crear ahora devuelve int (id)
            int newId = _inspeccionBL.Crear(model, codigoUsuario);
            bool ok = newId > 0;

            if (ok)
                return RedirectToAction("Detalle", new { id = newId });

            ViewBag.Error = "No se pudo crear la inspección.";
            return View("~/Views/Inspeccion/Crear.cshtml", model);
        }

        // ============================================================
        // ✅ EDITAR (GET)
        // ============================================================
        [Authorize(Roles = ROL_COORD + "," + ROL_COORD_GRUPO + "," + ROL_ADMIN)]
        public ActionResult Editar(int id)
        {
            if (id <= 0) return new HttpStatusCodeResult(400, "ID inválido.");

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");

            CargarNumerosVisiblesInspeccion(inspeccion);

            return View("~/Views/Inspeccion/Editar.cshtml", inspeccion);
        }

        // ============================================================
        // ✅ EDITAR (POST)
        // ============================================================
        [HttpPost]
        [Authorize(Roles = ROL_COORD + "," + ROL_COORD_GRUPO + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult Editar(Inspeccion model, string tipoInspector = "TODOS")
        {
            if (model == null) return new HttpStatusCodeResult(400, "Modelo inválido.");

            if (!ModelState.IsValid)
            {
                CargarNumerosVisiblesInspeccion(model);
                return View("~/Views/Inspeccion/Editar.cshtml", model);
            }

            string mensajeInspector;
            if (!ResolverInspectoresAs400(model, tipoInspector, out mensajeInspector))
            {
                CargarNumerosVisiblesInspeccion(model);
                ViewBag.Error = mensajeInspector;
                return View("~/Views/Inspeccion/Editar.cshtml", model);
            }

            int usuarioId = ObtenerCodigoUsuario();
            model.UpdatedAt = DateTime.Now;
            model.UpdatedBy = usuarioId;

            // ✅ Ahora requiere updatedBy
            bool ok = _inspeccionBL.Actualizar(model, usuarioId);

            TempData[ok ? "Success" : "Error"] = ok
                ? "Inspección actualizada correctamente."
                : "No se pudo actualizar la inspección.";

            return RedirectToAction("Detalle", new { id = model.CodigoInspeccion });
        }

        // ============================================================
        // ✅ CAMBIAR ESTADO
        // ============================================================
        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "CambiarEstado", CodigoInspeccionParameter = "id")]
        [Authorize(Roles = ROLES_GESTION_INSPECCION)]
        [ValidateAntiForgeryToken]
        public ActionResult CambiarEstado(int id, string estado, string returnUrl = null)
        {
            if (id <= 0) return new HttpStatusCodeResult(400, "ID inválido.");

            _logger.LogInfo("[GestionInspeccion] Inicio CambiarEstado. InspeccionId=" + id + ", EstadoSolicitado=" + (estado ?? "") + ", Usuario=" + ObtenerUsuarioActual() + ", Rol=" + ObtenerRolActual());

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                TempData["Error"] = "Inspección no encontrada.";
                return RedirectToAction("Index");
            }

            if (!PuedeAccederInspeccion(inspeccion))
            {
                _logger.LogWarning("[GestionInspeccion] PuedeGestionar=False, Motivo=Sin acceso a inspeccion. InspeccionId=" + id + ", Usuario=" + ObtenerUsuarioActual());
                TempData["Error"] = "No tiene permisos para gestionar esta inspección.";
                return RedirigirTrasCambioEstado(id, returnUrl);
            }

            if (string.IsNullOrWhiteSpace(estado))
            {
                _logger.LogWarning("[GestionInspeccion] PuedeGestionar=False, Motivo=Estado destino vacio.");
                TempData["Error"] = "Debe seleccionar un estado.";
                return RedirigirTrasCambioEstado(id, returnUrl);
            }

            var estadoActual = EstadosInspeccion.NormalizarEstado(inspeccion.Estado);
            var estadoDestino = EstadosInspeccion.NormalizarEstado(estado);

            if (!EstadosInspeccion.EsTransicionValida(estadoActual, estadoDestino))
            {
                _logger.LogWarning("[GestionInspeccion] PuedeGestionar=False, Motivo=Transicion no permitida. EstadoActual=" + estadoActual + ", EstadoDestino=" + estadoDestino + ", InspeccionId=" + id);
                TempData["Error"] = "Transición no permitida: " + estadoActual + " -> " + estadoDestino;
                return RedirigirTrasCambioEstado(id, returnUrl);
            }

            if (EstadosInspeccion.EsEstadoBloqueInspector(estadoDestino) && !InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                return RedirigirTrasCambioEstado(id, returnUrl);
            }

            if (!UsuarioActualPuedeCambiarEstadoInspeccion(estadoActual, estadoDestino))
            {
                _logger.LogWarning("[GestionInspeccion] PuedeGestionar=False, Motivo=Rol sin permisos para estado destino. EstadoDestino=" + estadoDestino + ", Rol=" + ObtenerRolActual());
                TempData["Error"] = "No tiene permisos para cambiar a ese estado.";
                return RedirigirTrasCambioEstado(id, returnUrl);
            }

            try
            {
                int codigoUsuario = ObtenerCodigoUsuario();
                string bloqueBpmn = EstadosInspeccion.EsEstadoBloqueInspector(estadoDestino)
                    ? "OPERACION_INSPECTOR"
                    : "COORDINACION_Y_JEFATURA";

                SolicitudAOCR solicitudAocr = null;
                if (string.Equals(estadoDestino, EstadosInspeccion.EN_INSPECCION, StringComparison.OrdinalIgnoreCase))
                {
                    string mensajeValidacion;
                    string claveTempData;
                    if (!PuedeIniciarInspeccionAocr(inspeccion, out solicitudAocr, out mensajeValidacion, out claveTempData))
                    {
                        TempData[claveTempData] = mensajeValidacion;
                        return RedirigirTrasCambioEstado(id, returnUrl);
                    }
                }

                var opcionesTx = new TransactionOptions
                {
                    IsolationLevel = IsolationLevel.ReadCommitted,
                    Timeout = TransactionManager.MaximumTimeout
                };

                bool ok;
                using (var scope = new TransactionScope(TransactionScopeOption.Required, opcionesTx))
                {
                    ok = _inspeccionBL.CambiarEstado(
                        id,
                        estadoDestino,
                        codigoUsuario,
                        "Cambio de estado BPMN desde bloque " + bloqueBpmn + ".",
                        ObtenerUsuarioActual(),
                        bloqueBpmn);

                    if (ok && string.Equals(estadoDestino, EstadosInspeccion.EN_INSPECCION, StringComparison.OrdinalIgnoreCase))
                    {
                        string mensajeCambioSolicitud;
                        if (!SincronizarSolicitudAocrAlIniciarInspeccion(solicitudAocr, codigoUsuario, out mensajeCambioSolicitud))
                        {
                            throw new ApplicationException(string.IsNullOrWhiteSpace(mensajeCambioSolicitud)
                                ? "No se pudo sincronizar la solicitud AOCR al iniciar la inspección."
                                : mensajeCambioSolicitud);
                        }
                    }

                    if (ok)
                    {
                        scope.Complete();
                    }
                }

                string estadoPersistido = "N/A";
                if (ok)
                {
                    var inspeccionActualizada = _inspeccionDAO.ObtenerPorId(id);
                    if (inspeccionActualizada != null)
                    {
                        estadoPersistido = EstadosInspeccion.NormalizarEstado(inspeccionActualizada.Estado);
                    }

                    if (!string.Equals(estadoPersistido, estadoDestino, StringComparison.OrdinalIgnoreCase))
                    {
                        _logger.LogWarning("[GestionInspeccion] DesalineacionEstadoDetectada. InspeccionId=" + id + ", EstadoSolicitado=" + estadoDestino + ", EstadoPersistido=" + estadoPersistido + ", Usuario=" + ObtenerUsuarioActual());
                    }
                }

                _logger.LogInfo("[GestionInspeccion] PuedeGestionar=" + ok + ", InspeccionId=" + id + ", EstadoDestino=" + estadoDestino + ", EstadoPersistido=" + estadoPersistido + ", Usuario=" + ObtenerUsuarioActual());

                if (ok && string.Equals(estadoDestino, EstadosInspeccion.EN_INSPECCION, StringComparison.OrdinalIgnoreCase))
                {
                    TempData["Success"] = "Inspección iniciada correctamente. La solicitud AOCR quedó sincronizada y el flujo debe continuar desde este módulo.";
                }
                else
                {
                    TempData[ok ? "Success" : "Error"] = ok
                        ? "Estado actualizado correctamente."
                        : "No se pudo actualizar el estado.";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError("[GestionInspeccion] Error en CambiarEstado: " + ex);
                TempData["Error"] = ex.Message;
            }

            return RedirigirTrasCambioEstado(id, returnUrl);
        }

        // ============================================================
        // ✅✅✅ VER INFORME (ÚNICO) - SEGURO
        // ============================================================
        [HttpGet]
        [Authorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE + ",DIRCAV,DCAV,DIRDAC,COORDINADOR")]
        public ActionResult VerInforme(int id, bool soloFirmado = false)
        {
            return ServirInformePdf(id, false, soloFirmado);
        }

        [HttpGet]
        [Authorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE + ",DIRCAV,DCAV,DIRDAC,COORDINADOR")]
        public ActionResult DescargarInforme(int id)
        {
            return ServirInformePdf(id, true);
        }

        [HttpGet]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "Ver")]
        public ActionResult VistaPreviaNcPdf(int id)
        {
            if (id <= 0) return new HttpStatusCodeResult(400, "ID inválido.");

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");

            if (!PuedeAccederInspeccion(inspeccion))
                return new HttpStatusCodeResult(403, "No autorizado para ver la inspección.");

            var informe = ObtenerInformeEstacionActual(id);
            if (informe == null) return HttpNotFound("Informe técnico no encontrado.");
            var nc = new NoConformidadDAO().ObtenerUltimaPorInforme(informe.CodigoInforme);

            if (nc == null)
            {
                // Generar una NC mock para la vista previa
                nc = new CapaModelo.NoConformidad
                {
                    CodigoInspeccion = id,
                    Resumen = "Vista previa de No Conformidad",
                    Detalle = informe?.NoConformidades ?? "No existen detalles registrados."
                };
            }

            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            var bytes = GenerarPdfNoConformidad(inspeccion, solicitud, nc, informe, true);

            Response.Headers.Add("Content-Disposition", "inline; filename=VistaPreviaNC.pdf");
            return File(bytes, "application/pdf");
        }

        [HttpGet]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "RevisionDireccion", CodigoInformeParameter = "codigoInforme")]
        [AocrAuthorize(Roles = ROLES_ACCESO_DECISION_INSTITUCIONAL_FINAL)]
        public ActionResult VerInformeFirmadoInspectorDireccion(int codigoInforme)
        {
            return ServirInformeFirmadoInspectorDireccion(codigoInforme, false);
        }

        [HttpGet]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "RevisionDireccion", CodigoInformeParameter = "codigoInforme")]
        [AocrAuthorize(Roles = ROLES_ACCESO_DECISION_INSTITUCIONAL_FINAL)]
        public ActionResult DescargarInformeFirmadoInspectorDireccion(int codigoInforme)
        {
            return ServirInformeFirmadoInspectorDireccion(codigoInforme, true);
        }

        [HttpGet]
        [Authorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE + ",DIRCAV,DCAV,DIRDAC,COORDINADOR")]
        public ActionResult VerListaVerificacionOperacionalEae(int id, int? estacionId = null)
        {
            return ServirListaVerificacionOperacionalEaePdf(id, false, estacionId);
        }

        [HttpGet]
        [Authorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE + ",DIRCAV,DCAV,DIRDAC,COORDINADOR")]
        public ActionResult DescargarListaVerificacionOperacionalEae(int id, int? estacionId = null)
        {
            return ServirListaVerificacionOperacionalEaePdf(id, true, estacionId);
        }

        [HttpGet]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "VerAdjuntoInformeTecnico", CodigoInspeccionParameter = "id")]
        [Authorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE)]
        public ActionResult VerAdjuntoInformeTecnico(int id, string archivo)
        {
            return ServirAdjuntoInformeTecnico(id, archivo, false);
        }

        [HttpGet]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "DescargarAdjuntoInformeTecnico", CodigoInspeccionParameter = "id")]
        [Authorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE)]
        public ActionResult DescargarAdjuntoInformeTecnico(int id, string archivo)
        {
            return ServirAdjuntoInformeTecnico(id, archivo, true);
        }

        [HttpGet]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "VerLvEaeOficial", CodigoInspeccionParameter = "codigoInspeccion")]
        [Authorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE)]
        public ActionResult VerLvEaeOficial(int codigoInspeccion, int? estacionId = null)
        {
            return GenerarResultadoPdfListaVerificacionOperacionalEaeOficial(codigoInspeccion, false, estacionId);
        }

        [HttpGet]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "DescargarLvEaeOficial", CodigoInspeccionParameter = "codigoInspeccion")]
        [Authorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE)]
        public ActionResult DescargarLvEaeOficial(int codigoInspeccion, int? estacionId = null)
        {
            return GenerarResultadoPdfListaVerificacionOperacionalEaeOficial(codigoInspeccion, true, estacionId);
        }

        private ActionResult ServirInformePdf(int id, bool descargar, bool soloFirmado = false)
        {
            if (id <= 0) return new HttpStatusCodeResult(400, "ID inválido.");

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
                return HttpNotFound("Inspección no encontrada.");

            if (!PuedeAccederInspeccion(inspeccion) && !PuedeConsultarDocumentosTecnicosInstitucionales())
                return new HttpStatusCodeResult(403, "No autorizado para ver el informe.");

            if ((EsRolInspector() || EsAdmin()) && !InspectorTieneRevisionDocumentalConfirmada(inspeccion))
                return new HttpStatusCodeResult(403, ObtenerMensajeBloqueoRevisionDocumentalInspector());

            var informeTecnico = ObtenerInformeEstacionActual(id);
            if ((soloFirmado || PuedeConsultarDocumentosTecnicosInstitucionales()) && (informeTecnico == null || !informeTecnico.FirmadoInspector))
                return new HttpStatusCodeResult(403, "El informe debe estar firmado por el Inspector para su consulta institucional.");
            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            NormalizarDatosOperadorSolicitud(solicitud);
            var rutasCandidatas = new[]
            {
                informeTecnico != null ? informeTecnico.RutaDocumentoFirmado : null,
                soloFirmado ? null : RutaInformeGeneralCompatible(inspeccion),
                !soloFirmado && informeTecnico != null ? informeTecnico.RutaPdf : null
            }
            .Where(ruta => !string.IsNullOrWhiteSpace(ruta))
            .Select(NormalizarRutaRelativaInforme)
            .Where(ruta => !string.IsNullOrWhiteSpace(ruta))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

            if (rutasCandidatas.Count == 0)
            {
                _logger.LogWarning("[GestionInspeccion] VerInforme sin ruta. InspeccionId=" + id);
                return HttpNotFound("La inspección aún no tiene informe cargado.");
            }

            var baseDir = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_INFORMES);
            string rutaRelativa = null;
            string fullPath = null;
            var rutasFueraBase = new List<string>();

            foreach (var rutaCandidata in rutasCandidatas)
            {
                var fullPathCandidata = ResolverRutaAbsolutaInforme(rutaCandidata);
                if (!EsRutaDentroDeBase(fullPathCandidata, baseDir))
                {
                    rutasFueraBase.Add(rutaCandidata);
                    continue;
                }

                if (System.IO.File.Exists(fullPathCandidata))
                {
                    rutaRelativa = rutaCandidata;
                    fullPath = fullPathCandidata;
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(fullPath))
            {
                if (rutasFueraBase.Count > 0)
                {
                    _logger.LogWarning("[GestionInspeccion] VerInforme rutas fuera de base. InspeccionId=" + id + ", Rutas=" + string.Join(" | ", rutasFueraBase));
                }

                _logger.LogWarning("[GestionInspeccion] VerInforme archivo inexistente. InspeccionId=" + id + ", RutasIntentadas=" + string.Join(" | ", rutasCandidatas));
                Response.TrySkipIisCustomErrors = true;
                return new HttpStatusCodeResult(404, "El archivo del informe firmado ya no existe en el servidor.");
            }

            if (!string.Equals(rutaRelativa, rutasCandidatas[0], StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInfo("[GestionInspeccion] VerInforme resolvio ruta alternativa. InspeccionId=" + id + ", RutaUsada=" + rutaRelativa + ", RutaPreferida=" + rutasCandidatas[0]);
            }

            var fileInfo = new FileInfo(fullPath);
            if (!fileInfo.Exists || fileInfo.Length <= 0)
            {
                _logger.LogWarning("[INFORME_TECNICO][PDF_FINAL] Archivo final invalido. InspeccionId=" + id
                    + ", RutaRelativa=" + (rutaRelativa ?? string.Empty)
                    + ", RutaFisica=" + (fullPath ?? string.Empty)
                    + ", Existe=" + fileInfo.Exists
                    + ", Tamanio=" + (fileInfo.Exists ? fileInfo.Length : 0));
                Response.TrySkipIisCustomErrors = true;
                return new HttpStatusCodeResult(404, "El archivo del informe tecnico esta vacio o no se encuentra disponible. Regenerelo antes de visualizarlo.");
            }

            _logger.LogInfo("[INFORME_TECNICO][PDF_FINAL] Sirviendo PDF final. InspeccionId=" + id
                + ", InformeTecnicoId=" + (informeTecnico != null ? informeTecnico.CodigoInforme.ToString() : "0")
                + ", EstadoInforme=" + (informeTecnico != null ? (informeTecnico.EstadoInforme ?? string.Empty) : string.Empty)
                + ", RutaRelativa=" + (rutaRelativa ?? string.Empty)
                + ", RutaFisica=" + (fullPath ?? string.Empty)
                + ", Tamanio=" + fileInfo.Length
                + ", Descargar=" + descargar);

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            PdfFileNameHelper.AplicarContentDispositionPdf(Response, descargar, ConstruirNombrePdfInformeTecnico(inspeccion, solicitud, informeTecnico));

            return ServirArchivoInstitucionalSeguro(informeTecnico != null ? informeTecnico.CodigoInforme : id,
                inspeccion.CodigoSolicitud, fullPath, ConstruirNombrePdfInformeTecnico(inspeccion, solicitud, informeTecnico),
                descargar, baseDir);
        }

        private ActionResult ServirInformeFirmadoInspectorDireccion(int codigoInforme, bool descargar)
        {
            _logger.LogInfo("[INFORME_TECNICO][REV_DIR_PDF_REQUEST] InformeTecnicoId=" + codigoInforme
                + ", Descargar=" + descargar
                + ", Usuario=" + ObtenerUsuarioActual()
                + ", Rol=" + ObtenerRolActual()
                + ", IP=" + ObtenerIpCliente());

            if (codigoInforme <= 0)
            {
                Response.TrySkipIisCustomErrors = true;
                return new HttpStatusCodeResult(400, "Codigo de informe invalido.");
            }

            var informe = _informeDAO.ObtenerPorId(codigoInforme);
            if (informe == null)
            {
                _logger.LogWarning("[INFORME_TECNICO][REV_DIR_PDF_404] Informe no encontrado. InformeTecnicoId=" + codigoInforme);
                Response.TrySkipIisCustomErrors = true;
                return HttpNotFound("Informe tecnico no encontrado.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(informe.CodigoInspeccion);
            if (inspeccion == null)
            {
                _logger.LogWarning("[INFORME_TECNICO][REV_DIR_PDF_404] Inspeccion no encontrada. InformeTecnicoId=" + codigoInforme
                    + ", InspeccionId=" + informe.CodigoInspeccion);
                Response.TrySkipIisCustomErrors = true;
                return HttpNotFound("Inspeccion no encontrada para el informe tecnico.");
            }

            var respuestaPermiso = ValidarPermisoDecisionInstitucionalFinal(inspeccion, informe, "VerInformeFirmadoInspectorDireccion");
            if (respuestaPermiso != null)
            {
                return respuestaPermiso;
            }

            _logger.LogInfo("[INFORME_TECNICO][REV_DIR_PDF_DB] InformeTecnicoId=" + informe.CodigoInforme
                + ", InspeccionId=" + informe.CodigoInspeccion
                + ", Version=" + informe.Version
                + ", EstadoInforme=" + (informe.EstadoInforme ?? string.Empty)
                + ", FirmadoInspector=" + informe.FirmadoInspector
                + ", FirmadoDirdac=" + informe.FirmadoDirdac
                + ", RutaPdf=" + (informe.RutaPdf ?? string.Empty)
                + ", RutaDocumentoFirmado=" + (informe.RutaDocumentoFirmado ?? string.Empty));

            var disponibilidad = ObtenerDisponibilidadPdfFirmadoInspectorDireccion(informe);
            _logger.LogInfo("[INFORME_TECNICO][REV_DIR_PDF_RESOLVE] InformeTecnicoId=" + informe.CodigoInforme
                + ", Disponible=" + disponibilidad.Disponible
                + ", RutaRelativa=" + (disponibilidad.RutaRelativa ?? string.Empty)
                + ", RutaFisica=" + (disponibilidad.RutaFisica ?? string.Empty)
                + ", Mensaje=" + (disponibilidad.Mensaje ?? string.Empty));

            if (!disponibilidad.Disponible)
            {
                _logger.LogWarning("[INFORME_TECNICO][REV_DIR_PDF_404] InformeTecnicoId=" + informe.CodigoInforme
                    + ", InspeccionId=" + informe.CodigoInspeccion
                    + ", Motivo=" + (disponibilidad.Mensaje ?? string.Empty)
                    + ", RutaDocumentoFirmado=" + (informe.RutaDocumentoFirmado ?? string.Empty));
                Response.TrySkipIisCustomErrors = true;
                return new HttpStatusCodeResult(404, string.IsNullOrWhiteSpace(disponibilidad.Mensaje)
                    ? "El archivo del informe firmado ya no existe en el servidor."
                    : disponibilidad.Mensaje);
            }

            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            NormalizarDatosOperadorSolicitud(solicitud);
            var fileInfo = new FileInfo(disponibilidad.RutaFisica);

            _logger.LogInfo("[INFORME_TECNICO][REV_DIR_PDF_OK] InformeTecnicoId=" + informe.CodigoInforme
                + ", InspeccionId=" + informe.CodigoInspeccion
                + ", RutaRelativa=" + disponibilidad.RutaRelativa
                + ", RutaFisica=" + disponibilidad.RutaFisica
                + ", Tamanio=" + fileInfo.Length
                + ", Descargar=" + descargar);

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            PdfFileNameHelper.AplicarContentDispositionPdf(Response, descargar, ConstruirNombrePdfInformeTecnico(inspeccion, solicitud, informe));
            return ServirArchivoInstitucionalSeguro(informe.CodigoInforme, inspeccion.CodigoSolicitud,
                disponibilidad.RutaFisica, ConstruirNombrePdfInformeTecnico(inspeccion, solicitud, informe),
                descargar, ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_INFORMES));
        }

        private ActionResult ServirListaVerificacionOperacionalEaePdf(int id, bool descargar, int? estacionId = null)
        {
            if (id <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            if (!PuedeAccederInspeccion(inspeccion) && !EsInspectorApoyoLv(inspeccion) && !PuedeConsultarDocumentosTecnicosInstitucionales())
            {
                return new HttpStatusCodeResult(403, "No autorizado para ver la lista de verificación operacional.");
            }

            if ((EsRolInspector() || EsAdmin()) && !InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                return new HttpStatusCodeResult(403, ObtenerMensajeBloqueoRevisionDocumentalInspector());
            }

            if (!estacionId.HasValue)
            {
                var qEst = Request?.QueryString["estacionId"];
                if (!string.IsNullOrWhiteSpace(qEst) && int.TryParse(qEst, out var estParsed) && estParsed > 0)
                {
                    estacionId = estParsed;
                }
            }

            var errorEstacion = ValidarEstacionLista(inspeccion, estacionId, false);
            if (errorEstacion != null) return errorEstacion;
            var lista = _listaVerificacionOperacionalEaeDAO.ObtenerUltimaPorInspeccion(id, estacionId);
            if (PuedeConsultarDocumentosTecnicosInstitucionales() && (lista == null || !lista.FirmadoTecnico))
                return new HttpStatusCodeResult(403, "La LV debe estar firmada por el Inspector para su consulta institucional.");
            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            NormalizarDatosOperadorSolicitud(solicitud);
            var rutasCandidatas = new[]
            {
                lista != null ? lista.RutaDocumentoFirmado : null,
                lista != null ? lista.RutaPdf : null
            }
            .Where(ruta => !string.IsNullOrWhiteSpace(ruta))
            .Select(NormalizarRutaRelativaInforme)
            .Where(ruta => !string.IsNullOrWhiteSpace(ruta))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

            if (rutasCandidatas.Count == 0)
            {
                _logger.LogWarning("[GestionInspeccion] VerListaVerificacionOperacionalEae sin ruta. InspeccionId=" + id);
                Response.TrySkipIisCustomErrors = true;
                return HttpNotFound("La inspección aún no tiene una lista de verificación operacional generada.");
            }

            var baseDirOriginal = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_LV_EAE);
            var baseDirFirmadas = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_LV_EAE_FIRMADAS);
            string rutaRelativa = null;
            string fullPath = null;
            var rutasFueraBase = new List<string>();

            foreach (var rutaCandidata in rutasCandidatas)
            {
                var fullPathCandidata = ResolverRutaAbsolutaInforme(rutaCandidata);
                if (!EsRutaDentroDeBase(fullPathCandidata, baseDirOriginal) && !EsRutaDentroDeBase(fullPathCandidata, baseDirFirmadas))
                {
                    rutasFueraBase.Add(rutaCandidata);
                    continue;
                }

                if (System.IO.File.Exists(fullPathCandidata))
                {
                    rutaRelativa = rutaCandidata;
                    fullPath = fullPathCandidata;
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(fullPath))
            {
                if (rutasFueraBase.Count > 0)
                {
                    _logger.LogWarning("[GestionInspeccion] VerListaVerificacionOperacionalEae rutas fuera de base. InspeccionId=" + id + ", Rutas=" + string.Join(" | ", rutasFueraBase));
                }

                _logger.LogWarning("[GestionInspeccion] VerListaVerificacionOperacionalEae archivo inexistente. InspeccionId=" + id + ", RutasIntentadas=" + string.Join(" | ", rutasCandidatas));
                Response.TrySkipIisCustomErrors = true;
                return new HttpStatusCodeResult(404, "El archivo de la lista de verificación ya no existe en el servidor.");
            }

            if (!string.Equals(rutaRelativa, rutasCandidatas[0], StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInfo("[GestionInspeccion] VerListaVerificacionOperacionalEae resolvio ruta alternativa. InspeccionId=" + id + ", RutaUsada=" + rutaRelativa + ", RutaPreferida=" + rutasCandidatas[0]);
            }

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            PdfFileNameHelper.AplicarContentDispositionPdf(Response, descargar, ConstruirNombrePdfListaVerificacionOperacionalEae(inspeccion, solicitud, lista));
            return ServirArchivoInstitucionalSeguro(lista != null ? lista.CodigoListaVerificacion : id,
                inspeccion.CodigoSolicitud, fullPath, ConstruirNombrePdfListaVerificacionOperacionalEae(inspeccion, solicitud, lista),
                descargar, baseDirOriginal, baseDirFirmadas);
        }

        private ActionResult ServirAdjuntoInformeTecnico(int id, string archivo, bool descargar)
        {
            if (id <= 0 || string.IsNullOrWhiteSpace(archivo))
            {
                return new HttpStatusCodeResult(400, "Adjunto inválido.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            if (!PuedeAccederInspeccion(inspeccion))
            {
                return new HttpStatusCodeResult(403, "No autorizado para acceder al adjunto.");
            }

            var informe = ObtenerInformeEstacionActual(id);
            var adjuntos = InformeTecnicoTemplateHelper.ParseDocumentosAdjuntosArchivoItems(informe != null ? informe.DocumentosAdjuntosArchivos : null);
            var nombreFisico = Path.GetFileName(archivo);
            var adjunto = adjuntos.FirstOrDefault(x => x != null
                && !string.IsNullOrWhiteSpace(x.NombreFisico)
                && string.Equals(Path.GetFileName(x.NombreFisico), nombreFisico, StringComparison.OrdinalIgnoreCase));

            if (adjunto == null)
            {
                _logger.LogWarning("[ANEXOS_INFORME_TECNICO] Intento de acceso a adjunto no registrado. InspeccionId=" + id
                    + ", Archivo=" + archivo
                    + ", Usuario=" + ObtenerUsuarioActual());
                return HttpNotFound("El adjunto no está registrado en el informe técnico.");
            }

            var basePath = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_ADJUNTOS_INFORME);
            var fullPath = Path.Combine(basePath, nombreFisico);
            if (!EsRutaDentroDeBase(fullPath, basePath) || !System.IO.File.Exists(fullPath))
            {
                _logger.LogWarning("[ANEXOS_INFORME_TECNICO] Archivo físico no encontrado. InspeccionId=" + id
                    + ", Archivo=" + nombreFisico
                    + ", Ruta=" + fullPath);
                return HttpNotFound("El archivo adjunto ya no existe en el servidor.");
            }

            var nombreDescarga = string.IsNullOrWhiteSpace(adjunto.NombreOriginal) ? nombreFisico : adjunto.NombreOriginal;
            return ServirArchivoInstitucionalSeguro(informe != null ? informe.CodigoInforme : id,
                inspeccion.CodigoSolicitud, fullPath, nombreDescarga, descargar, basePath);
        }

        private ActionResult GenerarResultadoPdfListaVerificacionOperacionalEaeOficial(int codigoInspeccion, bool descargar, int? estacionId)
        {
            if (codigoInspeccion <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(codigoInspeccion);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            if (!PuedeAccederInspeccion(inspeccion) && !EsInspectorApoyoLv(inspeccion))
            {
                return new HttpStatusCodeResult(403, "No autorizado para generar la lista de verificación operacional oficial.");
            }

            if ((EsRolInspector() || EsAdmin()) && !InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                return new HttpStatusCodeResult(403, ObtenerMensajeBloqueoRevisionDocumentalInspector());
            }

            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            NormalizarDatosOperadorSolicitud(solicitud);
            if (!UsaFlujoListaVerificacionOperacionalEae(solicitud))
            {
                return new HttpStatusCodeResult(409, "La lista de verificación operacional EAE no aplica para esta inspección.");
            }

            var errorEstacion = ValidarEstacionLista(inspeccion, estacionId, false);
            if (errorEstacion != null) return errorEstacion;
            var lista = _listaVerificacionOperacionalEaeDAO.ObtenerUltimaPorInspeccion(codigoInspeccion, estacionId);
            if (lista == null)
            {
                return HttpNotFound("La inspección aún no tiene una lista de verificación operacional generada.");
            }

            var vm = ConstruirViewModelListaVerificacionOperacionalEaePdfOficial(inspeccion, solicitud, lista);
            var pdf = CrearPdfListaVerificacionOperacionalEaeOficial(vm);
            var pdfBytes = pdf.BuildFile(ControllerContext);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            PdfFileNameHelper.AplicarContentDispositionPdf(Response, descargar, ConstruirNombrePdfListaVerificacionOperacionalEae(inspeccion, solicitud, lista));
            return File(pdfBytes, "application/pdf");
        }

        [HttpPost]
        [Authorize(Roles = ROL_ADMIN)]
        public ActionResult RegenerarHistoricosPdfLvEaeOficial()
        {
            if (Request == null || !Request.IsLocal)
            {
                return new HttpStatusCodeResult(403, "Esta operación solo está disponible localmente.");
            }

            var usuarioId = ObtenerCodigoUsuario();
            var registros = _listaVerificacionOperacionalEaeDAO.ListarConPdfHistorico();
            var items = new List<object>();
            var pendientesRefirma = new List<object>();
            var regenerados = 0;
            var yaCorrectos = 0;
            var errores = 0;

            foreach (var lista in registros)
            {
                try
                {
                    var inspeccion = _inspeccionDAO.ObtenerPorId(lista.CodigoInspeccion);
                    if (inspeccion == null)
                    {
                        errores++;
                        items.Add(new
                        {
                            codigoInspeccion = lista.CodigoInspeccion,
                            version = lista.Version,
                            codigoLv = lista.CodigoListaVerificacion,
                            error = "Inspección no encontrada."
                        });
                        continue;
                    }

                    var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
                    NormalizarDatosOperadorSolicitud(solicitud);
                    if (!UsaFlujoListaVerificacionOperacionalEae(solicitud))
                    {
                        items.Add(new
                        {
                            codigoInspeccion = lista.CodigoInspeccion,
                            version = lista.Version,
                            codigoLv = lista.CodigoListaVerificacion,
                            omitido = true,
                            motivo = "La inspección no usa flujo LV/EAE."
                        });
                        continue;
                    }

                    HidratarListaVerificacionOperacionalEae(lista, solicitud, inspeccion);

                    var paginasAntes = ObtenerNumeroPaginasPdfArchivo(lista.RutaPdf);
                    var paginasFirmadas = ObtenerNumeroPaginasPdfArchivo(lista.RutaDocumentoFirmado);
                    var pdfBytes = GenerarPdfListaVerificacionOperacionalEae(inspeccion, solicitud, lista);
                    var paginasGeneradas = ObtenerNumeroPaginasPdf(pdfBytes);
                    var rutaPdfFinal = GuardarOReemplazarListaVerificacionOperacionalEaePdfHistorico(lista, pdfBytes, usuarioId);
                    var paginasDespues = ObtenerNumeroPaginasPdfArchivo(rutaPdfFinal);
                    var reemplazado = paginasAntes != 7 || paginasDespues != paginasAntes || string.IsNullOrWhiteSpace(lista.RutaPdf);

                    if (reemplazado)
                    {
                        regenerados++;
                    }
                    else if (paginasDespues == 7)
                    {
                        yaCorrectos++;
                    }

                    if (lista.FirmadoTecnico && !string.IsNullOrWhiteSpace(lista.RutaDocumentoFirmado) && paginasFirmadas > 0 && paginasFirmadas != 7)
                    {
                        pendientesRefirma.Add(new
                        {
                            codigoInspeccion = lista.CodigoInspeccion,
                            version = lista.Version,
                            codigoLv = lista.CodigoListaVerificacion,
                            rutaDocumentoFirmado = lista.RutaDocumentoFirmado,
                            paginasDocumentoFirmado = paginasFirmadas,
                            motivo = "El PDF firmado histórico conserva la versión previa y requiere re-firma manual con el certificado original."
                        });
                    }

                    items.Add(new
                    {
                        codigoInspeccion = lista.CodigoInspeccion,
                        version = lista.Version,
                        codigoLv = lista.CodigoListaVerificacion,
                        paginasAntes,
                        paginasGeneradas,
                        paginasDespues,
                        rutaPdf = rutaPdfFinal,
                        firmadoTecnico = lista.FirmadoTecnico,
                        paginasDocumentoFirmado = paginasFirmadas,
                        reemplazado
                    });
                }
                catch (Exception ex)
                {
                    errores++;
                    _logger.LogError("[GestionInspeccion] Error regenerando PDF histórico LV/EAE. CodigoLv=" + (lista != null ? lista.CodigoListaVerificacion.ToString() : "0") + ", Error=" + ex);
                    items.Add(new
                    {
                        codigoInspeccion = lista != null ? lista.CodigoInspeccion : 0,
                        version = lista != null ? lista.Version : 0,
                        codigoLv = lista != null ? lista.CodigoListaVerificacion : 0,
                        error = ex.Message
                    });
                }
            }

            return Json(new
            {
                ok = true,
                total = registros.Count,
                regenerados,
                yaCorrectos,
                pendientesRefirma = pendientesRefirma.Count,
                errores,
                items,
                pendientesDocumentoFirmado = pendientesRefirma
            });
        }

        [HttpGet]
        [Authorize(Roles = ROLES_GESTION_INSPECCION_CON_SOLICITANTE)]
        public ActionResult VerDocumentoSolicitante(int documentoId)
        {
            if (documentoId <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            var documento = _documentoDAO.ObtenerPorId(documentoId);
            if (documento == null)
            {
                return HttpNotFound("Documento no encontrado.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(documento.CodigoInspeccion);
            if (inspeccion == null || !PuedeAccederInspeccion(inspeccion))
            {
                return new HttpStatusCodeResult(403, "No autorizado para ver este documento.");
            }

            var rutaRelativa = documento.RutaArchivo;
            if (string.IsNullOrWhiteSpace(rutaRelativa))
            {
                return HttpNotFound("El documento no tiene ruta asociada.");
            }

            if (!rutaRelativa.StartsWith("~"))
            {
                rutaRelativa = "~" + (rutaRelativa.StartsWith("/") ? rutaRelativa : "/" + rutaRelativa);
            }

            var fullPath = Server.MapPath(rutaRelativa);
            var baseDir = Server.MapPath(CARPETA_VIRTUAL_DOCUMENTOS_SOLICITANTE);
            if (!EsRutaDentroDeBase(fullPath, baseDir) || !System.IO.File.Exists(fullPath))
            {
                return HttpNotFound("El archivo solicitado no existe.");
            }

            return ServirArchivoInstitucionalSeguro(documentoId, inspeccion.CodigoSolicitud, fullPath,
                documento.NombreArchivoOriginal ?? documento.NombreArchivoStorage ?? ("Documento_" + documentoId), true, baseDir);
        }

        private ActionResult ServirArchivoInstitucionalSeguro(int documentoId, int solicitudId, string ruta,
            string nombreDescarga, bool descargar, params string[] raicesPermitidas)
        {
            var servicio = new DocumentoSeguroService(raicesPermitidas,
                evento => System.Diagnostics.Trace.TraceInformation("[GATE7] " + evento + ";Usuario=" + ObtenerCodigoUsuario()));
            var archivo = servicio.Resolver(documentoId, solicitudId, solicitudId, ruta, nombreDescarga,
                valor => Server.MapPath(valor.StartsWith("~") ? valor : "~" + (valor.StartsWith("/") ? valor : "/" + valor)));
            if (!archivo.EsValido)
                return archivo.Error == DocumentoSeguroError.NoEncontrado || archivo.Error == DocumentoSeguroError.Vacio
                    ? (ActionResult)HttpNotFound(archivo.MensajePublico)
                    : new HttpStatusCodeResult(403, archivo.MensajePublico);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            PdfFileNameHelper.AplicarContentDispositionPdf(Response, descargar, archivo.NombreDescarga);
            return File(archivo.RutaFisica, archivo.Mime);
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "ConfirmarRevisionDocumentalInspector", CodigoInspeccionParameter = "id")]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult ConfirmarRevisionDocumentalInspector(int id)
        {
            if (id <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            string motivoAuth;
            if (!ValidarAutorizacionFlujoInspeccion(id, "ConfirmarRevisionDocumentalInspector", out motivoAuth))
            {
                return new HttpStatusCodeResult(403, motivoAuth ?? "No autorizado para confirmar la revisión documental.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            if (!PuedeAccederInspeccion(inspeccion))
            {
                return new HttpStatusCodeResult(403, "No autorizado para confirmar la revisión documental.");
            }

            if (InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                TempData["Success"] = "La revisión documental ya fue confirmada previamente.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            if (!_revisionDocumentalService.EstaInspeccionHabilitadaParaEjecucion(inspeccion))
            {
                TempData["Error"] = _revisionDocumentalService.ObtenerMensajeInspeccionNoHabilitada(inspeccion);
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            string mensajeBloqueoDocumentalRt;
            if (!new AocrPostPagoWorkflowService().PuedeInspectorIniciarRevisionDocumental(id, out mensajeBloqueoDocumentalRt))
            {
                TempData["Error"] = mensajeBloqueoDocumentalRt;
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var estadoRevisionDocumental = ObtenerEstadoRevisionDocumentalSeguro(inspeccion.CodigoSolicitud);
            if (estadoRevisionDocumental.TotalDocumentosVigentes > 0 && !estadoRevisionDocumental.DocumentacionAprobada)
            {
                TempData["Error"] = string.IsNullOrWhiteSpace(estadoRevisionDocumental.MensajeBloqueoDocumental)
                    ? ObtenerMensajeBloqueoRevisionDocumentalInspector()
                    : estadoRevisionDocumental.MensajeBloqueoDocumental;
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var usuarioId = ObtenerCodigoUsuario();
            inspeccion.EstadoDocumental = "EN_REVISION";
            inspeccion.Comentarios = string.IsNullOrWhiteSpace(inspeccion.Comentarios)
                ? "Inspector confirmó revisión documental."
                : inspeccion.Comentarios + " | Inspector confirmó revisión documental.";

            var ok = _inspeccionBL.Actualizar(inspeccion, usuarioId);
            TempData[ok ? "Success" : "Error"] = ok
                ? "Revisión documental confirmada. Ya puede ejecutar acciones del inspector."
                : "No se pudo confirmar la revisión documental.";

            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "GuardarInformeTecnico")]
        [AocrAuthorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        [ValidateInput(false)]
        public ActionResult GuardarInformeTecnico()
        {
            var id = 0;
            var esSolicitudAjax = false;
            try
            {
                var form = Request?.Unvalidated?.Form;
                esSolicitudAjax = EsSolicitudAjaxInformeTecnico();
                var idRaw = form?["id"] ?? Request?.Unvalidated?.QueryString["id"];
                var finalizarRaw = form?["finalizar"] ?? Request?.Unvalidated?.QueryString["finalizar"];
                var finalizar = false;

                int.TryParse(idRaw, out id);
                if (!string.IsNullOrWhiteSpace(finalizarRaw))
                {
                    bool.TryParse(finalizarRaw, out finalizar);
                }

                if (id <= 0)
                {
                    return DevolverResultadoModalInformeTecnico(400, "ID inválido.");
                }

                string motivoAuth;
                if (!ValidarAutorizacionFlujoInspeccion(id, "GuardarInformeTecnico", out motivoAuth))
                {
                    return DevolverResultadoModalInformeTecnico(403, motivoAuth ?? "No autorizado para editar el informe técnico.");
                }

                var inspeccion = _inspeccionDAO.ObtenerPorId(id);
                if (inspeccion == null)
                {
                    return DevolverResultadoModalInformeTecnico(404, "Inspección no encontrada.");
                }

                if (!PuedeAccederInspeccion(inspeccion))
                {
                    return DevolverResultadoModalInformeTecnico(403, "No autorizado para editar el informe técnico.");
                }

                string mensajeBloqueoDocumentalRt;
                if (!new AocrPostPagoWorkflowService().PuedeInspectorIniciarRevisionDocumental(id, out mensajeBloqueoDocumentalRt))
                {
                    return DevolverResultadoModalInformeTecnico(409, mensajeBloqueoDocumentalRt);
                }

                if (!InspectorTieneRevisionDocumentalConfirmada(inspeccion))
                {
                    if (esSolicitudAjax)
                    {
                        return DevolverResultadoModalInformeTecnico(403, ObtenerMensajeBloqueoRevisionDocumentalInspector());
                    }

                    TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
                NormalizarDatosOperadorSolicitud(solicitud);

                ListaVerificacionOperacionalEae listaVerificacion;
                string mensajeLista;
                if (!ValidarPrecondicionInformeTecnico(inspeccion, solicitud, true, out listaVerificacion, out mensajeLista))
                {
                    if (esSolicitudAjax)
                    {
                        return DevolverResultadoModalInformeTecnico(409, mensajeLista);
                    }

                    TempData["Error"] = mensajeLista;
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                var usuarioId = ObtenerCodigoUsuario();
                var informeActual = ObtenerInformeEstacionActual(id);
                if (!InformePuedeEditarsePorInspector(informeActual))
                {
                    var mensajeBloqueoEdicion = ObtenerMensajeBloqueoEdicionInformeTecnico(informeActual);
                    if (esSolicitudAjax)
                    {
                        return DevolverResultadoModalInformeTecnico(409, mensajeBloqueoEdicion);
                    }

                    TempData["Error"] = mensajeBloqueoEdicion;
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                var informeFormulario = ConstruirInformeTecnicoDesdeFormulario(id, form, informeActual, true, ResolverEstacionInforme(id));
                string mensajeInforme;
                if (finalizar && !ValidarInformeTecnicoParaFinalizar(informeFormulario, out mensajeInforme))
                {
                    if (esSolicitudAjax)
                    {
                        return DevolverResultadoModalInformeTecnico(400, mensajeInforme);
                    }

                    TempData["Error"] = mensajeInforme;
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                var informe = _informeDAO.GuardarBorrador(informeFormulario, usuarioId);

                if (!finalizar)
                {
                    if (esSolicitudAjax)
                    {
                        return Json(new
                        {
                            success = true,
                            finalized = false,
                            message = "Borrador del informe técnico guardado correctamente.",
                            estado = FirstNonEmpty(informe != null ? informe.EstadoInforme : null, "BORRADOR_INFORME"),
                            codigoInforme = informe != null ? informe.CodigoInforme : 0,
                            version = informe != null ? informe.Version : 0
                        });
                    }

                    TempData["Success"] = "Borrador del informe técnico guardado correctamente.";
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                var pdfBytes = GenerarPdfInformeTecnico(inspeccion, solicitud, informe);
                var rutaPdf = GuardarInformeTecnicoPdf(id, informe.Version, pdfBytes);
                var detalleAuditoriaInforme = ConstruirDetalleAuditoriaResultadoInforme("Informe técnico generado en PDF.", informe);

                _informeDAO.MarcarFinalizado(informe.CodigoInforme, rutaPdf, false, UsaFlujoListaVerificacionOperacionalEae(solicitud) ? "INFORME_GENERADO" : "GENERADO", usuarioId);
                _inspeccionBL.GuardarInforme(id, rutaPdf, usuarioId);
                RegistrarAuditoriaInformeDigital(id, "BORRADOR", "GENERADO", rutaPdf, null, detalleAuditoriaInforme, usuarioId, ObtenerUsuarioActual(), "INFORME_GENERADO");

                var estadoActual = CapaDatos.Constants.EstadosInspeccion.NormalizarEstado(inspeccion.Estado);
                if (!string.Equals(estadoActual, CapaDatos.Constants.EstadosInspeccion.INFORME_ELABORADO, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(estadoActual, CapaDatos.Constants.EstadosInspeccion.EN_INSPECCION, StringComparison.OrdinalIgnoreCase) &&
                        CapaDatos.Constants.EstadosInspeccion.EsTransicionValida(estadoActual, CapaDatos.Constants.EstadosInspeccion.EN_INSPECCION))
                    {
                        _inspeccionBL.CambiarEstado(id, CapaDatos.Constants.EstadosInspeccion.EN_INSPECCION, usuarioId, "Inicio técnico previo a cierre de informe.", ObtenerUsuarioActual(), "INFORME_TECNICO");
                        estadoActual = CapaDatos.Constants.EstadosInspeccion.EN_INSPECCION;
                    }

                    if (CapaDatos.Constants.EstadosInspeccion.EsTransicionValida(estadoActual, CapaDatos.Constants.EstadosInspeccion.INFORME_ELABORADO))
                    {
                        _inspeccionBL.CambiarEstado(id, CapaDatos.Constants.EstadosInspeccion.INFORME_ELABORADO, usuarioId, "Informe técnico finalizado y PDF generado.", ObtenerUsuarioActual(), "INFORME_TECNICO");
                    }
                }

                var redirectInformeFirmaUrl = ConstruirUrlDetalle(id, new Dictionary<string, string>
                {
                    { "autoOpenInformeTecnico", "true" },
                    { "autoFocusInformeFirma", "true" }
                });

                TempData["Success"] = "Informe técnico finalizado y PDF generado. El documento quedó pendiente de firma del inspector.";

                if (esSolicitudAjax)
                {
                    return Json(new
                    {
                        success = true,
                        finalized = true,
                        message = "Informe técnico finalizado y PDF generado. El documento quedó pendiente de firma del inspector.",
                        estado = UsaFlujoListaVerificacionOperacionalEae(solicitud) ? "INFORME_GENERADO" : "GENERADO",
                        codigoInforme = informe.CodigoInforme,
                        version = informe.Version,
                        pdfUrl = Url.Action("VerInforme", "Inspeccion", new { id }),
                        downloadUrl = Url.Action("DescargarInforme", "Inspeccion", new { id }),
                        redirectUrl = redirectInformeFirmaUrl
                    });
                }

                return Redirect(redirectInformeFirmaUrl);
            }
            catch (Exception ex)
            {
                _logger.LogError("[GestionInspeccion] Error en GuardarInformeTecnico: " + ex);

                if (esSolicitudAjax)
                {
                    Response.StatusCode = 500;
                    return Json(new
                    {
                        success = false,
                        message = "No se pudo guardar el informe técnico. Verifique los datos ingresados e intente nuevamente."
                    });
                }

                TempData["Error"] = "No se pudo guardar el informe técnico. Verifique los datos ingresados e intente nuevamente.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }
        }

        [HttpPost]
        [AocrAuthorize(Roles = ROLES_GESTION_INSPECCION, Modulo = "Inspeccion", Accion = "PrevisualizarInformeTecnico", CodigoInspeccionParameter = "id")]
        [ValidateAntiForgeryToken]
        [ValidateInput(false)]
        public JsonResult PrevisualizarInformeTecnico()
        {
            var id = 0;
            try
            {
                var form = Request != null && Request.Unvalidated != null ? Request.Unvalidated.Form : null;
                var previewSilentRaw = form != null ? form["previewSilent"] : null;
                var previewSilent = false;

                int.TryParse(form != null ? form["id"] : null, out id);
                if (!string.IsNullOrWhiteSpace(previewSilentRaw))
                {
                    bool.TryParse(previewSilentRaw, out previewSilent);
                }

                if (id <= 0)
                {
                    return DevolverJsonErrorInformeTecnico(400, "ID de inspección inválido.");
                }

                var inspeccion = _inspeccionDAO.ObtenerPorId(id);
                if (inspeccion == null)
                {
                    return DevolverJsonErrorInformeTecnico(404, "Inspección no encontrada.");
                }

                if (!PuedeAccederInspeccion(inspeccion))
                {
                    return DevolverJsonErrorInformeTecnico(403, "No autorizado para previsualizar este informe técnico.");
                }

                string mensajeBloqueoDocumentalRt;
                if (!new AocrPostPagoWorkflowService().PuedeInspectorIniciarRevisionDocumental(id, out mensajeBloqueoDocumentalRt))
                {
                    return DevolverJsonErrorInformeTecnico(409, mensajeBloqueoDocumentalRt);
                }

                if ((EsRolInspector() || EsAdmin()) && !InspectorTieneRevisionDocumentalConfirmada(inspeccion))
                {
                    return DevolverJsonErrorInformeTecnico(409, ObtenerMensajeBloqueoRevisionDocumentalInspector());
                }

                var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
                NormalizarDatosOperadorSolicitud(solicitud);

                ListaVerificacionOperacionalEae listaVerificacion;
                string mensajeLista;
                if (!ValidarPrecondicionInformeTecnico(inspeccion, solicitud, true, out listaVerificacion, out mensajeLista))
                {
                    return DevolverJsonErrorInformeTecnico(409, mensajeLista);
                }

                var usuarioId = ObtenerCodigoUsuario();
                var informeActual = ObtenerInformeEstacionActual(id);
                var puedeEditarPreview = PuedeEditarInformeTecnicoModal(inspeccion) && InformePuedeEditarsePorInspector(informeActual);
                if (!puedeEditarPreview && informeActual == null)
                {
                    return DevolverJsonErrorInformeTecnico(409, ObtenerMensajeBloqueoEdicionInformeTecnico(informeActual));
                }

                var informePreview = ConstruirContenidoPreviewInforme(id, form, informeActual, puedeEditarPreview);
                informePreview.CodigoInforme = informeActual != null ? informeActual.CodigoInforme : 0;
                informePreview.Version = informeActual != null && informeActual.Version > 0 ? informeActual.Version : 1;
                informePreview.EstadoInforme = "EN_PREVISUALIZACION";
                informePreview.Finalizado = false;

                var rutaDefinitiva = ResolverRutaRelativaInformeDisponible(
                    informeActual != null ? informeActual.RutaDocumentoFirmado : null,
                    RutaInformeGeneralCompatible(inspeccion),
                    informeActual != null ? informeActual.RutaPdf : null);
                var rutaFisicaDefinitiva = !string.IsNullOrWhiteSpace(rutaDefinitiva)
                    ? ResolverRutaAbsolutaInforme(rutaDefinitiva)
                    : string.Empty;
                var existeDefinitivo = !string.IsNullOrWhiteSpace(rutaFisicaDefinitiva) && System.IO.File.Exists(rutaFisicaDefinitiva);
                var tamanioDefinitivo = existeDefinitivo ? new FileInfo(rutaFisicaDefinitiva).Length : 0;

                var pdfBytes = GenerarPdfInformeTecnico(inspeccion, solicitud, informePreview, true);
                if (pdfBytes == null || pdfBytes.Length <= 0)
                {
                    _logger.LogWarning("[INFORME_TECNICO][PDF_PREVIEW] PDF temporal generado vacio. InspeccionId=" + id
                        + ", InformeTecnicoId=" + informePreview.CodigoInforme
                        + ", EstadoInforme=" + (informeActual != null ? (informeActual.EstadoInforme ?? string.Empty) : "BORRADOR_INFORME")
                        + ", ExistePdfDefinitivo=" + existeDefinitivo
                        + ", RutaPdfDefinitivo=" + (rutaFisicaDefinitiva ?? string.Empty)
                        + ", TamanioDefinitivo=" + tamanioDefinitivo
                        + ", Usuario=" + ObtenerUsuarioActual()
                        + ", Rol=" + ObtenerRolActual());
                    return DevolverJsonErrorInformeTecnico(500, "La vista previa del informe tecnico se genero vacia. Revise la plantilla PDF y vuelva a intentarlo.");
                }

                var token = GuardarInformeTecnicoPreviewPdf(id, usuarioId, pdfBytes);
                var rutaTemporal = Path.Combine(ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_TEMP_PDF), token + ".pdf");
                var existeTemporal = System.IO.File.Exists(rutaTemporal);
                var tamanioTemporal = existeTemporal ? new FileInfo(rutaTemporal).Length : 0;
                var pdfUrl = Url.Action("VerPreviewInformeTecnico", "Inspeccion", new { token = token });

                _logger.LogInfo("[INFORME_TECNICO][PDF_PREVIEW] Vista previa generada. InspeccionId=" + id
                    + ", InformeTecnicoId=" + informePreview.CodigoInforme
                    + ", EstadoInforme=" + (informeActual != null ? (informeActual.EstadoInforme ?? string.Empty) : "BORRADOR_INFORME")
                    + ", ExistePdfDefinitivo=" + existeDefinitivo
                    + ", RutaPdfDefinitivo=" + (rutaFisicaDefinitiva ?? string.Empty)
                    + ", ExisteArchivoDefinitivo=" + existeDefinitivo
                    + ", TamanioDefinitivo=" + tamanioDefinitivo
                    + ", GeneraTemporal=true"
                    + ", RutaTemporal=" + rutaTemporal
                    + ", ExisteTemporal=" + existeTemporal
                    + ", TamanioTemporal=" + tamanioTemporal
                    + ", Token=" + token
                    + ", UrlPreview=" + (pdfUrl ?? string.Empty)
                    + ", Usuario=" + ObtenerUsuarioActual()
                    + ", Rol=" + ObtenerRolActual());

                if (!previewSilent)
                {
                    RegistrarAuditoriaInformeDigital(
                        id,
                        FirstNonEmpty(informeActual != null ? informeActual.EstadoInforme : null, "BORRADOR_INFORME"),
                        "EN_PREVISUALIZACION",
                        "TEMP:" + token,
                        null,
                        "Vista previa temporal del informe técnico generada. No finaliza ni firma documento. IP=" + ObtenerIpCliente(),
                        usuarioId,
                        ObtenerUsuarioActual(),
                        "INFORME_PREVIEW_GENERADO");
                }

                return Json(new
                {
                    success = true,
                    pdfUrl = pdfUrl,
                    downloadUrl = pdfUrl,
                    estado = "VISTA PREVIA",
                    message = "Vista previa generada correctamente."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError("[GestionInspeccion] Error en PrevisualizarInformeTecnico: " + ex);
                return DevolverJsonErrorInformeTecnico(500, "No se pudo generar la vista previa. Verifique los datos e intente nuevamente.");
            }
        }

        [HttpGet]
        [Authorize(Roles = ROLES_GESTION_INSPECCION)]
        public ActionResult VerPreviewInformeTecnico(string token)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(token))
                {
                    return new HttpStatusCodeResult(400, "Token inválido.");
                }

                if (!System.Text.RegularExpressions.Regex.IsMatch(token, @"\AInformeTecnico_Preview_[0-9]+_[0-9]+_[0-9]+_[a-fA-F0-9]{32}\z"))
                    return new HttpStatusCodeResult(400, "Token inválido.");
                var safeToken = token;
                var parts = safeToken.Split('_');
                if (parts.Length < 6 || !string.Equals(parts[0], "InformeTecnico", StringComparison.OrdinalIgnoreCase) || !string.Equals(parts[1], "Preview", StringComparison.OrdinalIgnoreCase))
                {
                    return new HttpStatusCodeResult(400, "Token inválido.");
                }

                int codigoInspeccion;
                int usuarioToken;
                if (!int.TryParse(parts[2], out codigoInspeccion) || !int.TryParse(parts[3], out usuarioToken))
                {
                    return new HttpStatusCodeResult(400, "Token inválido.");
                }

                var inspeccion = _inspeccionDAO.ObtenerPorId(codigoInspeccion);
                if (inspeccion == null || !PuedeAccederInspeccion(inspeccion))
                {
                    return new HttpStatusCodeResult(403, "No autorizado para ver esta vista previa.");
                }

                LimpiarPdfTemporalesAntiguos();
                var basePath = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_TEMP_PDF);
                var fullPath = Path.Combine(basePath, safeToken + ".pdf");
                if (!EsRutaDentroDeBase(fullPath, basePath) || !System.IO.File.Exists(fullPath))
                {
                    _logger.LogWarning("[INFORME_TECNICO][PDF_PREVIEW_SERVE] Temporal no encontrado. Token=" + safeToken
                        + ", InspeccionId=" + codigoInspeccion
                        + ", RutaTemporal=" + fullPath
                        + ", Usuario=" + ObtenerUsuarioActual()
                        + ", Rol=" + ObtenerRolActual());
                    Response.TrySkipIisCustomErrors = true;
                    return HttpNotFound("La vista previa expiró o no se encuentra disponible. Vuelva a generarla.");
                }

                var fileInfo = new FileInfo(fullPath);
                if (!fileInfo.Exists || fileInfo.Length <= 0)
                {
                    _logger.LogWarning("[INFORME_TECNICO][PDF_PREVIEW_SERVE] Temporal invalido. Token=" + safeToken
                        + ", InspeccionId=" + codigoInspeccion
                        + ", RutaTemporal=" + fullPath
                        + ", Existe=" + fileInfo.Exists
                        + ", Tamanio=" + (fileInfo.Exists ? fileInfo.Length : 0)
                        + ", Usuario=" + ObtenerUsuarioActual()
                        + ", Rol=" + ObtenerRolActual());
                    Response.TrySkipIisCustomErrors = true;
                    return new HttpStatusCodeResult(404, "La vista previa del informe tecnico esta vacia o ya no se encuentra disponible. Vuelva a generarla.");
                }

                var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
                NormalizarDatosOperadorSolicitud(solicitud);
                Response.Headers["X-Content-Type-Options"] = "nosniff";
                Response.Cache.SetCacheability(HttpCacheability.NoCache);
                Response.Cache.SetNoStore();
                Response.Cache.SetExpires(DateTime.UtcNow.AddMinutes(-1));
                PdfFileNameHelper.AplicarContentDispositionPdf(Response, false, ConstruirNombrePdfInformeTecnico(inspeccion, solicitud, null, "Vista_Previa"));
                _logger.LogInfo("[INFORME_TECNICO][PDF_PREVIEW_SERVE] Sirviendo temporal. Token=" + safeToken
                    + ", InspeccionId=" + codigoInspeccion
                    + ", RutaTemporal=" + fullPath
                    + ", Tamanio=" + fileInfo.Length
                    + ", Usuario=" + ObtenerUsuarioActual()
                    + ", Rol=" + ObtenerRolActual());
                return File(fullPath, "application/pdf");
            }
            catch (Exception ex)
            {
                _logger.LogError("[GestionInspeccion] Error en VerPreviewInformeTecnico: " + ex);
                return new HttpStatusCodeResult(500, "No se pudo cargar la vista previa del informe técnico.");
            }
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "FinalizarInformeTecnico", CodigoInspeccionParameter = "id")]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult FinalizarInformeTecnico(int id)
        {
            if (id <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            string motivoAuth;
            if (!ValidarAutorizacionFlujoInspeccion(id, "FinalizarInformeTecnico", out motivoAuth))
            {
                return new HttpStatusCodeResult(403, motivoAuth ?? "No autorizado para finalizar el informe técnico.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

                if (!PuedeAccederInspeccion(inspeccion))
                {
                    return new HttpStatusCodeResult(403, "No autorizado para finalizar el informe técnico.");
                }

                string mensajeBloqueoDocumentalRt;
                if (!new AocrPostPagoWorkflowService().PuedeInspectorIniciarRevisionDocumental(id, out mensajeBloqueoDocumentalRt))
                {
                    TempData["Error"] = mensajeBloqueoDocumentalRt;
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

            if (!InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            try
            {
                var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
                NormalizarDatosOperadorSolicitud(solicitud);

                ListaVerificacionOperacionalEae listaVerificacion;
                string mensajeLista;
                if (!ValidarPrecondicionInformeTecnico(inspeccion, solicitud, true, out listaVerificacion, out mensajeLista))
                {
                    TempData["Error"] = mensajeLista;
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                var usuarioId = ObtenerCodigoUsuario();
                var informe = ObtenerInformeEstacionActual(id);
                if (informe == null)
                {
                    TempData["Error"] = "Debe guardar un borrador del Informe Técnico antes de finalizarlo desde este panel.";
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                string mensajeInforme;
                if (!ValidarInformeTecnicoParaFinalizar(informe, out mensajeInforme))
                {
                    TempData["Error"] = mensajeInforme;
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                var pdfBytes = GenerarPdfInformeTecnico(inspeccion, solicitud, informe);
                var rutaPdf = GuardarInformeTecnicoPdf(id, informe.Version, pdfBytes);
                var estadoAnterior = FirstNonEmpty(informe.EstadoInforme, informe.Finalizado ? "GENERADO" : "BORRADOR", "BORRADOR");
                var detalleAuditoriaInforme = ConstruirDetalleAuditoriaResultadoInforme("Informe técnico finalizado desde panel de firma.", informe);

                _informeDAO.MarcarFinalizado(informe.CodigoInforme, rutaPdf, informe.CorreoEnviado, UsaFlujoListaVerificacionOperacionalEae(solicitud) ? "INFORME_GENERADO" : "GENERADO", usuarioId);
                _inspeccionBL.GuardarInforme(id, rutaPdf, usuarioId);
                RegistrarAuditoriaInformeDigital(
                    id,
                    estadoAnterior,
                    "GENERADO",
                    rutaPdf,
                    null,
                    detalleAuditoriaInforme,
                    usuarioId,
                    ObtenerUsuarioActual(),
                    "INFORME_GENERADO_DESDE_FIRMA");

                var estadoActual = CapaDatos.Constants.EstadosInspeccion.NormalizarEstado(inspeccion.Estado);
                if (!string.Equals(estadoActual, CapaDatos.Constants.EstadosInspeccion.INFORME_ELABORADO, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(estadoActual, CapaDatos.Constants.EstadosInspeccion.EN_INSPECCION, StringComparison.OrdinalIgnoreCase) &&
                        CapaDatos.Constants.EstadosInspeccion.EsTransicionValida(estadoActual, CapaDatos.Constants.EstadosInspeccion.EN_INSPECCION))
                    {
                        _inspeccionBL.CambiarEstado(id, CapaDatos.Constants.EstadosInspeccion.EN_INSPECCION, usuarioId, "Inicio técnico previo a cierre de informe.", ObtenerUsuarioActual(), "INFORME_TECNICO");
                        estadoActual = CapaDatos.Constants.EstadosInspeccion.EN_INSPECCION;
                    }

                    if (CapaDatos.Constants.EstadosInspeccion.EsTransicionValida(estadoActual, CapaDatos.Constants.EstadosInspeccion.INFORME_ELABORADO))
                    {
                        _inspeccionBL.CambiarEstado(id, CapaDatos.Constants.EstadosInspeccion.INFORME_ELABORADO, usuarioId, "Informe técnico finalizado y PDF generado.", ObtenerUsuarioActual(), "INFORME_TECNICO");
                    }
                }

                TempData["Success"] = "Informe técnico finalizado y PDF generado. Ya puede firmar como inspector.";
            }
            catch (Exception ex)
            {
                _logger.LogError("[GestionInspeccion] Error en FinalizarInformeTecnico: " + ex);
                TempData["Error"] = "No se pudo finalizar el informe técnico desde este panel.";
            }

            return Redirect(ConstruirUrlDetalle(id, new Dictionary<string, string>
            {
                { "autoOpenInformeTecnico", "true" },
                { "autoFocusInformeFirma", "true" }
            }));
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "GuardarListaVerificacionOperacionalEae")]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        [ValidateInput(false)]
        public ActionResult GuardarListaVerificacionOperacionalEae()
        {
            var id = 0;
            var esSolicitudAjax = false;
            try
            {
                var form = Request?.Unvalidated?.Form;
                esSolicitudAjax = EsSolicitudAjaxListaVerificacionOperacionalEae();
                var idRaw = form?["id"] ?? Request?.Unvalidated?.QueryString["id"];
                var codigoInspeccionRaw = form?["codigoInspeccion"] ?? form?["lvCodigoInspeccion"] ?? Request?.Unvalidated?.QueryString["codigoInspeccion"] ?? Request?.Unvalidated?.QueryString["lvCodigoInspeccion"];
                var submitActionRaw = form?["lvSubmitAction"] ?? Request?.Unvalidated?.QueryString["lvSubmitAction"];
                var finalizarRaw = form?["finalizar"] ?? Request?.Unvalidated?.QueryString["finalizar"];
                var finalizar = EsAccionFinalizarListaVerificacionOperacionalEae(submitActionRaw, finalizarRaw);

                id = ResolverCodigoInspeccionDesdeRequest(idRaw);
                var identity = User != null ? User.Identity : null;
                var authCookie = Request != null && Request.Cookies != null
                    ? Request.Cookies[System.Web.Security.FormsAuthentication.FormsCookieName]
                    : null;
                var antiForgeryFormToken = form != null ? form["__RequestVerificationToken"] : null;
                var antiForgeryHeaderToken = Request != null
                    ? (Request.Headers["RequestVerificationToken"] ?? Request.Headers["__RequestVerificationToken"] ?? Request.Headers["X-CSRF-TOKEN"])
                    : null;
                _logger.LogInfo("[GestionInspeccion] GuardarListaVerificacionOperacionalEae recibido. InspeccionId=" + id
                    + ", IdRaw=" + (idRaw ?? string.Empty)
                    + ", CodigoInspeccionRaw=" + (codigoInspeccionRaw ?? string.Empty)
                    + ", SubmitAction=" + (submitActionRaw ?? string.Empty)
                    + ", FinalizarRaw=" + (finalizarRaw ?? string.Empty)
                    + ", Finalizar=" + finalizar
                    + ", Ajax=" + esSolicitudAjax
                    + ", Authenticated=" + (identity != null && identity.IsAuthenticated)
                    + ", User=" + (identity != null ? (identity.Name ?? string.Empty) : string.Empty)
                    + ", RolActual=" + ObtenerRolActual()
                    + ", CodigoUsuarioSesion=" + ObtenerCodigoUsuarioSesion()
                    + ", SessionId=" + (Session != null ? (Session.SessionID ?? string.Empty) : string.Empty)
                    + ", AuthCookie=" + (authCookie != null && !string.IsNullOrWhiteSpace(authCookie.Value))
                    + ", AntiForgeryFormLen=" + (string.IsNullOrWhiteSpace(antiForgeryFormToken) ? 0 : antiForgeryFormToken.Length)
                    + ", AntiForgeryHeaderLen=" + (string.IsNullOrWhiteSpace(antiForgeryHeaderToken) ? 0 : antiForgeryHeaderToken.Length)
                    + ", UrlReferrer=" + (Request != null && Request.UrlReferrer != null ? Request.UrlReferrer.ToString() : string.Empty));

                if (id <= 0)
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(400, "ID inválido.");
                }

                string motivoAuthLv;
                if (!ValidarAutorizacionFlujoInspeccion(id, "GuardarListaVerificacionOperacionalEae", out motivoAuthLv))
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(403, motivoAuthLv ?? "No autorizado para editar la lista de verificación operacional.");
                }

                var inspeccion = _inspeccionDAO.ObtenerPorId(id);
                if (inspeccion == null)
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(404, "Inspección no encontrada.");
                }

                if (!PuedeAccederInspeccion(inspeccion) && !EsInspectorApoyoLv(inspeccion))
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(403, "No autorizado para editar la lista de verificación operacional.");
                }

                var rolActual = ObtenerRolActual();
                if (CapaDatos.Constants.AocrRolesInstitucionales.EsAdministrador(rolActual)
                    || CapaDatos.Constants.AocrRolesInstitucionales.EsDirdac(rolActual)
                    || CapaDatos.Constants.AocrRolesInstitucionales.EsCoordinador(rolActual)
                    || CapaDatos.Constants.AocrRolesInstitucionales.EsDircav(rolActual))
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(403, "Acceso denegado: Ni el Administrador ni DIRDAC ni Coordinación pueden editar la Lista de Verificación.");
                }

                string mensajeBloqueoDocumentalRt;
                if (!new AocrPostPagoWorkflowService().PuedeInspectorIniciarRevisionDocumental(id, out mensajeBloqueoDocumentalRt))
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(409, mensajeBloqueoDocumentalRt);
                }

                if (!InspectorTieneRevisionDocumentalConfirmada(inspeccion))
                {
                    if (esSolicitudAjax)
                    {
                        return DevolverResultadoListaVerificacionOperacionalEae(403, ObtenerMensajeBloqueoRevisionDocumentalInspector());
                    }

                    TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
                NormalizarDatosOperadorSolicitud(solicitud);
                if (!UsaFlujoListaVerificacionOperacionalEae(solicitud))
                {
                    if (esSolicitudAjax)
                    {
                        return DevolverResultadoListaVerificacionOperacionalEae(409, "La lista de verificación operacional EAE no aplica para esta inspección.");
                    }

                    TempData["Error"] = "La lista de verificación operacional EAE no aplica para esta inspección.";
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                var usuarioId = ObtenerCodigoUsuario();
                var estacionIdRaw = form?["lvEstacionId"] ?? form?["estacionId"] ?? Request?.Unvalidated?.QueryString["estacionId"] ?? Request?.Unvalidated?.QueryString["lvEstacionId"];
                int? estacionId = null;
                if (!string.IsNullOrWhiteSpace(estacionIdRaw) && int.TryParse(estacionIdRaw, out var estParsed) && estParsed > 0)
                {
                    estacionId = estParsed;
                }

                if (!string.IsNullOrWhiteSpace(estacionIdRaw) && !estacionId.HasValue)
                    return DevolverResultadoListaVerificacionOperacionalEae(400, "Estación inválida.");
                var errorEstacion = ValidarEstacionLista(inspeccion, estacionId, true, permitirApoyo: !finalizar);
                if (errorEstacion != null) return errorEstacion;

                var listaActual = _listaVerificacionOperacionalEaeDAO.ObtenerUltimaPorInspeccion(id, estacionId);
                HidratarListaVerificacionOperacionalEae(listaActual, solicitud, inspeccion);

                var redirectFirmaUrl = ConstruirUrlDetalle(id, new Dictionary<string, string>
                {
                    { "lvAutoFlow", "sign" },
                    { "estacionId", estacionId.HasValue ? estacionId.Value.ToString() : string.Empty }
                });
                var redirectInformeUrl = ConstruirUrlDetalle(id, new Dictionary<string, string>
                {
                    { "autoOpenInformeTecnico", "true" },
                    { "estacionId", estacionId.HasValue ? estacionId.Value.ToString() : string.Empty }
                });

                if (listaActual != null && (listaActual.FirmadoTecnico || AocrEstadosListaVerificacion.EstaFirmada(listaActual.EstadoLista)))
                {
                    _logger.LogInfo("[GestionInspeccion] Modificación LV/EAE rechazada porque la lista ya estaba firmada y es inmutable. InspeccionId=" + id
                        + ", CodigoLv=" + listaActual.CodigoListaVerificacion);
                    return DevolverResultadoListaVerificacionOperacionalEae(409, "Conflicto (409): La lista de verificación ya se encuentra firmada oficialmente y es inmutable.");
                }

                if (listaActual != null && listaActual.Finalizado)
                {
                    if (finalizar)
                    {
                        _logger.LogInfo("[GestionInspeccion] Finalización LV/EAE omitida porque la lista ya estaba finalizada. InspeccionId=" + id
                            + ", CodigoLv=" + listaActual.CodigoListaVerificacion);

                        if (esSolicitudAjax)
                        {
                            return Json(new
                            {
                                success = true,
                                finalized = true,
                                alreadyFinalized = true,
                                signed = false,
                                requiresSignature = true,
                                message = "La lista de verificación operacional EAE ya se encontraba finalizada. Continúe con la firma digital.",
                                estado = FirstNonEmpty(listaActual.EstadoLista, "LV_COMPLETADA"),
                                codigoLista = listaActual.CodigoListaVerificacion,
                                version = listaActual.Version,
                                redirectUrl = redirectFirmaUrl
                            });
                        }

                        TempData["Success"] = "La lista de verificación operacional EAE ya se encontraba finalizada. Continúe con la firma digital.";
                        return Redirect(redirectFirmaUrl);
                    }

                    var mensajeListaFinalizada = "Conflicto (409): La lista de verificación operacional EAE ya fue finalizada y no admite nuevas modificaciones desde este panel.";
                    return DevolverResultadoListaVerificacionOperacionalEae(409, mensajeListaFinalizada);
                }

                var lista = ConstruirListaVerificacionOperacionalEaeDesdeFormulario(id, form, listaActual, solicitud);
                lista.EstacionId = estacionId;

                var validacionCompletitud = _listaVerificacionService.EvaluarCompletitud(lista);
                if (finalizar && !validacionCompletitud.EsValida)
                {
                    _logger.LogWarning("[GestionInspeccion] Operación LV/EAE rechazada por validación de completitud. InspeccionId=" + id + ", Mensaje=" + validacionCompletitud.Mensaje);
                    return DevolverPendientesLista(validacionCompletitud);
                }

                lista.EstadoLista = validacionCompletitud.EsValida
                    ? AocrEstadosListaVerificacion.Completa
                    : AocrEstadosListaVerificacion.EnProceso;
                var listaGuardada = _listaVerificacionOperacionalEaeDAO.GuardarBorrador(lista, usuarioId);
                HidratarListaVerificacionOperacionalEae(listaGuardada, solicitud, inspeccion);
                _logger.LogInfo("[GestionInspeccion] LV/EAE guardada. InspeccionId=" + id
                    + ", CodigoLv=" + listaGuardada.CodigoListaVerificacion
                    + ", Version=" + listaGuardada.Version
                    + ", Estado=" + (listaGuardada.EstadoLista ?? string.Empty)
                    + ", Finalizar=" + finalizar);

                if (!finalizar)
                {
                    if (esSolicitudAjax)
                    {
                        return Json(new
                        {
                            success = true,
                            finalized = false,
                            signed = false,
                            message = "Lista de verificación guardada correctamente.",
                            estado = listaGuardada.EstadoLista,
                            codigoLista = listaGuardada.CodigoListaVerificacion,
                            version = listaGuardada.Version
                        }, JsonRequestBehavior.AllowGet);
                    }

                    TempData["Success"] = "Lista de verificación guardada correctamente.";
                    return RedirectToAction("Detalle", new { id, estacionId });
                }

                var pdfBytes = GenerarPdfListaVerificacionOperacionalEae(inspeccion, solicitud, listaGuardada);
                var rutaPdf = GuardarListaVerificacionOperacionalEaePdf(id, listaGuardada.Version, pdfBytes);
                var rutaPdfFisica = ResolverRutaAbsolutaInforme(rutaPdf);
                var pdfExiste = !string.IsNullOrWhiteSpace(rutaPdfFisica) && System.IO.File.Exists(rutaPdfFisica);
                var pdfTamano = pdfExiste ? new FileInfo(rutaPdfFisica).Length : 0L;
                _logger.LogInfo("[GestionInspeccion] LV/EAE PDF generado. InspeccionId=" + id
                    + ", CodigoLv=" + listaGuardada.CodigoListaVerificacion
                    + ", Version=" + listaGuardada.Version
                    + ", Bytes=" + (pdfBytes != null ? pdfBytes.Length : 0)
                    + ", RutaPdf=" + (rutaPdf ?? string.Empty)
                    + ", RutaPdfFisica=" + (rutaPdfFisica ?? string.Empty)
                    + ", Existe=" + pdfExiste
                    + ", Tamano=" + pdfTamano);
                _listaVerificacionOperacionalEaeDAO.MarcarFinalizada(listaGuardada.CodigoListaVerificacion, rutaPdf, "LV_COMPLETADA", usuarioId);

                TempData["Success"] = "Lista de verificación operacional EAE finalizada y PDF generado. Ya puede firmarla digitalmente.";

                if (esSolicitudAjax)
                {
                    return Json(new
                    {
                        success = true,
                        finalized = true,
                        signed = false,
                        requiresSignature = true,
                        message = "Lista de verificación operacional EAE finalizada y PDF generado. Ya puede firmarla digitalmente.",
                        estado = "LV_COMPLETADA",
                        codigoLista = listaGuardada.CodigoListaVerificacion,
                        version = listaGuardada.Version,
                        pdfUrl = Url.Action("VerListaVerificacionOperacionalEae", "Inspeccion", new { id, estacionId }),
                        downloadUrl = Url.Action("DescargarListaVerificacionOperacionalEae", "Inspeccion", new { id, estacionId }),
                        redirectUrl = redirectFirmaUrl
                    });
                }

                return Redirect(redirectFirmaUrl);
            }
            catch (ListaVerificacionIncompletaException ex)
            {
                return DevolverPendientesLista(ex.Resultado);
            }
            catch (InvalidOperationException ex)
            {
                return DevolverResultadoListaVerificacionOperacionalEae(409, ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError("[GestionInspeccion] Error en GuardarListaVerificacionOperacionalEae: " + ex);

                if (esSolicitudAjax)
                {
                    Response.StatusCode = 500;
                    Response.TrySkipIisCustomErrors = true;
                    Response.SuppressFormsAuthenticationRedirect = true;
                    return Json(new
                    {
                        success = false,
                        message = "No se pudo guardar la lista de verificación operacional EAE."
                    });
                }

                TempData["Error"] = "No se pudo guardar la lista de verificación operacional EAE.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "FinalizarListaVerificacionOperacionalEae", CodigoInspeccionParameter = "id")]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult FinalizarListaVerificacionOperacionalEae(int id)
        {
            id = id > 0 ? id : ResolverCodigoInspeccionDesdeRequest();
            if (id <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            string motivoAuth;
            if (!ValidarAutorizacionFlujoInspeccion(id, "FinalizarListaVerificacionOperacionalEae", out motivoAuth))
            {
                return new HttpStatusCodeResult(403, motivoAuth ?? "No autorizado para finalizar la lista de verificación.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            if (!PuedeAccederInspeccion(inspeccion))
            {
                return new HttpStatusCodeResult(403, "No autorizado para finalizar la lista de verificación operacional.");
            }

            var rolActual = ObtenerRolActual();
            if (CapaDatos.Constants.AocrRolesInstitucionales.EsAdministrador(rolActual)
                || CapaDatos.Constants.AocrRolesInstitucionales.EsDirdac(rolActual)
                || CapaDatos.Constants.AocrRolesInstitucionales.EsCoordinador(rolActual)
                || CapaDatos.Constants.AocrRolesInstitucionales.EsDircav(rolActual))
            {
                return new HttpStatusCodeResult(403, "Acceso denegado: Ni el Administrador ni DIRDAC ni Coordinación pueden finalizar la Lista de Verificación.");
            }

            if (!InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            try
            {
                var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
                NormalizarDatosOperadorSolicitud(solicitud);
                if (!UsaFlujoListaVerificacionOperacionalEae(solicitud))
                {
                    TempData["Error"] = "La lista de verificación operacional EAE no aplica para esta inspección.";
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                var form = Request?.Unvalidated?.Form;
                var estacionIdRaw = form?["lvEstacionId"] ?? form?["estacionId"] ?? Request?.Unvalidated?.QueryString["estacionId"] ?? Request?.Unvalidated?.QueryString["lvEstacionId"];
                int? estacionId = null;
                if (!string.IsNullOrWhiteSpace(estacionIdRaw) && int.TryParse(estacionIdRaw, out var estParsed) && estParsed > 0)
                {
                    estacionId = estParsed;
                }

                if (!string.IsNullOrWhiteSpace(estacionIdRaw) && !estacionId.HasValue)
                    return DevolverResultadoListaVerificacionOperacionalEae(400, "Estación inválida.");
                var errorEstacion = ValidarEstacionLista(inspeccion, estacionId, true);
                if (errorEstacion != null) return errorEstacion;

                var lista = _listaVerificacionOperacionalEaeDAO.ObtenerUltimaPorInspeccion(id, estacionId);
                HidratarListaVerificacionOperacionalEae(lista, solicitud, inspeccion);
                if (lista == null)
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(400, "Primero debe registrar un borrador de la lista de verificación operacional EAE.");
                }

                if (lista.FirmadoTecnico || AocrEstadosListaVerificacion.EstaFirmada(lista.EstadoLista))
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(409, "Conflicto (409): La lista de verificación ya se encuentra firmada oficialmente y es inmutable.");
                }

                if (lista.Finalizado)
                {
                    TempData["Success"] = "La lista de verificación operacional EAE ya se encontraba finalizada. Continúe con la firma digital.";
                    return Redirect(ConstruirUrlDetalle(id, new Dictionary<string, string>
                    {
                        { "lvAutoFlow", "sign" },
                        { "estacionId", estacionId.HasValue ? estacionId.Value.ToString() : string.Empty }
                    }));
                }

                string mensajeValidacion;
                if (!ValidarListaVerificacionOperacionalEaeParaFinalizar(lista, out mensajeValidacion))
                    return DevolverPendientesLista(_listaVerificacionService.EvaluarCompletitud(lista));

                var usuarioId = ObtenerCodigoUsuario();
                var pdfBytes = GenerarPdfListaVerificacionOperacionalEae(inspeccion, solicitud, lista);
                var rutaPdf = GuardarListaVerificacionOperacionalEaePdf(id, lista.Version, pdfBytes);
                _listaVerificacionOperacionalEaeDAO.MarcarFinalizada(lista.CodigoListaVerificacion, rutaPdf, "LV_COMPLETADA", usuarioId);

                TempData["Success"] = "Lista de verificación operacional EAE finalizada y PDF generado.";
                return Redirect(ConstruirUrlDetalle(id, new Dictionary<string, string>
                {
                    { "lvAutoFlow", "sign" },
                    { "estacionId", estacionId.HasValue ? estacionId.Value.ToString() : string.Empty }
                }));
            }
            catch (ListaVerificacionIncompletaException ex)
            {
                return DevolverPendientesLista(ex.Resultado);
            }
            catch (InvalidOperationException ex)
            {
                return DevolverResultadoListaVerificacionOperacionalEae(409, ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError("[GestionInspeccion] Error en FinalizarListaVerificacionOperacionalEae: " + ex);
                TempData["Error"] = "No se pudo finalizar la lista de verificación operacional EAE.";
            }

            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "FirmarListaVerificacionOperacionalEae")]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult FirmarListaVerificacionOperacionalEae(int? id, string passwordCertificado)
        {
            var esSolicitudAjax = EsSolicitudAjaxListaVerificacionOperacionalEae();
            var form = Request?.Unvalidated?.Form;
            var idRaw = form?["id"] ?? Request?.Unvalidated?.QueryString["id"];
            var codigoInspeccionRaw = form?["codigoInspeccion"] ?? form?["lvCodigoInspeccion"] ?? Request?.Unvalidated?.QueryString["codigoInspeccion"] ?? Request?.Unvalidated?.QueryString["lvCodigoInspeccion"];
            var codigoInspeccion = id.GetValueOrDefault();
            codigoInspeccion = codigoInspeccion > 0 ? codigoInspeccion : ResolverCodigoInspeccionDesdeRequest(idRaw);

            _logger.LogInfo("[GestionInspeccion] FirmarListaVerificacionOperacionalEae recibido. InspeccionId=" + codigoInspeccion
                + ", IdRaw=" + (idRaw ?? string.Empty)
                + ", CodigoInspeccionRaw=" + (codigoInspeccionRaw ?? string.Empty));

            if (codigoInspeccion <= 0)
            {
                return DevolverResultadoListaVerificacionOperacionalEae(400, "ID inválido.");
            }

            string motivoAuthFirmaLv;
            if (!ValidarAutorizacionFlujoInspeccion(codigoInspeccion, "FirmarListaVerificacionOperacionalEae", out motivoAuthFirmaLv))
            {
                return DevolverResultadoListaVerificacionOperacionalEae(403, motivoAuthFirmaLv ?? "No autorizado para firmar la lista de verificación operacional.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(codigoInspeccion);
            if (inspeccion == null)
            {
                return DevolverResultadoListaVerificacionOperacionalEae(404, "Inspección no encontrada.");
            }

            if (!PuedeAccederInspeccion(inspeccion))
            {
                return DevolverResultadoListaVerificacionOperacionalEae(403, "No autorizado para firmar la lista de verificación operacional.");
            }

            var rolActual = ObtenerRolActual();
            if (CapaDatos.Constants.AocrRolesInstitucionales.EsAdministrador(rolActual)
                || CapaDatos.Constants.AocrRolesInstitucionales.EsDirdac(rolActual)
                || CapaDatos.Constants.AocrRolesInstitucionales.EsCoordinador(rolActual)
                || CapaDatos.Constants.AocrRolesInstitucionales.EsDircav(rolActual))
            {
                return DevolverResultadoListaVerificacionOperacionalEae(403, "Acceso denegado: Solo el Inspector asignado puede firmar la Lista de Verificación.");
            }

            if (!InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                if (esSolicitudAjax)
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(403, ObtenerMensajeBloqueoRevisionDocumentalInspector());
                }

                TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            NormalizarDatosOperadorSolicitud(solicitud);
            if (!UsaFlujoListaVerificacionOperacionalEae(solicitud))
            {
                if (esSolicitudAjax)
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(409, "La lista de verificación operacional EAE no aplica para esta inspección.");
                }

                TempData["Error"] = "La lista de verificación operacional EAE no aplica para esta inspección.";
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            var estacionIdRaw = form?["lvEstacionId"] ?? form?["estacionId"] ?? Request?.Unvalidated?.QueryString["estacionId"] ?? Request?.Unvalidated?.QueryString["lvEstacionId"];
            int? estacionId = null;
            if (!string.IsNullOrWhiteSpace(estacionIdRaw) && int.TryParse(estacionIdRaw, out var estParsed) && estParsed > 0)
            {
                estacionId = estParsed;
            }

            if (!string.IsNullOrWhiteSpace(estacionIdRaw) && !estacionId.HasValue)
                return DevolverResultadoListaVerificacionOperacionalEae(400, "Estación inválida.");
            var errorEstacion = ValidarEstacionLista(inspeccion, estacionId, true);
            if (errorEstacion != null) return errorEstacion;

            var lista = _listaVerificacionOperacionalEaeDAO.ObtenerUltimaPorInspeccion(codigoInspeccion, estacionId);
            HidratarListaVerificacionOperacionalEae(lista, solicitud, inspeccion);
            if (lista == null || !lista.Finalizado)
            {
                return DevolverResultadoListaVerificacionOperacionalEae(400, "Debe finalizar la lista de verificación operacional EAE antes de firmarla.");
            }

            if (lista.FirmadoTecnico || AocrEstadosListaVerificacion.EstaFirmada(lista.EstadoLista))
            {
                return DevolverResultadoListaVerificacionOperacionalEae(409, "Conflicto (409): La lista de verificación ya se encuentra firmada oficialmente y es inmutable.");
            }

            var redirectInformeUrl = ConstruirUrlDetalle(codigoInspeccion, new Dictionary<string, string>
            {
                { "autoOpenInformeTecnico", "true" },
                { "estacionId", estacionId.HasValue ? estacionId.Value.ToString() : string.Empty }
            });

            string mensajeValidacion;
            if (!ValidarListaVerificacionOperacionalEaeParaFinalizar(lista, out mensajeValidacion))
                return DevolverPendientesLista(_listaVerificacionService.EvaluarCompletitud(lista));

            var certificadoArchivo = Request.Files["CertificadoInspector"];
            if (!EsCertificadoDigitalValido(certificadoArchivo, out mensajeValidacion))
            {
                if (esSolicitudAjax)
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(400, mensajeValidacion);
                }

                TempData["Error"] = mensajeValidacion;
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            byte[] certificadoBytes;
            using (var ms = new MemoryStream())
            {
                certificadoArchivo.InputStream.CopyTo(ms);
                certificadoBytes = ms.ToArray();
            }

            var infoCertificado = _firmaDigitalService.LeerCertificado(certificadoBytes, passwordCertificado);
            if (!infoCertificado.Exitoso)
            {
                if (esSolicitudAjax)
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(400, infoCertificado.Mensaje);
                }

                TempData["Error"] = infoCertificado.Mensaje;
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            var usuarioId = ObtenerCodigoUsuario();
            byte[] pdfFuente;
            string mensajePdfFuente;
            if (!TryLeerPdfListaVerificacionOperacionalEaeFinalizada(lista, out pdfFuente, out mensajePdfFuente))
            {
                _logger.LogError("[FIRMA_LV][PDF_ORIGEN_ERROR] InspeccionId=" + codigoInspeccion
                    + ", ListaId=" + (lista != null ? lista.CodigoListaVerificacion : 0)
                    + ", RutaPdf=" + (lista != null ? lista.RutaPdf : string.Empty)
                    + ", Mensaje=" + (mensajePdfFuente ?? string.Empty));

                if (esSolicitudAjax)
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(409, mensajePdfFuente);
                }

                TempData["Error"] = mensajePdfFuente;
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            var nombreFirmanteCertificado = !string.IsNullOrWhiteSpace(infoCertificado.NombreTitular)
                ? infoCertificado.NombreTitular
                : ObtenerUsuarioActual();

            _logger.LogInfo("[FIRMA_LV][PDF_ORIGEN_OK] InspeccionId=" + codigoInspeccion
                + ", ListaId=" + lista.CodigoListaVerificacion
                + ", Version=" + lista.Version
                + ", RutaPdf=" + (lista.RutaPdf ?? string.Empty)
                + ", Bytes=" + pdfFuente.Length
                + ", Paginas=" + ObtenerNumeroPaginasPdf(pdfFuente));

            _logger.LogInfo("[FIRMA_LV][SIGN_IN] InspeccionId=" + codigoInspeccion
                + ", ListaId=" + lista.CodigoListaVerificacion
                + ", Firmante=" + (nombreFirmanteCertificado ?? string.Empty));

            var resultadoFirma = _firmaDigitalService.FirmarPdf(
                pdfFuente,
                certificadoBytes,
                passwordCertificado,
                nombreFirmanteCertificado,
                "Firma del tecnico responsable sobre la lista de verificación operacional EAE",
                "Sistema AOCR DGAC",
                "LV_EAE_INSPECTOR",
                null,
                null);

            if (!resultadoFirma.Exitoso)
            {
                _logger.LogError("[FIRMA_LV][ERROR] InspeccionId=" + codigoInspeccion
                    + ", ListaId=" + lista.CodigoListaVerificacion
                    + ", Mensaje=" + (resultadoFirma.Mensaje ?? string.Empty));

                if (esSolicitudAjax)
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(400, resultadoFirma.Mensaje);
                }

                TempData["Error"] = resultadoFirma.Mensaje;
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            var rutaFirmada = GuardarListaVerificacionOperacionalEaeFirmadaPdf(codigoInspeccion, lista.Version, resultadoFirma.PdfFirmado);
            var paginasFirmadas = ObtenerNumeroPaginasPdfArchivo(rutaFirmada);
            if (string.IsNullOrWhiteSpace(rutaFirmada) || paginasFirmadas <= 0)
            {
                var mensajeFirmaGuardada = "El PDF firmado de la LV/EAE no pudo guardarse o no es un PDF valido.";
                _logger.LogError("[FIRMA_LV][PERSIST_ERROR] InspeccionId=" + codigoInspeccion
                    + ", ListaId=" + lista.CodigoListaVerificacion
                    + ", RutaFirmada=" + (rutaFirmada ?? string.Empty)
                    + ", Paginas=" + paginasFirmadas);

                if (esSolicitudAjax)
                {
                    return DevolverResultadoListaVerificacionOperacionalEae(500, mensajeFirmaGuardada);
                }

                TempData["Error"] = mensajeFirmaGuardada;
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            _logger.LogInfo("[FIRMA_LV][SIGN_OK] InspeccionId=" + codigoInspeccion
                + ", ListaId=" + lista.CodigoListaVerificacion
                + ", RutaFirmada=" + rutaFirmada
                + ", Hash=" + (resultadoFirma.HashSha256 ?? string.Empty)
                + ", Paginas=" + paginasFirmadas);

            var todasLvFirmadas = false;
            try
            {
                using (var scope = new TransactionScope(TransactionScopeOption.Required))
                {
                    _listaVerificacionOperacionalEaeDAO.RegistrarFirmaTecnico(
                        lista.CodigoListaVerificacion,
                        rutaFirmada,
                        resultadoFirma.HashSha256,
                        DateTime.Now,
                        nombreFirmanteCertificado,
                        "LV_FIRMADA",
                        usuarioId);
                    List<string> estacionesPendientes;
                    todasLvFirmadas = _listaVerificacionOperacionalEaeDAO.TodasLasListasEstacionesFirmadas(
                        inspeccion.CodigoSolicitud, codigoInspeccion, out estacionesPendientes);
                    if (todasLvFirmadas)
                    {
                        new AocrProcesoEstadoDAO().CambiarEstado(
                            inspeccion.CodigoSolicitud,
                            codigoInspeccion,
                            AocrEstadosProceso.LvFirmadaInspector,
                            "ELABORACION_INFORME_TECNICO",
                            ROL_INSPECTOR,
                            usuarioId,
                            "Lista de verificacion firmada digitalmente por el Inspector asignado.");
                    }
                    scope.Complete();
                }
            }
            catch (ListaVerificacionIncompletaException ex)
            {
                return DevolverPendientesLista(ex.Resultado);
            }
            catch (InvalidOperationException ex)
            {
                return DevolverResultadoListaVerificacionOperacionalEae(409, ex.Message);
            }

            _logger.LogInfo("[FIRMA_LV][ESTADO_OK] InspeccionId=" + codigoInspeccion
                + ", ListaId=" + lista.CodigoListaVerificacion
                + ", Estado=LV_FIRMADA"
                + ", RutaDocumentoFirmado=" + rutaFirmada);

            try { new DocumentosFinalesWorkflowDAO().RegistrarAvance(inspeccion.CodigoSolicitud,codigoInspeccion,usuarioId,"LV_ESTACION_FIRMADA",lista.CodigoListaVerificacion.ToString(),"LV de la estaci\u00f3n "+lista.EstacionCodigo+" firmada; informe t\u00e9cnico habilitado para esa estaci\u00f3n."); }
            catch(Exception ex) { _logger.LogWarning("[AVANCE_RT] "+ex.Message); }

            var mensajeFirma = todasLvFirmadas
                ? "Listas de verificación firmadas. Ahora puede trabajar el informe técnico."
                : "LV de esta estación firmada. Continúe con las listas pendientes de las otras estaciones.";
            if (!todasLvFirmadas)
                redirectInformeUrl = Url.Action("Detalle", new { id = codigoInspeccion, estacionId, autoOpenInformeTecnico = true });
            TempData["Success"] = mensajeFirma;

            if (esSolicitudAjax)
            {
                return Json(new
                {
                    success = true,
                    finalized = true,
                    signed = true,
                    message = mensajeFirma,
                    estado = "LV_FIRMADA",
                    codigoLista = lista.CodigoListaVerificacion,
                    version = lista.Version,
                    pdfUrl = Url.Action("VerListaVerificacionOperacionalEae", "Inspeccion", new { id = codigoInspeccion, estacionId }),
                    downloadUrl = Url.Action("DescargarListaVerificacionOperacionalEae", "Inspeccion", new { id = codigoInspeccion, estacionId }),
                    redirectUrl = redirectInformeUrl,
                    reportModalUrl = Url.Action("ModalInformeTecnico", "Inspeccion", new { codigoInspeccion, estacionId })
                });
            }

            return Redirect(redirectInformeUrl);
        }

        [HttpPost]
        [Authorize(Roles = ROL_SOLICITANTE + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult SubirDocumentoSolicitante(int id, string tipoDocumento, string observacion = "", int? documentoBaseId = null)
        {
            if (id <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            if (!PuedeAccederInspeccion(inspeccion))
            {
                return new HttpStatusCodeResult(403, "No autorizado para cargar documentos.");
            }

            var estadoActualNormalizado = CapaDatos.Constants.EstadosInspeccion.NormalizarEstado(inspeccion.Estado);
            if (!EstadoPermiteCargaCorreccionSolicitante(estadoActualNormalizado))
            {
                TempData["Error"] = "La subsanación documental del RT solo se habilita después de la aprobación formal de la no conformidad por coordinación.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var archivo = Request.Files["DocumentoSolicitante"];
            if (archivo == null || archivo.ContentLength <= 0)
            {
                TempData["Error"] = "Debe adjuntar un documento corregido.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var options = new FileUploadOptions
            {
                BasePath = FileStorageHelper.GetPhysicalBasePath(CARPETA_VIRTUAL_DOCUMENTOS_SOLICITANTE),
                Subfolder = string.Empty,
                AllowedExtensions = new[] { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".jpg", ".jpeg", ".png" },
                AllowedContentTypes = null,
                MaxSizeMb = 10,
                ValidateMagicBytes = false
            };

            string error;
            FileUploadResult result;
            if (!FileUploadService.TrySave(archivo, options, out result, out error))
            {
                TempData["Error"] = error ?? "No se pudo guardar el documento corregido.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var informe = ObtenerInformeEstacionActual(id);
            _documentoDAO.RegistrarDocumentoVersionado(new DocumentoInspeccion
            {
                CodigoInspeccion = id,
                CodigoInforme = informe != null ? (int?)informe.CodigoInforme : null,
                CodigoDocumentoBase = documentoBaseId,
                TipoDocumento = string.IsNullOrWhiteSpace(tipoDocumento) ? "DOCUMENTO_CORREGIDO" : tipoDocumento,
                NombreArchivoOriginal = result.OriginalName,
                NombreArchivoStorage = result.StoredName,
                RutaArchivo = CARPETA_VIRTUAL_DOCUMENTOS_SOLICITANTE + "/" + result.StoredName,
                HashArchivo = result.HashSha256,
                TamanoBytes = result.Size,
                ContentType = result.ContentType,
                Observacion = observacion,
                SubidoPorRol = ROL_SOLICITANTE,
                CodigoUsuario = ObtenerCodigoUsuario()
            });

            var usuarioId = ObtenerCodigoUsuario();
            var estadoActual = estadoActualNormalizado;
            if (CapaDatos.Constants.EstadosInspeccion.EsTransicionValida(estadoActual, CapaDatos.Constants.EstadosInspeccion.SUBSANADA))
            {
                _inspeccionBL.CambiarEstado(id, CapaDatos.Constants.EstadosInspeccion.SUBSANADA, usuarioId, "Solicitante cargó documentación corregida.", ObtenerUsuarioActual(), "SUBSANACION_SOLICITANTE");
            }

            inspeccion.EstadoDocumental = "SUBSANADA";
            inspeccion.Comentarios = string.IsNullOrWhiteSpace(inspeccion.Comentarios)
                ? "Solicitante cargó documentación corregida."
                : inspeccion.Comentarios + " | Solicitante cargó documentación corregida.";
            _inspeccionBL.Actualizar(inspeccion, usuarioId);

            TempData["Success"] = "Documento corregido cargado correctamente. Se registró una nueva versión para revisión técnica.";
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "FirmarNcInspector", CodigoInspeccionParameter = "id")]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult FirmarNcInspector(int? id, string tipoRuta, string passwordCertificado)
        {
            var codigoInspeccion = id.GetValueOrDefault();
            if (codigoInspeccion <= 0) return new HttpStatusCodeResult(400, "ID inválido.");

            var destinoFirma = new { id = codigoInspeccion, estacionId = EstacionNavegacion(), autoOpenInformeTecnico = true, autoFocusInformeFirma = true };
            if (string.IsNullOrWhiteSpace(tipoRuta) || (tipoRuta != "CON_INSPECCION" && tipoRuta != "SIN_INSPECCION"))
            {
                TempData["Error"] = "Debe seleccionar una ruta válida para la No Conformidad.";
                return RedirectToAction("Detalle", destinoFirma);
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(codigoInspeccion);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");
            if (!EsRolInspectorSeleccionado() || EsInspectorApoyoLv(inspeccion) || !PuedeAccederInspeccion(inspeccion))
                return new HttpStatusCodeResult(403, "Solo el inspector responsable puede firmar la No Conformidad.");

            var informe = ObtenerInformeEstacionActual(codigoInspeccion);
            if (!InformeHabilitadoParaFirmaNc(informe)
                || _informeDAO.ObtenerUltimoPorInspeccion(codigoInspeccion, informe.EstacionId)?.CodigoInforme != informe.CodigoInforme)
            {
                TempData["Error"] = "Para firmar la No Conformidad, el informe vigente de la estación debe estar firmado y tener resultado insatisfactorio.";
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            var ncDao = new NoConformidadDAO();
            var nc = ncDao.ObtenerUltimaPorInforme(informe.CodigoInforme);
            if (!EstadoNcPermiteFirmaInspector(nc))
            {
                TempData["Warning"] = "La No Conformidad ya fue firmada o dejó de estar pendiente de firma.";
                return RedirectToAction("Detalle", destinoFirma);
            }

            var certificado = Request.Files["certificadoDigital"] ?? Request.Files["CertificadoInspector"];
            if (certificado == null || certificado.ContentLength <= 0 || string.IsNullOrWhiteSpace(passwordCertificado))
            {
                TempData["Error"] = "Adjunte el certificado digital e ingrese su contraseña.";
                return RedirectToAction("Detalle", destinoFirma);
            }

            var estadoAnterior = nc?.Estado;
            var usuarioId = ObtenerCodigoUsuario();
            nc = nc ?? new NoConformidad
            {
                CodigoInspeccion = codigoInspeccion,
                CodigoInforme = informe.CodigoInforme,
                CodigoSolicitud = inspeccion.CodigoSolicitud,
                Version = 1,
                Resumen = "No Conformidad derivada del Informe Técnico.",
                Detalle = FirstNonEmpty(informe.NoConformidades, "Detalles no registrados en el informe."),
                UsuarioCreacion = usuarioId,
                FechaGeneracion = DateTime.Now
            };
            nc.NumeroNoConformidad = FirstNonEmpty(nc.NumeroNoConformidad, $"NC-{codigoInspeccion}-{informe.CodigoInforme}");
            nc.TipoRuta = tipoRuta;
            nc.RequiereNuevaInspeccion = (tipoRuta == "CON_INSPECCION");

            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            var bytesToSign = GenerarPdfNoConformidad(inspeccion, solicitud, nc, informe, false);

            byte[] certificadoBytes;
            using (var ms = new MemoryStream()) { certificado.InputStream.CopyTo(ms); certificadoBytes = ms.ToArray(); }
            var usuario = UsuarioDAO.ObtenerPorId(usuarioId);
            var resultadoFirma = _firmaDigitalService.FirmarPdf(
                bytesToSign, certificadoBytes, passwordCertificado,
                usuario != null ? usuario.NombreCompleto : ObtenerUsuarioActual(),
                "Firma del Inspector", "Sistema AOCR DGAC", "NC_INSPECTOR");

            if (!resultadoFirma.Exitoso)
            {
                TempData["Error"] = "Error al firmar la NC: " + resultadoFirma.Mensaje;
                return RedirectToAction("Detalle", destinoFirma);
            }

            var relativePath = $"~/App_Data/NoConformidades/NC_{codigoInspeccion}_{informe.CodigoInforme}_v{nc.Version}_{Guid.NewGuid():N}.pdf";
            var absolutePath = Server.MapPath(relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(absolutePath));
            System.IO.File.WriteAllBytes(absolutePath, resultadoFirma.PdfFirmado);

            nc.Estado = "FIRMADA_INSPECTOR";
            nc.RutaPdfFirmadoInspector = relativePath;
            nc.FechaFirmaInspector = DateTime.Now;
            nc.FechaEnvioCoordinador = nc.FechaFirmaInspector;
            nc.UsuarioFirmaInspector = usuarioId;
            if (!ncDao.RegistrarFirmaInspector(nc, estadoAnterior))
            {
                System.IO.File.Delete(absolutePath);
                TempData["Warning"] = "El estado de la No Conformidad cambió. Revise el documento antes de volver a firmar.";
                return RedirectToAction("Detalle", destinoFirma);
            }

            TempData["Success"] = "La No Conformidad ha sido firmada y enviada al Coordinador.";
            return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "FirmarInformeInspector")]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult FirmarInformeInspector(int? id, string passwordCertificado)
        {
            var form = Request?.Unvalidated?.Form;
            var idRaw = form?["id"] ?? Request?.Unvalidated?.QueryString["id"];
            var codigoInspeccionRaw = form?["codigoInspeccion"] ?? Request?.Unvalidated?.QueryString["codigoInspeccion"];
            var codigoInspeccion = id.GetValueOrDefault();
            codigoInspeccion = codigoInspeccion > 0 ? codigoInspeccion : ResolverCodigoInspeccionDesdeRequest(idRaw);

            _logger.LogInfo("[GestionInspeccion] FirmarInformeInspector recibido. InspeccionId=" + codigoInspeccion
                + ", IdRaw=" + (idRaw ?? string.Empty)
                + ", CodigoInspeccionRaw=" + (codigoInspeccionRaw ?? string.Empty));

            if (codigoInspeccion <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            string motivoAuthFirmaInforme;
            if (!ValidarAutorizacionFlujoInspeccion(codigoInspeccion, "FirmarInformeInspector", out motivoAuthFirmaInforme))
            {
                return new HttpStatusCodeResult(403, motivoAuthFirmaInforme ?? "No autorizado para firmar el informe técnico.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(codigoInspeccion);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            if (!PuedeAccederInspeccion(inspeccion))
            {
                return new HttpStatusCodeResult(403, "No autorizado para firmar el informe técnico.");
            }

            return FirmarInformePorRol(codigoInspeccion, passwordCertificado, "CertificadoInspector", "INSPECTOR", "FIRMADO_INSPECTOR");
        }

        [HttpPost]
        [Authorize(Roles = ROLES_FIRMA_DIRDAC)]
        [ValidateAntiForgeryToken]
        public ActionResult EnviarADirdac(int id)
        {
            if (id <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            var usuarioIdSesion = ObtenerCodigoUsuario();
            if (usuarioIdSesion <= 0)
            {
                return new HttpStatusCodeResult(HttpStatusCode.Unauthorized, "Sesión no válida o expirada.");
            }

            var rolSesion = Session != null && Session["Rol"] != null ? Session["Rol"].ToString() : string.Empty;

            // AC-04: Administrador nunca toma decisiones operativas (Regla 7)
            if (EsAdmin() || User.IsInRole(ROL_ADMIN) || CapaDatos.Constants.AocrRolesInstitucionales.EsAdministrador(rolSesion))
            {
                return new HttpStatusCodeResult(HttpStatusCode.Forbidden, "El Administrador no puede ejecutar acciones operativas (Regla 7).");
            }

            // AC-04: Bloqueo estricto del bypass Inspector -> DIRDAC
            if (User.IsInRole(ROL_INSPECTOR) || CapaDatos.Constants.AocrRolesInstitucionales.EsInspector(rolSesion))
            {
                return new HttpStatusCodeResult(HttpStatusCode.Forbidden, "Acceso denegado: El Inspector no puede remitir directamente a DIRDAC ni a DIRCAV. El flujo base exige remisión a Coordinación.");
            }

            // AC-04: Bloqueo estricto del bypass Coordinador -> DIRDAC (El Coordinador remite a DIRCAV)
            if (User.IsInRole(ROL_COORD) || User.IsInRole(ROL_COORD_ALIAS) || User.IsInRole(ROL_COORD_GRUPO) || CapaDatos.Constants.AocrRolesInstitucionales.EsCoordinador(rolSesion))
            {
                return new HttpStatusCodeResult(HttpStatusCode.Forbidden, "Acceso denegado: El Coordinador no puede remitir directamente a DIRDAC. El flujo institucional exige remisión a DIRCAV.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);

            var puedeGestionarEnvioDirdac = EsAdmin()
                || User.IsInRole(ROL_DIRDAC)
                || User.IsInRole(ROL_DIRECCION)
                || User.IsInRole(ROL_DIRECTOR)
                || User.IsInRole(ROL_JEFATURA)
                || User.IsInRole(ROL_JEFE);

            if (!PuedeAccederInspeccion(inspeccion) && !puedeGestionarEnvioDirdac)
            {
                return new HttpStatusCodeResult(403, "No autorizado para enviar el informe a DIRDAC.");
            }

            if ((User.IsInRole(ROL_INSPECTOR) || User.IsInRole(ROL_ADMIN)) && !InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var informe = ObtenerInformeEstacionActual(id);
            var resultado = EnviarInformeADirdacInterno(inspeccion, solicitud, informe, ObtenerCodigoUsuario());
            var informeActualizado = ObtenerInformeEstacionActual(id);
            var mensajeKey = resultado.Exitoso
                ? "Success"
                : (InformeEstaEnviadoADirdac(informeActualizado) ? "Warning" : "Error");

            TempData[mensajeKey] = resultado.Mensaje;
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_COORD + "," + ROL_COORD_ALIAS + "," + ROL_COORD_GRUPO + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult EnviarACoordinador(int id)
        {
            if (id <= 0) { return new HttpStatusCodeResult(400, "ID inválido."); }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) { return HttpNotFound("Inspección no encontrada."); }

            if (!PuedeAccederInspeccion(inspeccion) && !User.IsInRole(ROL_COORD) && !EsAdmin())
            {
                return new HttpStatusCodeResult(403, "No autorizado para remitir este informe técnico a Coordinación.");
            }

            var informe = ObtenerInformeEstacionActual(id);
            if (informe == null)
            {
                TempData["Error"] = "No se encontró el informe técnico.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            if (!informe.Finalizado)
            {
                TempData["Error"] = "El informe técnico aún no ha sido finalizado en PDF.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            if (!informe.FirmadoInspector)
            {
                TempData["Error"] = "El informe técnico debe estar firmado por el inspector antes de enviarlo a Coordinación.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var usuarioId = ObtenerCodigoUsuario();
            var usuarioActual = ObtenerUsuarioActual();
            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);

            using (var scope = new TransactionScope(TransactionScopeOption.Required))
            {
                _informeDAO.ActualizarEstadoInforme(informe.CodigoInforme, "ENVIADO_A_COORDINADOR", usuarioId);
                new AocrProcesoEstadoDAO().CambiarEstado(
                    inspeccion.CodigoSolicitud,
                    id,
                    AocrEstadosProceso.PendienteRevisionFinalCoordinador,
                    "ENVIO_COORDINACION_FINAL",
                    ROL_COORD,
                    usuarioId,
                    "Informe Técnico firmado remitido formalmente por el Inspector a Coordinación para revisión final y emisión de C&L.");

                if (solicitud != null)
                {
                    _solicitudDAO.CambiarEstado(solicitud.CodigoSolicitud, AocrEstadosProceso.PendienteRevisionFinalCoordinador, usuarioId, "Remitido a revisiÃ³n final de CoordinaciÃ³n.");
                }
                scope.Complete();
            }

            RegistrarAuditoriaInformeDigital(
                id,
                informe.EstadoInforme,
                "ENVIADO_A_COORDINADOR",
                FirstNonEmpty(informe.RutaDocumentoFirmado, informe.RutaPdf, RutaInformeGeneralCompatible(inspeccion)),
                informe.HashDocumento,
                "Informe técnico transferido formalmente a la bandeja de Coordinación para revisión final. IP=" + ObtenerIpCliente(),
                usuarioId,
                usuarioActual,
                "INFORME_TECNICO_REMITIDO_COORDINACION");

            _logger.LogInfo("[GestionInspeccion] Informe técnico remitido a Coordinación. InspeccionId=" + id
                + ", InformeId=" + informe.CodigoInforme
                + ", Usuario=" + usuarioActual);

            TempData["Success"] = "El Informe Técnico ha sido remitido formalmente a Coordinación para revisión final.";
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROL_COORD + "," + ROL_COORD_ALIAS + "," + ROL_COORD_GRUPO + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult CoordinadorAprobar(int id)
        {
            if (id <= 0) { return new HttpStatusCodeResult(400, "ID invÃ¡lido."); }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) { return HttpNotFound("InspecciÃ³n no encontrada."); }

            var informe = ObtenerInformeEstacionActual(id);
            if (informe == null)
            {
                TempData["Error"] = "No se encontrÃ³ el informe tÃ©cnico.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            if (!informe.FirmadoInspector)
            {
                TempData["Error"] = "El informe tÃ©cnico debe estar firmado por el inspector antes de ser remitido por CoordinaciÃ³n.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var usuarioId = ObtenerCodigoUsuario();
            var usuarioActual = ObtenerUsuarioActual();
            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);

            // AC-04: Coordinador aprueba la revisiÃ³n tÃ©cnica final y remite formalmente a DIRCAV para Condiciones y Limitaciones (NO directamente a DIRDAC)
            using (var scope = new TransactionScope(TransactionScopeOption.Required))
            {
                _informeDAO.ActualizarEstadoInforme(informe.CodigoInforme, "APROBADO_COORDINADOR", usuarioId);
                new AocrProcesoEstadoDAO().CambiarEstado(
                    inspeccion.CodigoSolicitud,
                    id,
                    AocrEstadosProceso.ClPendienteDircav,
                    "REVISION_COORDINADOR_DIRCAV",
                    ROL_DIRCAV,
                    usuarioId,
                    "RevisiÃ³n tÃ©cnica final aprobada por CoordinaciÃ³n. Remitido formalmente a DIRCAV para revisiÃ³n y firma de Condiciones y Limitaciones.");

                if (solicitud != null)
                {
                    _solicitudDAO.CambiarEstado(solicitud.CodigoSolicitud, AocrEstadosProceso.ClPendienteDircav, usuarioId, "Remitido a DIRCAV para C&L.");
                }
                scope.Complete();
            }

            RegistrarAuditoriaInformeDigital(
                id,
                informe.EstadoInforme,
                "APROBADO_COORDINADOR_REMITIDO_DIRCAV",
                FirstNonEmpty(informe.RutaDocumentoFirmado, informe.RutaPdf, RutaInformeGeneralCompatible(inspeccion)),
                informe.HashDocumento,
                "CoordinaciÃ³n aprobÃ³ la revisiÃ³n tÃ©cnica y remitiÃ³ el expediente a la bandeja de DIRCAV para Condiciones y Limitaciones. IP=" + ObtenerIpCliente(),
                usuarioId,
                usuarioActual,
                "COORDINACION_REMITIO_DIRCAV");

            _logger.LogInfo("[GestionInspeccion] CoordinaciÃ³n aprobÃ³ informe y remitiÃ³ C&L a DIRCAV. InspeccionId=" + id
                + ", InformeId=" + informe.CodigoInforme
                + ", Usuario=" + usuarioActual);

            TempData["Success"] = "CoordinaciÃ³n aprobÃ³ la revisiÃ³n tÃ©cnica y remitiÃ³ el trÃ¡mite formalmente a DIRCAV para la revisiÃ³n y firma de Condiciones y Limitaciones.";
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROL_COORD + "," + ROL_COORD_ALIAS + "," + ROL_COORD_GRUPO)]
        [ValidateAntiForgeryToken]
        public ActionResult RemitirNcDcav(int codigoNoConformidad = 0, int codigoInforme = 0)
        {
            var rol = ObtenerRolActual();
            var usuarioId = ObtenerCodigoUsuario();
            if (!AocrRolesInstitucionales.EsCoordinador(rol) || usuarioId <= 0)
                return new HttpStatusCodeResult(403, "Solo Coordinación puede remitir la no conformidad.");

            if (codigoNoConformidad == 0 && codigoInforme > 0)
                return RemitirInformeInsatisfactorioDcav(codigoInforme, usuarioId, rol);

            var nc = new NoConformidadDAO().ObtenerPorId(codigoNoConformidad);
            if (nc == null) return HttpNotFound();

            try
            {
                var remitida = new DocumentosFinalesWorkflowDAO().RemitirNoConformidadDcav(nc, usuarioId, rol, ObtenerUrlBaseNc());
                TempData[remitida ? "success" : "Warning"] = remitida
                    ? "No conformidad remitida a DCAV para firma."
                    : "La no conformidad vigente debe estar firmada por el inspector y pendiente de revisión.";
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[NC_DCAV] No se pudo remitir la NC " + codigoNoConformidad + ": " + ex.Message);
                TempData["Error"] = "No se pudo remitir la no conformidad a DCAV.";
            }
            return VolverAlResultadoNc(nc);
        }

        private ActionResult RemitirInformeInsatisfactorioDcav(int codigoInforme, int usuarioId, string rol)
        {
            var informe = new InspeccionInformeDAO().ObtenerPorId(codigoInforme);
            if (informe == null) return HttpNotFound();
            var inspeccion = _inspeccionDAO.ObtenerPorId(informe.CodigoInspeccion);
            if (inspeccion == null) return HttpNotFound();
            if (!PuedeAccederInspeccion(inspeccion)) return new HttpStatusCodeResult(403);

            try
            {
                var evidencia = ObtenerDisponibilidadPdfFirmadoInspectorDireccion(informe);
                if (!evidencia.Disponible)
                    TempData["Warning"] = evidencia.Mensaje;
                else
                {
                    var remitida = new DocumentosFinalesWorkflowDAO().RemitirInformeInsatisfactorioDcav(
                        inspeccion.CodigoSolicitud, informe, usuarioId, rol, ObtenerUrlBaseNc());
                    TempData[remitida ? "success" : "Warning"] = remitida
                        ? "Informe técnico insatisfactorio remitido a DCAV para firma."
                        : "El informe cambió de estado o ya tiene una no conformidad. Revise el expediente.";
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[NC_DCAV] No se pudo remitir el informe " + codigoInforme + ": " + ex.Message);
                TempData["Error"] = "No se pudo remitir el informe a DCAV.";
            }
            return VolverAlResultadoNc(inspeccion.CodigoSolicitud);
        }

        [HttpPost]
        [Authorize(Roles = "DIRCAV,DCAV,DirectorCertificacionesDcav")]
        [ValidateAntiForgeryToken]
        public ActionResult FirmarNcDcav(int codigoNoConformidad, string passwordCertificado)
        {
            var usuarioId = ObtenerCodigoUsuario();
            if (!EsRolDcavSeleccionado() || usuarioId <= 0)
                return new HttpStatusCodeResult(403, "Solo DCAV puede firmar la no conformidad.");

            var nc = new NoConformidadDAO().ObtenerPorId(codigoNoConformidad);
            if (nc == null) return HttpNotFound();
            if (nc.Estado != NoConformidad.PendienteFirmaDcav)
            {
                TempData["Warning"] = "La no conformidad ya no está pendiente de firma de DCAV.";
                return VolverAlResultadoNc(nc);
            }

            var certificado = Request.Files["certificadoDigital"];
            if (!EsCertificadoDigitalValido(certificado, out var mensajeCertificado)
                || string.IsNullOrWhiteSpace(passwordCertificado))
            {
                TempData["Error"] = "Se requiere el certificado digital de DCAV y su contraseña.";
                return VolverAlResultadoNc(nc);
            }

            string rutaFisica = null;
            try
            {
                string rutaOrigen;
                if (string.IsNullOrWhiteSpace(nc.RutaPdfFirmadoInspector))
                {
                    var informe = new InspeccionInformeDAO().ObtenerPorId(nc.CodigoInforme);
                    if (informe == null || !string.Equals(nc.RutaPdf, informe.RutaDocumentoFirmado, StringComparison.Ordinal)
                        || !string.Equals(nc.HashDocumento, informe.HashDocumento, StringComparison.Ordinal))
                    {
                        TempData["Warning"] = "El informe firmado cambió desde su remisión. Revise el expediente.";
                        return VolverAlResultadoNc(nc);
                    }
                    var evidencia = ObtenerDisponibilidadPdfFirmadoInspectorDireccion(informe);
                    rutaOrigen = evidencia.Disponible ? evidencia.RutaFisica : null;
                }
                else
                    rutaOrigen = (DescargarNcSegura(codigoNoConformidad, false) as FilePathResult)?.FileName;

                if (rutaOrigen == null)
                {
                    TempData["Error"] = "El PDF firmado por el inspector no está disponible.";
                    return VolverAlResultadoNc(nc);
                }

                byte[] certificadoBytes;
                using (var ms = new MemoryStream())
                {
                    certificado.InputStream.CopyTo(ms);
                    certificadoBytes = ms.ToArray();
                }

                var usuario = UsuarioDAO.ObtenerPorId(usuarioId);
                var firma = _firmaDigitalService.FirmarPdf(System.IO.File.ReadAllBytes(rutaOrigen),
                    certificadoBytes, passwordCertificado, usuario?.NombreCompleto ?? ObtenerUsuarioActual(),
                    "Firma institucional de la No Conformidad", "Sistema AOCR DGAC", "NC_DCAV");
                if (!firma.Exitoso)
                {
                    TempData["Error"] = firma.Mensaje;
                    return VolverAlResultadoNc(nc);
                }

                var nombrePdf = $"NC_{nc.CodigoNoConformidad}_DCAV_{Guid.NewGuid():N}.pdf";
                var carpetaPdf = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_INFORMES_TECNICOS_FIRMADOS);
                var ruta = ConstruirRutaStorage(CARPETA_STORAGE_INFORMES_TECNICOS_FIRMADOS, nombrePdf);
                Directory.CreateDirectory(carpetaPdf);
                rutaFisica = Path.Combine(carpetaPdf, nombrePdf);
                System.IO.File.WriteAllBytes(rutaFisica, firma.PdfFirmado);
                if (!new DocumentosFinalesWorkflowDAO().FirmarNoConformidadDcav(nc, usuarioId, ObtenerRolActual(),
                    ObtenerUrlBaseNc(), ruta, firma.HashSha256))
                {
                    System.IO.File.Delete(rutaFisica);
                    TempData["Warning"] = "La no conformidad cambió de estado. Revise el expediente antes de volver a firmar.";
                    return VolverAlResultadoNc(nc);
                }

                TempData["success"] = "No conformidad firmada por DCAV y publicada en el expediente del RT.";
            }
            catch (InvalidOperationException ex)
            {
                if (rutaFisica != null) System.IO.File.Delete(rutaFisica);
                TempData["Error"] = ex.Message;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[NC_DCAV] No se pudo registrar la firma de la NC " + codigoNoConformidad + ": " + ex.Message);
                TempData["Error"] = "No se pudo registrar la firma ni la notificación de la no conformidad. Consulte el estado antes de reintentar.";
            }

            return VolverAlResultadoNc(nc);
        }

        private string ObtenerUrlBaseNc()
        {
            return Request?.Url == null ? null : Request.Url.GetLeftPart(UriPartial.Authority) + Url.Content("~/").TrimEnd('/');
        }

        private RedirectResult VolverAlResultadoNc(NoConformidad nc)
        {
            return VolverAlResultadoNc(nc.CodigoSolicitud);
        }

        private RedirectResult VolverAlResultadoNc(int solicitudId)
        {
            return Redirect(Url.Action("Detalle", "SolicitudAOCR", new { id = solicitudId }) + "#hallazgos-inspeccion");
        }

        [HttpPost]
        [Authorize(Roles = ROL_COORD + "," + ROL_COORD_ALIAS + "," + ROL_COORD_GRUPO + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult CoordinadorDevolverNc(int id, string observacionDevolucion)
        {
            if (!AocrRolesInstitucionales.EsCoordinador(ObtenerRolActual()))
                return new HttpStatusCodeResult(403, "Solo Coordinación puede devolver la no conformidad.");
            if (id <= 0) return new HttpStatusCodeResult(400, "ID inválido.");
            
            if (string.IsNullOrWhiteSpace(observacionDevolucion))
            {
                TempData["Error"] = "Debe ingresar una observación para devolver la No Conformidad.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var informe = ObtenerInformeEstacionActual(id);
            if (informe == null) return HttpNotFound("Informe técnico no encontrado.");

            var ncDao = new CapaDatos.DAOs.NoConformidadDAO();
            var nc = ncDao.ObtenerUltimaPorInforme(informe.CodigoInforme);

            if (nc == null || nc.Estado != "FIRMADA_INSPECTOR")
            {
                TempData["Error"] = "La No Conformidad no existe o no puede ser devuelta en este estado.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            if (!ncDao.DevolverAlInspector(nc.CodigoNoConformidad, observacionDevolucion.Trim()))
            {
                TempData["Warning"] = "La no conformidad cambió de estado antes de registrar la devolución.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }
            _informeDAO.RegistrarDevolucionCoordinador(informe.CodigoInforme, observacionDevolucion.Trim(), ObtenerUsuarioActual(), "DEVUELTA_INSPECTOR", ObtenerCodigoUsuario());

            TempData["Warning"] = "La No Conformidad ha sido devuelta al Inspector con sus observaciones.";
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult AceptarSubsanacionNc(int codigoNoConformidad, int codigoInspeccion)
        {
            var ncDao = new CapaDatos.DAOs.NoConformidadDAO();
            var nc = ncDao.ObtenerPorId(codigoNoConformidad);
            var inspeccion = _inspeccionDAO.ObtenerPorId(codigoInspeccion);

            if (nc == null || inspeccion == null || nc.CodigoInspeccion != codigoInspeccion || nc.CodigoSolicitud != inspeccion.CodigoSolicitud)
                return new HttpStatusCodeResult(404,"No existe relación entre la NC y la inspección indicada.");
            if(!PuedeAccederInspeccion(inspeccion))return new HttpStatusCodeResult(403,"No está autorizado para revisar esta subsanación.");
            if ((nc.Estado != "SUBSANADA_RT" && nc.Estado != "EN_REVISION_INSPECTOR") || !string.Equals(nc.TipoRuta,"SIN_INSPECCION",StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "La No Conformidad no existe o no se encuentra en estado de subsanación.";
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            var inspectorId = ObtenerCodigoUsuario();
            if(!ncDao.AceptarSubsanacionDocumentalCompleta(codigoNoConformidad,codigoInspeccion,inspectorId))
                return new HttpStatusCodeResult(409,"No puede cerrar la revisión: existen documentos pendientes, rechazados o sin nueva versión obligatoria.");

            try
            {
                var solicitudReevaluacion = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
                var ciclo = new ReevaluacionInspeccionService().Preparar(
                    codigoInspeccion,
                    codigoNoConformidad,
                    inspectorId,
                    UsaFlujoListaVerificacionOperacionalEae(solicitudReevaluacion));
                _logger.LogInfo("[GATE5] Ciclo de reevaluacion preparado. InspeccionId=" + codigoInspeccion
                    + ", NcId=" + codigoNoConformidad + ", InformeId=" + ciclo.CodigoInforme
                    + ", Ciclo=" + ciclo.CicloEvaluacion + ", Existente=" + ciclo.Existente);
            }
            catch (Exception ex)
            {
                _logger.LogError("[GATE5] No se pudo preparar el ciclo de reevaluacion. InspeccionId="
                    + codigoInspeccion + ", NcId=" + codigoNoConformidad + ", Error=" + ex);
                TempData["Warning"] = "La subsanacion fue aceptada, pero no se pudo preparar el nuevo ciclo de evaluacion: " + ex.Message;
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            NotificacionBL.EnviarNotificacion(inspectorId,
                "Reevaluación técnica pendiente",
                "La subsanación documental fue aceptada. Debe elaborar un nuevo Informe Técnico; el resultado anterior no ha cambiado.",
                "INFO", Url.Action("Detalle", "Inspeccion", new { id = codigoInspeccion }), "INSPECCION", codigoInspeccion, "INSPECCION");
            TempData["Success"] = "Todos los documentos fueron aceptados. La NC queda en SUBSANACION_ACEPTADA y debe registrar un nuevo informe técnico. El resultado no cambió automáticamente.";
            return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult RevisarDocumentoSubsanado(int codigoNoConformidad, int codigoInspeccion,
            int codigoDocumento, string decision, string comentario, bool evidenciaNc = false)
        {
            var ncDao = new NoConformidadDAO();
            var nc = ncDao.ObtenerPorId(codigoNoConformidad);
            var inspeccion = _inspeccionDAO.ObtenerPorId(codigoInspeccion);
            if (nc == null || inspeccion == null || nc.CodigoInspeccion != codigoInspeccion || nc.CodigoSolicitud != inspeccion.CodigoSolicitud)
                return new HttpStatusCodeResult(404, "No existe relación entre la NC, inspección y documento.");
            if (!PuedeAccederInspeccion(inspeccion)) return new HttpStatusCodeResult(403);

            var aceptar = string.Equals(decision, "ACEPTAR", StringComparison.OrdinalIgnoreCase);
            var rechazar = string.Equals(decision, "RECHAZAR", StringComparison.OrdinalIgnoreCase);
            if (!aceptar && !rechazar) return new HttpStatusCodeResult(400, "Decisión inválida.");
            if (rechazar && string.IsNullOrWhiteSpace(comentario))
            {
                TempData["Error"] = "El comentario es obligatorio al rechazar una subsanación.";
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            if (!ncDao.RegistrarDecisionDocumentoSubsanado(codigoNoConformidad, codigoDocumento, aceptar,
                comentario, ObtenerCodigoUsuario(), evidenciaNc))
                return new HttpStatusCodeResult(409, "El documento o la NC cambiaron de estado antes de registrar la decisión.");

            if (rechazar)
            {
                var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
                if (solicitud != null && solicitud.CodigoUsuario > 0)
                    NotificacionBL.EnviarNotificacion(solicitud.CodigoUsuario,
                        "Documento de subsanación rechazado", comentario.Trim(), "WARNING",
                        Url.Action("Subsanar", "SolicitudAOCR", new { id = solicitud.CodigoSolicitud, codigoNoConformidad }),
                        "NO_CONFORMIDAD", codigoNoConformidad, "NO_CONFORMIDAD");
                TempData["Warning"] = "Documento rechazado. El RT fue notificado y puede cargar una nueva versión.";
            }
            else TempData["Success"] = "Documento aceptado. Esto no modifica el resultado de la inspección.";
            return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult DevolverSubsanacionNc(int codigoNoConformidad, int codigoInspeccion, string observacionDevolucion)
        {
            if (string.IsNullOrWhiteSpace(observacionDevolucion))
            {
                TempData["Error"] = "Debe ingresar una observación para devolver la subsanación.";
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            var ncDao = new CapaDatos.DAOs.NoConformidadDAO();
            var nc = ncDao.ObtenerPorId(codigoNoConformidad);
            var inspeccion=_inspeccionDAO.ObtenerPorId(codigoInspeccion);

            if(nc==null||inspeccion==null||nc.CodigoInspeccion!=codigoInspeccion||nc.CodigoSolicitud!=inspeccion.CodigoSolicitud)return new HttpStatusCodeResult(404,"No existe relación entre la NC y la inspección indicada.");
            if(!PuedeAccederInspeccion(inspeccion))return new HttpStatusCodeResult(403,"No está autorizado para revisar esta subsanación.");
            if (nc.Estado != "SUBSANADA_RT" || !string.Equals(nc.TipoRuta,"SIN_INSPECCION",StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "La No Conformidad no existe o no se encuentra en estado de subsanación.";
                return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
            }

            if(ncDao.DevolverSubsanacionComoNuevaVersion(codigoNoConformidad,observacionDevolucion)==null)return new HttpStatusCodeResult(409,"La NC cambió de estado antes de ser devuelta.");

            TempData["Warning"] = "La subsanación ha sido devuelta al Representante Técnico.";
            return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
        }

        [HttpGet]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        public ActionResult DescargarNcInspector(int codigoNoConformidad)
        {
            return DescargarNcSegura(codigoNoConformidad, false);
        }

        [HttpGet]
        [Authorize(Roles = ROL_COORD + "," + ROL_COORD_ALIAS + "," + ROL_COORD_GRUPO + "," + ROL_ADMIN + ",DIRCAV,DCAV,DirectorCertificacionesDcav")]
        public ActionResult DescargarNcCoordinador(int codigoNoConformidad)
        {
            return DescargarNcSegura(codigoNoConformidad, true);
        }

        private ActionResult DescargarNcSegura(int codigoNoConformidad, bool preferirFirmaCoordinador)
        {
            var nc = new NoConformidadDAO().ObtenerPorId(codigoNoConformidad);
            if (nc == null) return HttpNotFound();
            var inspeccion = _inspeccionDAO.ObtenerPorId(nc.CodigoInspeccion);
            if (inspeccion == null || inspeccion.CodigoSolicitud != nc.CodigoSolicitud) return new HttpStatusCodeResult(403);
            if (!PuedeAccederInspeccion(inspeccion) && !EsRolDcavSeleccionado()) return new HttpStatusCodeResult(403);
            var ruta = preferirFirmaCoordinador
                ? FirstNonEmpty(nc.RutaPdfFirmadoDcav, nc.RutaPdfFirmadoCoordinador, nc.RutaPdfFirmadoInspector, nc.RutaPdf)
                : FirstNonEmpty(nc.RutaPdfFirmadoInspector, nc.RutaPdf);
            var raices = CapaNegocio.Helpers.FileStorageHelper.GetAllowedStorageRoots()
                .Concat(new[] { Server.MapPath("~/Files/Informes") });
            var servicio = new DocumentoSeguroService(raices,
                evento => System.Diagnostics.Trace.TraceInformation("[GATE7] " + evento + ";Usuario=" + ObtenerCodigoUsuario()));
            var archivo = servicio.Resolver(nc.CodigoNoConformidad, nc.CodigoSolicitud, inspeccion.CodigoSolicitud,
                ruta, "No_Conformidad_" + nc.CodigoNoConformidad + ".pdf",
                valor => valor.StartsWith("/Files/Informes/", StringComparison.OrdinalIgnoreCase)
                    ? Server.MapPath("~" + valor) : CapaNegocio.Helpers.FileStorageHelper.ResolvePhysicalPath(valor));
            if (!archivo.EsValido) return archivo.Error == DocumentoSeguroError.NoEncontrado || archivo.Error == DocumentoSeguroError.Vacio
                ? (ActionResult)HttpNotFound(archivo.MensajePublico) : new HttpStatusCodeResult(403, archivo.MensajePublico);
            return File(archivo.RutaFisica, archivo.Mime, archivo.NombreDescarga);
        }

        [HttpGet]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        public ActionResult DescargarSubsanacionNc(int codigoNoConformidad,int codigoInspeccion)
        {
            var nc=new NoConformidadDAO().ObtenerPorId(codigoNoConformidad);var inspeccion=_inspeccionDAO.ObtenerPorId(codigoInspeccion);
            if(nc==null||inspeccion==null||nc.CodigoInspeccion!=codigoInspeccion)return HttpNotFound();
            if(!PuedeAccederInspeccion(inspeccion))return new HttpStatusCodeResult(403);
            var seguro=new DocumentoSeguroService(CapaNegocio.Helpers.FileStorageHelper.GetAllowedStorageRoots(),
                evento=>System.Diagnostics.Trace.TraceInformation("[GATE7] "+evento+";Inspector="+ObtenerCodigoUsuario()));
            var archivo=seguro.Resolver(nc.CodigoNoConformidad,nc.CodigoSolicitud,inspeccion.CodigoSolicitud,
                nc.RutaPdfSubsanacionRt,"Subsanacion_NC_"+nc.CodigoNoConformidad+".pdf",Server.MapPath);
            if(!archivo.EsValido)return archivo.Error==DocumentoSeguroError.NoEncontrado||archivo.Error==DocumentoSeguroError.Vacio? (ActionResult)HttpNotFound(archivo.MensajePublico):new HttpStatusCodeResult(403,archivo.MensajePublico);
            return File(archivo.RutaFisica,archivo.Mime,archivo.NombreDescarga);
        }

        [HttpPost]
        [Authorize(Roles = ROL_COORD + "," + ROL_COORD_ALIAS + "," + ROL_COORD_GRUPO + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult CoordinadorDevolver(int id, string observacionDevolucion)
        {
            if (id <= 0) { return new HttpStatusCodeResult(400, "ID inválido."); }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) { return HttpNotFound("Inspección no encontrada."); }

            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            if (UsaFlujoListaVerificacionOperacionalEae(solicitud))
            {
                TempData["Error"] = "El flujo EAE no utiliza devoluciones de Coordinación para el informe técnico.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var informe = ObtenerInformeEstacionActual(id);
            if (informe == null)
            {
                TempData["Error"] = "No se encontró el informe técnico.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            if (!string.Equals(informe.EstadoInforme, "ENVIADO_A_COORDINADOR", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Warning"] = "El informe no se encuentra en bandeja de revisión de Coordinación.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            if (string.IsNullOrWhiteSpace(observacionDevolucion))
            {
                TempData["Error"] = "Debe ingresar los argumentos de devolución.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var usuarioId = ObtenerCodigoUsuario();
            var usuarioActual = ObtenerUsuarioActual();

            _informeDAO.RegistrarDevolucionCoordinador(informe.CodigoInforme, observacionDevolucion.Trim(), usuarioActual, "DEVUELTO_COORDINADOR", usuarioId);

            RegistrarAuditoriaInformeDigital(id,
                "ENVIADO_A_COORDINADOR", "DEVUELTO_COORDINADOR", null, null,
                string.Format("Informe devuelto por coordinador ({0}). Argumentos: {1}. IP={2}", usuarioActual, observacionDevolucion.Trim(), ObtenerIpCliente()),
                usuarioId, usuarioActual, "DEVOLUCION_COORDINADOR");

            _logger.LogInfo("[GestionInspeccion] Informe devuelto por coordinador. InspeccionId=" + id
                + ", InformeId=" + informe.CodigoInforme
                + ", Usuario=" + usuarioActual
                + ", Observacion=" + observacionDevolucion.Trim());

            TempData["Warning"] = "Informe técnico devuelto al inspector con argumentos del coordinador.";
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROLES_FIRMA_DIRDAC)]
        [ValidateAntiForgeryToken]
        public ActionResult FirmarInformeDirdac(int id, string passwordCertificado)
        {
            TempData["Error"] = "La firma digital de Dirección / Jefatura ya no aplica en esta etapa. Use el flujo de aprobación o devolución.";
            var informe = ObtenerInformeEstacionActual(id);
            return informe != null
                ? RedirectToAction("RevisionDireccion", new { codigoInforme = informe.CodigoInforme })
                : RedirectToAction("PendientesDireccion");
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "AprobarDecisionFinalDireccion", CodigoInformeParameter = "codigoInforme")]
        [AocrAuthorize(Roles = ROLES_ACCESO_DECISION_INSTITUCIONAL_FINAL)]
        [ValidateAntiForgeryToken]
        public ActionResult AprobarDecisionFinalDireccion(int codigoInforme, string observacionDireccion)
        {
            var informe = _informeDAO.ObtenerPorId(codigoInforme);
            if (informe == null)
            {
                return HttpNotFound("Informe técnico no encontrado.");
            }

            return AprobarInformeInstitucional(informe.CodigoInspeccion, observacionDireccion, informe);
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "DevolverDecisionFinalDireccion", CodigoInformeParameter = "codigoInforme")]
        [AocrAuthorize(Roles = ROLES_ACCESO_DECISION_INSTITUCIONAL_FINAL)]
        [ValidateAntiForgeryToken]
        public ActionResult DevolverDecisionFinalDireccion(int codigoInforme, string observacionDireccion)
        {
            var informe = _informeDAO.ObtenerPorId(codigoInforme);
            if (informe == null)
            {
                return HttpNotFound("Informe técnico no encontrado.");
            }

            return DireccionDevolver(informe.CodigoInspeccion, observacionDireccion);
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "FirmarDireccion", CodigoInformeParameter = "codigoInforme")]
        [AocrAuthorize(Roles = ROLES_ACCESO_DECISION_INSTITUCIONAL_FINAL)]
        [ValidateAntiForgeryToken]
        public ActionResult FirmarDireccion(int codigoInforme, string passwordCertificado)
        {
            var informe = _informeDAO.ObtenerPorId(codigoInforme);
            if (informe == null)
            {
                return HttpNotFound("Informe técnico no encontrado.");
            }

            return FirmarInformeDirdac(informe.CodigoInspeccion, passwordCertificado);
        }

        [HttpPost]
        [AocrAuthorize(Roles = ROLES_ACCESO_DECISION_INSTITUCIONAL_FINAL)]
        [ValidateAntiForgeryToken]
        public ActionResult DireccionAprobar(int id, string observacionDireccion = null)
        {
            return AprobarInformeInstitucional(id, observacionDireccion);
        }

        private ActionResult AprobarInformeInstitucional(int id, string observacionDireccion, InspeccionInformeTecnico informeSeleccionado = null)
        {
            if (id <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            var informe = informeSeleccionado ?? ObtenerInformeEstacionActual(id);
            if (informe == null)
            {
                TempData["Error"] = "No se encontró el informe técnico.";
                return RedirectToAction("PendientesDireccion");
            }

            var respuestaPermiso = ValidarPermisoDecisionInstitucionalFinal(inspeccion, informe, "DireccionAprobar");
            if (respuestaPermiso != null)
            {
                return respuestaPermiso;
            }

            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);

            if (!AocrFlujoValidacionService.EsEstadoPendienteAprobacionDcav(informe.EstadoInforme))
            {
                TempData["Warning"] = "El informe no se encuentra en bandeja de revisión de Dirección / Jefatura.";
                return RedirectToAction("RevisionDireccion", new { codigoInforme = informe.CodigoInforme });
            }

            if (informe.FirmadoDirdac || string.Equals(informe.EstadoInforme, "APROBADO_DIRECCION", StringComparison.OrdinalIgnoreCase) || informe.NotificadoRt)
            {
                TempData["Warning"] = "El informe ya fue aprobado por Dirección / Jefatura.";
                return RedirectToAction("RevisionDireccion", new { codigoInforme = informe.CodigoInforme });
            }

            var disponibilidadPdfFirmadoInspector = ObtenerDisponibilidadPdfFirmadoInspectorDireccion(informe);
            if (!disponibilidadPdfFirmadoInspector.Disponible)
            {
                _logger.LogWarning("[INFORME_TECNICO][REV_DIR_APROBAR_BLOQUEADO_PDF] InformeTecnicoId=" + informe.CodigoInforme
                    + ", InspeccionId=" + id
                    + ", Motivo=" + (disponibilidadPdfFirmadoInspector.Mensaje ?? string.Empty)
                    + ", RutaDocumentoFirmado=" + (informe.RutaDocumentoFirmado ?? string.Empty));
                TempData["Error"] = string.IsNullOrWhiteSpace(disponibilidadPdfFirmadoInspector.Mensaje)
                    ? "No se puede aprobar el informe porque el PDF firmado por Inspector no esta disponible."
                    : disponibilidadPdfFirmadoInspector.Mensaje;
                return RedirectToAction("RevisionDireccion", new { codigoInforme = informe.CodigoInforme });
            }

            var usuarioId = ObtenerCodigoUsuario();
            var usuarioActual = ObtenerUsuarioActual();
            var estadoAnterior = FirstNonEmpty(informe.EstadoInforme, "ENVIADO_A_DIRDAC");
            var observacionAprobacion = string.IsNullOrWhiteSpace(observacionDireccion) ? string.Empty : observacionDireccion.Trim();
            try
            {
                if (new DocumentosFinalesWorkflowDAO().AprobarInformeDePaqueteEnFirma(inspeccion.CodigoSolicitud, id,
                    informe.CodigoInforme, usuarioId, ObtenerRolActual(), usuarioActual, observacionAprobacion))
                {
                    SidebarMenuBuilder.InvalidarContadores(Session);
                    var validacion = new AocrFlujoValidacionService();
                    var siguiente = validacion.ObtenerSiguienteInformePendienteDcav(inspeccion.CodigoSolicitud, informe.CodigoInforme);
                    if (siguiente != null)
                    {
                        TempData["Success"] = "Revisión de la estación registrada.";
                        return RedirectToAction("RevisionDireccion", new { codigoInforme = siguiente.CodigoInforme, estacionId = siguiente.EstacionId });
                    }

                    if (validacion.PuedePrepararDocumentosFinales(inspeccion.CodigoSolicitud, out var motivo, requiereAprobacion: true))
                    {
                        TempData["FirmaAocrMensaje"] = "Se completó la revisión de todas las estaciones.";
                        TempData["FirmaAocrMensajeOk"] = true;
                        return RedirectToAction("Index", "FirmaAocr", new { solicitudId = inspeccion.CodigoSolicitud });
                    }

                    TempData["Warning"] = motivo;
                    return RedirectToAction("Detalle", "Dircav", new { id = inspeccion.CodigoSolicitud });
                }
            }
            catch (InvalidOperationException ex)
            {
                TempData["Warning"] = ex.Message;
                return RedirectToAction("RevisionDireccion", new { codigoInforme = informe.CodigoInforme });
            }
            ResultadoOperacion resultadoSincronizacionAocr;

            using (var scope = new TransactionScope(TransactionScopeOption.Required))
            {
                _informeDAO.RegistrarAprobacionDireccion(informe.CodigoInforme,DateTime.Now,usuarioActual,"INFORME_TECNICO_APROBADO_DIRDAC",usuarioId);
                new AocrProcesoEstadoDAO().CambiarEstado(
                    solicitud != null ? solicitud.CodigoSolicitud : inspeccion.CodigoSolicitud,id,
                    AocrEstadosProceso.InformeTecnicoAprobadoDirdac,"APROBACION_INFORME_DIRDAC",ROL_INSPECTOR,usuarioId,observacionAprobacion);
                var informeAprobadoTransaccion = _informeDAO.ObtenerPorId(informe.CodigoInforme) ?? informe;
                resultadoSincronizacionAocr = SincronizarSolicitudAocrTrasFirmaFinal(inspeccion, solicitud, informeAprobadoTransaccion, usuarioId, usuarioActual);
                if (!resultadoSincronizacionAocr.Exitoso)
                    throw new InvalidOperationException(FirstNonEmpty(resultadoSincronizacionAocr.Mensaje, "No se pudo habilitar la generacion de documentos finales."));
                new AocrProcesoEstadoDAO().CambiarEstado(
                    solicitud != null ? solicitud.CodigoSolicitud : inspeccion.CodigoSolicitud,
                    id,
                    AocrEstadosProceso.DocumentosFinalesPorGenerar,
                    "GENERACION_DOCUMENTOS_FINALES",
                    ROL_INSPECTOR,
                    usuarioId,
                    "Informe Tecnico aprobado por DIRDAC. Ambos documentos finales habilitados para el Inspector asignado.");
                scope.Complete();
            }

            RegistrarAuditoriaInformeDigital(
                id,
                estadoAnterior,
                "APROBADO_DIRECCION",
                null,
                null,
                string.Format("Informe aprobado por DIRDAC / Dirección - Jefatura ({0}). Observación institucional: {1}. Se habilita la generación AOCR. IP={2}", usuarioActual, string.IsNullOrWhiteSpace(observacionAprobacion) ? "Sin observación" : observacionAprobacion, ObtenerIpCliente()),
                usuarioId,
                usuarioActual,
                "INFORME_TECNICO_APROBADO_DIRECCION");

            _logger.LogInfo("[GestionInspeccion] Informe aprobado por Dirección / Jefatura. InspeccionId=" + id
                + ", InformeId=" + informe.CodigoInforme
                + ", Usuario=" + usuarioActual);

            _logger.LogInfo("[INFTEC_DIR][APROBAR_OK] InformeId=" + informe.CodigoInforme
                + "; InspeccionId=" + id
                + "; SolicitudId=" + (solicitud != null ? solicitud.CodigoSolicitud : inspeccion.CodigoSolicitud)
                + "; EstadoNuevo=APROBADO_DIRECCION"
                + "; Usuario=" + usuarioActual
                + ";");

            SidebarMenuBuilder.InvalidarContadores(Session);
            TempData[resultadoSincronizacionAocr.Exitoso ? "Success" : "Warning"] = FirstNonEmpty(
                resultadoSincronizacionAocr.Mensaje,
                resultadoSincronizacionAocr.Exitoso
                    ? "DIRDAC / Dirección - Jefatura aprobó el informe y la AOCR quedó habilitada para generación."
                    : "DIRDAC / Dirección - Jefatura aprobó el informe, pero no fue posible habilitar la AOCR automáticamente.");
            return RedirectToAction("PendientesDireccion");
        }

        [HttpPost]
        [AocrAuthorize(Roles = ROLES_ACCESO_DECISION_INSTITUCIONAL_FINAL)]
        [ValidateAntiForgeryToken]
        public ActionResult ReenviarNotificacionRt(int id)
        {
            if (id <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            var informe = ObtenerInformeEstacionActual(id);
            if (informe == null)
            {
                TempData["Error"] = "No se encontró el informe técnico.";
                return RedirectToAction("PendientesDireccion");
            }

            var respuestaPermiso = ValidarPermisoDecisionInstitucionalFinal(inspeccion, informe, "ReenviarNotificacionRt");
            if (respuestaPermiso != null)
            {
                return respuestaPermiso;
            }

            var estadoInforme = (informe.EstadoInforme ?? string.Empty).Trim();
            if (!string.Equals(estadoInforme, "APROBADO_DIRECCION", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(estadoInforme, "FIRMADO_FINAL", StringComparison.OrdinalIgnoreCase)
                && !informe.FirmadoDirdac)
            {
                TempData["Warning"] = "La notificación al RT solo puede reenviarse cuando el informe ya cuenta con decisión institucional final.";
                return RedirectToAction("RevisionDireccion", new { codigoInforme = informe.CodigoInforme });
            }

            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            var usuarioId = ObtenerCodigoUsuario();
            var usuarioActual = ObtenerUsuarioActual();
            var resultado = NotificarResultadoInformeTecnicoAlRtDesdeDireccion(inspeccion, solicitud, informe, usuarioId, usuarioActual, true);

            TempData[resultado.Exitoso ? "Success" : "Warning"] = FirstNonEmpty(
                resultado.Mensaje,
                resultado.Exitoso
                    ? "Se reencoló correctamente la notificación final al RT."
                    : "No fue posible reenviar la notificación final al RT.");
            return RedirectToAction("RevisionDireccion", new { codigoInforme = informe.CodigoInforme });
        }

        [HttpPost]
        [AocrAuthorize(Roles = ROLES_ACCESO_DECISION_INSTITUCIONAL_FINAL)]
        [ValidateAntiForgeryToken]
        public ActionResult DireccionDevolver(int id, string observacionRechazo)
        {
            if (id <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            var informe = ObtenerInformeEstacionActual(id);
            if (informe == null)
            {
                TempData["Error"] = "No se encontró el informe técnico.";
                return RedirectToAction("PendientesDireccion");
            }

            var respuestaPermiso = ValidarPermisoDecisionInstitucionalFinal(inspeccion, informe, "DireccionDevolver");
            if (respuestaPermiso != null)
            {
                return respuestaPermiso;
            }

            if (!new[] { AocrEstadosProceso.PendienteRevisionInformeDirdac, AocrEstadosProceso.PendienteRevisionInformeDcav }.Contains(InformeTecnicoEstadosInstitucionales.NormalizarToken(informe.EstadoInforme)))
            {
                TempData["Warning"] = "El informe no se encuentra en bandeja de revisión de Dirección / Jefatura.";
                return RedirectToAction("RevisionDireccion", new { codigoInforme = informe.CodigoInforme });
            }

            if (string.IsNullOrWhiteSpace(observacionRechazo))
            {
                TempData["Error"] = "Debe ingresar una observación para devolver el informe.";
                return RedirectToAction("RevisionDireccion", new { codigoInforme = informe.CodigoInforme });
            }

            var usuarioId = ObtenerCodigoUsuario();
            var usuarioActual = ObtenerUsuarioActual();
            var observacion = observacionRechazo.Trim();

            using (var scope = new TransactionScope(TransactionScopeOption.Required))
            {
                _informeDAO.RegistrarDevolucionCoordinador(informe.CodigoInforme,observacion,usuarioActual,AocrEstadosProceso.InformeTecnicoDevueltoInspector,usuarioId);
                new AocrProcesoEstadoDAO().CambiarEstado(
                    inspeccion.CodigoSolicitud,id,AocrEstadosProceso.InformeTecnicoDevueltoInspector,
                    "CORRECCION_INFORME_INSPECTOR",ROL_INSPECTOR,usuarioId,observacion);
                scope.Complete();
            }

            RegistrarAuditoriaInformeDigital(
                id,
                FirstNonEmpty(informe.EstadoInforme, "ENVIADO_A_DIRDAC"),
                AocrEstadosProceso.InformeTecnicoDevueltoInspector,
                null,
                null,
                string.Format("Informe devuelto por Dirección / Jefatura ({0}). Observación: {1}. IP={2}", usuarioActual, observacion, ObtenerIpCliente()),
                usuarioId,
                usuarioActual,
                AocrEstadosProceso.InformeTecnicoDevueltoInspector);

            _logger.LogInfo("[GestionInspeccion] Informe devuelto por Dirección / Jefatura. InspeccionId=" + id
                + ", InformeId=" + informe.CodigoInforme
                + ", Usuario=" + usuarioActual
                + ", Observacion=" + observacion);

            TempData["Warning"] = "Dirección / Jefatura devolvió el informe técnico al inspector para correcciones.";
            return RedirectToAction("RevisionDireccion", new { codigoInforme = informe.CodigoInforme });
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "RechazarInformeDirdac", CodigoInspeccionParameter = "id")]
        [AocrAuthorize(Roles = ROLES_ACCESO_DECISION_INSTITUCIONAL_FINAL)]
        [ValidateAntiForgeryToken]
        public ActionResult RechazarInformeDirdac(int id, string observacionRechazo)
        {
            // Compatibilidad con formularios antiguos.
            return DireccionDevolver(id, observacionRechazo);
        }

        // ============================================================
        // ✅✅✅ SUBIR INFORME - SEGURO (PDF)
        // ============================================================
        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "SubirInforme", CodigoInspeccionParameter = "id")]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult SubirInforme(int id)
        {
            if (id <= 0) return new HttpStatusCodeResult(400, "ID inválido.");

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");

            if (!PuedeAccederInspeccion(inspeccion))
                return new HttpStatusCodeResult(403, "No autorizado para subir informe.");

            if (!InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            HttpPostedFileBase archivo = Request.Files["Informe"];
            if (archivo == null || archivo.ContentLength <= 0)
            {
                TempData["Error"] = "No se recibió ningún archivo.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            if (archivo.ContentLength > MAX_PDF_BYTES)
            {
                TempData["Error"] = "El archivo supera el tamaño permitido (10 MB).";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            if (!archivo.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Solo se permiten archivos PDF (.pdf).";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            if (!TieneFirmaPdf(archivo))
            {
                TempData["Error"] = "El archivo no parece un PDF válido (firma).";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var options = new FileUploadOptions
            {
                BasePath = FileStorageHelper.GetPhysicalBasePath(CARPETA_VIRTUAL_INFORMES),
                Subfolder = string.Empty,
                AllowedExtensions = new[] { ".pdf" },
                AllowedContentTypes = new[] { "application/pdf" },
                MaxSizeMb = 10,
                ValidateMagicBytes = true
            };

            string error;
            FileUploadResult result;
            if (!FileUploadService.TrySave(archivo, options, out result, out error))
            {
                TempData["Error"] = error ?? "No se pudo guardar el archivo.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            string rutaRelativa = CARPETA_VIRTUAL_INFORMES + "/" + result.StoredName;
            int codigoUsuario = ObtenerCodigoUsuario();

            bool ok = _inspeccionBL.GuardarInforme(id, rutaRelativa, codigoUsuario);

            TempData[ok ? "Success" : "Error"] = ok
                ? "Informe cargado y asociado correctamente."
                : "El PDF se guardó, pero no se pudo asociar en base de datos.";

            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        // ============================================================
        // ✅ REGISTRAR HALLAZGO
        // ============================================================
        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult RegistrarHallazgo(Hallazgo h)
        {
            if (h == null || h.CodigoInspeccion <= 0)
                return RedirectToAction("Index");

            var detalle = new { id = h.CodigoInspeccion, estacionId = EstacionNavegacion() };
            if (!ModelState.IsValid)
                return RedirectToAction("Detalle", detalle);

            var inspeccion = _inspeccionDAO.ObtenerPorId(h.CodigoInspeccion);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");

            if (!PuedeAccederInspeccion(inspeccion))
                return new HttpStatusCodeResult(403, "No autorizado para registrar hallazgos.");

            if (!InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                return RedirectToAction("Detalle", detalle);
            }

            var codigoUsuario = ObtenerCodigoUsuario();
            string usuarioNombre = User?.Identity?.Name ?? codigoUsuario.ToString();

            // ✅ HallazgoBL.Crear devuelve int (según tu BL)
            int idHallazgo = _hallazgoBL.Crear(h, usuarioNombre);
            bool ok = idHallazgo > 0;

            TempData[ok ? "Success" : "Error"] = ok
                ? "Hallazgo registrado correctamente."
                : "Error al registrar hallazgo.";

            return RedirectToAction("Detalle", detalle);
        }

        // ============================================================
        // ✅ CERRAR INSPECCIÓN
        // ============================================================
        [HttpPost]
        [Authorize(Roles = ROL_JEFATURA + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult Cerrar(int id, string resultado)
        {
            if (id <= 0) return new HttpStatusCodeResult(400, "ID inválido.");

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");

            try
            {
                var codigoUsuario = ObtenerCodigoUsuario();
                bool ok = _inspeccionBL.CerrarInspeccion(id, resultado, codigoUsuario);

                TempData[ok ? "Success" : "Error"] = ok
                    ? "Inspección cerrada correctamente."
                    : "No se pudo cerrar la inspección.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
            }

            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        // ============================================================
        // ✅✅✅ PLANIFICACIÓN (GET ÚNICO)
        // ============================================================
        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult DevolverOrdenAFinanciero(int id, int ordenId, string motivo)
        {
            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) return HttpNotFound();
            if (!PuedeAccederInspeccion(inspeccion)) return new HttpStatusCodeResult(403);
            try
            {
                new OrdenRecaudacionDAO().DevolverOrdenAFinanciero(ordenId, inspeccion.CodigoSolicitud, ObtenerCodigoUsuario(), motivo);
                try
                {
                    var solicitud = new SolicitudAOCRDAO().ObtenerPorId(inspeccion.CodigoSolicitud);
                    new SolicitudAocrCorreoService().NotificarEvento(solicitud, "ORDEN_DEVUELTA_FINANCIERO", motivo);
                    foreach (var usuario in (UsuarioDAO.ListarPorRol("Financiero") ?? new List<Usuario>())
                        .Concat(UsuarioDAO.ListarPorRol("CoordinadorFinanciero") ?? new List<Usuario>())
                        .Where(u => u != null && u.Activo).GroupBy(u => u.Id).Select(g => g.First()))
                        NotificacionBL.EnviarNotificacion(usuario.Id, "Orden devuelta para corrección financiera", motivo, "INFO",
                            Url.Action("CorregirOrden", "Financiero", new { id = ordenId }), "AOCR", inspeccion.CodigoSolicitud, "SOLICITUD_AOCR");
                }
                catch (Exception exNotificacion) { _logger.LogWarning("Orden devuelta, notificación financiera pendiente: " + exNotificacion.Message); }
                TempData["Success"] = "Orden devuelta a Financiero. El expediente queda pendiente de corrección y nueva validación.";
            }
            catch (Exception ex) { TempData["Error"] = ex.Message; }
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpGet]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_COORD + "," + ROL_COORD_GRUPO + "," + ROL_ADMIN)]
        public ActionResult Planificacion(int id)
        {
            if (id <= 0) return new HttpStatusCodeResult(400, "ID inválido.");

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");

            if (!PuedeAccederInspeccion(inspeccion))
                return new HttpStatusCodeResult(403, "No autorizado para planificar esta inspección.");

            if (!_revisionDocumentalService.PuedeRegistrarPlanificacionDocumental(inspeccion.CodigoSolicitud))
                return new HttpStatusCodeResult(409, "Debe guardar la revisión documental con todos los documentos vigentes aceptados antes de registrar las fechas por estación.");

            CargarNumerosVisiblesInspeccion(inspeccion);

            var estacionService = new CapaNegocio.Services.SolicitudEstacionService();
            var solicitud = inspeccion.CodigoSolicitud > 0
                ? new SolicitudAOCRDAO().ObtenerPorId(inspeccion.CodigoSolicitud)
                : null;
            ViewBag.EstacionesPlanificacion = estacionService.ObtenerEstacionesPorSolicitud(
                inspeccion.CodigoSolicitud,
                solicitud,
                new[] { inspeccion });

            return View("~/Views/Inspeccion/Planificacion.cshtml", inspeccion);
        }

        // ============================================================
        // ✅✅✅ PLANIFICACIÓN (POST ÚNICO)
        // ============================================================
        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_COORD + "," + ROL_COORD_GRUPO + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult Planificacion(
            int codigoInspeccion,
            DateTime? fechaInspeccion,
            TimeSpan? horaInicio,
            int? duracionEstimada,
            string ubicacion,
            string latitud,
            string longitud,
            string tipoInspeccion,
            string alcance,
            string equiposNecesarios,
            string contactoSitio,
            string telefonoContacto,
            string observaciones,
            List<SolicitudEstacionInspeccionItemVM> estaciones = null)
        {
            if (codigoInspeccion <= 0)
                return new HttpStatusCodeResult(400, "ID de inspección inválido.");

            var inspeccion = _inspeccionDAO.ObtenerPorId(codigoInspeccion);
            if (inspeccion == null)
            {
                TempData["Error"] = "No se encontró la inspección.";
                return RedirectToAction("Index");
            }

            if (!PuedeAccederInspeccion(inspeccion))
                return new HttpStatusCodeResult(403, "No autorizado para planificar esta inspección.");

            if (!_revisionDocumentalService.PuedeRegistrarPlanificacionDocumental(inspeccion.CodigoSolicitud))
                return new HttpStatusCodeResult(409, "Debe guardar la revisión documental con todos los documentos vigentes aceptados antes de registrar las fechas por estación.");

            inspeccion.FechaProgramada = fechaInspeccion ?? inspeccion.FechaProgramada;
            inspeccion.HoraProgramada = horaInicio ?? inspeccion.HoraProgramada;
            inspeccion.DuracionEstimada = duracionEstimada ?? inspeccion.DuracionEstimada;

            if (ubicacion != null) inspeccion.Lugar = ubicacion;
            if (latitud != null) inspeccion.Latitud = latitud;
            if (longitud != null) inspeccion.Longitud = longitud;

            if (tipoInspeccion != null) inspeccion.Tipo = tipoInspeccion;
            inspeccion.ObservacionesGenerales = observaciones;
            if (alcance != null) inspeccion.HallazgosPrincipales = alcance;

            if (!string.IsNullOrWhiteSpace(contactoSitio) || !string.IsNullOrWhiteSpace(telefonoContacto))
            {
                var contactoActualizado = $"Contacto de planificacion: {contactoSitio} - Tel: {telefonoContacto}.";
                if ((inspeccion.Comentarios ?? string.Empty).IndexOf(contactoActualizado, StringComparison.Ordinal) < 0)
                    inspeccion.Comentarios = ((inspeccion.Comentarios ?? string.Empty) + "\n" + contactoActualizado).Trim();
            }

            inspeccion.Estado = EstadosInspeccion.VERIFICACION_SOLICITUD;

            int usuarioId = ObtenerCodigoUsuario();
            inspeccion.UpdatedAt = DateTime.Now;
            inspeccion.UpdatedBy = usuarioId;

            // La planificación y sus fechas se confirman o revierten juntas.
            try
            {
                using (var scope = new TransactionScope(TransactionScopeOption.Required))
                {
                    var estacionService = new CapaNegocio.Services.SolicitudEstacionService();
                    var solicitud = new SolicitudAOCRDAO().ObtenerPorId(inspeccion.CodigoSolicitud);
                    var existentes = estacionService.ObtenerEstacionesPorSolicitud(inspeccion.CodigoSolicitud, solicitud, new[] { inspeccion });
                    var mapaExistentes = existentes.ToDictionary(e => (e.EstacionCodigo ?? string.Empty).Trim().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase);
                    var recibidas = (estaciones ?? new List<SolicitudEstacionInspeccionItemVM>()).Where(e => e != null).ToList();
                    if (!ModelState.IsValid || existentes.Count == 0
                        || recibidas.Count != existentes.Count
                        || recibidas.Select(e => (e.EstacionCodigo ?? "").Trim().ToUpperInvariant()).Distinct().Count() != recibidas.Count
                        || recibidas.Any(e => !mapaExistentes.ContainsKey((e.EstacionCodigo ?? "").Trim().ToUpperInvariant())))
                    {
                        TempData["Error"] = "Debe planificar todas las estaciones solicitadas, sin duplicarlas ni agregar lugares ajenos a la solicitud.";
                        return RedirectToAction("Planificacion", new { id = codigoInspeccion });
                    }

                    var listaActualizada = new List<SolicitudEstacionInspeccion>();
                    foreach (var item in recibidas)
                    {
                        var codigoNorm = item.EstacionCodigo.Trim().ToUpperInvariant();
                        var fechas = item.ToEntity(inspeccion.CodigoSolicitud, usuarioId);
                        var estObj = mapaExistentes[codigoNorm];
                        estObj.FechaInicio = fechas.FechaInicio;
                        estObj.FechaFin = fechas.FechaFin;
                        estObj.FechaInspeccion = null;
                        estObj.Version = item.Version;
                        estObj.InspectorId = inspeccion.CodigoInspector;
                        estObj.InspeccionId = codigoInspeccion;
                        estObj.Estado = "PROGRAMADA";
                        listaActualizada.Add(estObj);
                    }
                    var validacion = estacionService.ValidarEstaciones(listaActualizada, inspeccion.CodigoSolicitud);
                    if (!validacion.EsValido || listaActualizada.Any(e => e.FechaFin == default(DateTime)))
                    {
                        TempData["Error"] = string.Join(" ", validacion.Errores) + " Complete las fechas de inicio y fin de cada estación.";
                        return RedirectToAction("Planificacion", new { id = codigoInspeccion });
                    }
                    if (listaActualizada.Any())
                    {
                        inspeccion.FechaProgramada = listaActualizada.Min(e => e.FechaInicio);
                        var resEst = estacionService.GuardarEstaciones(inspeccion.CodigoSolicitud, listaActualizada, usuarioId);
                        if (!resEst.Exitoso)
                        {
                            _logger.LogWarning($"[Planificacion] Error guardando fechas de estaciones AC-02: {resEst.Mensaje}");
                            TempData["Error"] = resEst.Mensaje;
                            return RedirectToAction("Planificacion", new { id = codigoInspeccion });
                        }
                    }
                    if (!_inspeccionBL.Actualizar(inspeccion, usuarioId))
                    {
                        TempData["Error"] = "No se pudo guardar la planificación. Las fechas no se confirmaron.";
                        return RedirectToAction("Planificacion", new { id = codigoInspeccion });
                    }
                    scope.Complete();
                }
                TempData["Success"] = "Planificación y fechas por estación guardadas correctamente.";
            }
            catch (Exception exEst)
            {
                _logger.LogWarning($"[Planificacion] Error al guardar planificación: {exEst.Message}");
                TempData["Error"] = "No se pudo guardar la planificación y sus fechas. Intente nuevamente.";
            }

            return RedirectToAction("Detalle", new { id = codigoInspeccion, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_COORD + "," + ROL_COORD_GRUPO + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult SolicitarViaticos(int id, decimal? monto, string observacion = "")
        {
            if (id <= 0) return new HttpStatusCodeResult(400, "ID inválido.");

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");
            if (!PuedeAccederInspeccion(inspeccion)) return new HttpStatusCodeResult(403, "No autorizado.");

            if ((User.IsInRole(ROL_INSPECTOR) || User.IsInRole(ROL_ADMIN)) && !InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var usuarioId = ObtenerCodigoUsuario();
            inspeccion.ViaticosRequeridos = true;
            inspeccion.ViaticosMonto = monto;
            inspeccion.PagoViaticosValidado = false;
            inspeccion.Comentarios = string.IsNullOrWhiteSpace(inspeccion.Comentarios)
                ? ("Viáticos requeridos. " + (observacion ?? string.Empty))
                : (inspeccion.Comentarios + " | Viáticos requeridos. " + (observacion ?? string.Empty));

            var okUpdate = _inspeccionBL.Actualizar(inspeccion, usuarioId);
            var okEstado = false;
            try
            {
                okEstado = _inspeccionBL.CambiarEstado(id, EstadosInspeccion.VIATICOS_REQUERIDOS, usuarioId, observacion, ObtenerUsuarioActual(), "VIATICOS");
            }
            catch
            {
                okEstado = false;
            }

            TempData[(okUpdate && okEstado) ? "Success" : "Error"] = (okUpdate && okEstado)
                ? "Viáticos solicitados correctamente."
                : "No se pudo registrar la solicitud de viáticos.";

            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = "CoordinadorFinanciero,DirectorFinanciero," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult ValidarPagoViaticos(int id, string observacion = "")
        {
            if (id <= 0) return new HttpStatusCodeResult(400, "ID inválido.");

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");
            if (!PuedeAccederInspeccion(inspeccion) && !User.IsInRole("CoordinadorFinanciero") && !User.IsInRole("DirectorFinanciero"))
                return new HttpStatusCodeResult(403, "No autorizado.");

            var usuarioId = ObtenerCodigoUsuario();
            inspeccion.PagoViaticosValidado = true;
            inspeccion.FechaPagoViaticos = DateTime.Now;
            inspeccion.Comentarios = string.IsNullOrWhiteSpace(inspeccion.Comentarios)
                ? ("Pago de viáticos validado. " + (observacion ?? string.Empty))
                : (inspeccion.Comentarios + " | Pago de viáticos validado. " + (observacion ?? string.Empty));

            var okUpdate = _inspeccionBL.Actualizar(inspeccion, usuarioId);
            var okEstado = false;
            try
            {
                okEstado = _inspeccionBL.CambiarEstado(id, EstadosInspeccion.PAGO_VALIDADO, usuarioId, observacion, ObtenerUsuarioActual(), "VIATICOS");
            }
            catch
            {
                okEstado = false;
            }

            TempData[(okUpdate && okEstado) ? "Success" : "Error"] = (okUpdate && okEstado)
                ? "Pago de viáticos validado."
                : "No se pudo validar el pago de viáticos.";

            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult RegistrarResultado(int id, string resultado, string observacion = "")
        {
            if (id <= 0) return new HttpStatusCodeResult(400, "ID inválido.");

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");
            if (!PuedeAccederInspeccion(inspeccion)) return new HttpStatusCodeResult(403, "No autorizado.");

            if (!InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var usuarioId = ObtenerCodigoUsuario();
            var usuarioNombre = ObtenerUsuarioActual();
            var op = _inspeccionService.RegistrarResultadoInspeccion(id, resultado, observacion, usuarioId, usuarioNombre);

            TempData[op.Exitoso ? "Success" : "Error"] = op.Mensaje;

            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult Evaluar(int id, string resultado, string observacion = "")
        {
            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");
            if (!PuedeAccederInspeccion(inspeccion)) return new HttpStatusCodeResult(403, "No autorizado.");
            if (!InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var usuarioId = ObtenerCodigoUsuario();
            var usuarioNombre = ObtenerUsuarioActual();
            var op = _inspeccionService.EvaluarInspeccion(id, resultado, observacion, usuarioId, usuarioNombre);

            TempData[op.Exitoso ? "Success" : "Error"] = op.Mensaje;
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROL_SOLICITANTE + "," + ROL_COORD + "," + ROL_COORD_ALIAS + "," + ROL_COORD_GRUPO + "," + ROL_JEFATURA + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult Subsanar(int id, string observacion = "")
        {
            var usuarioId = ObtenerCodigoUsuario();
            var usuarioNombre = ObtenerUsuarioActual();
            var op = _inspeccionService.SubsanarInspeccion(id, observacion, usuarioId, usuarioNombre);

            TempData[op.Exitoso ? "Success" : "Error"] = op.Mensaje;
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROL_COORD + "," + ROL_COORD_ALIAS + "," + ROL_COORD_GRUPO + "," + ROL_JEFATURA + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult Revalidar(int id, bool aprobada, string observacion = "")
        {
            var usuarioId = ObtenerCodigoUsuario();
            var usuarioNombre = ObtenerUsuarioActual();
            var op = _inspeccionService.RevalidarInspeccion(id, aprobada, observacion, usuarioId, usuarioNombre);

            TempData[op.Exitoso ? "Success" : "Error"] = op.Mensaje;
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [Authorize(Roles = ROL_COORD + "," + ROL_COORD_ALIAS + "," + ROL_COORD_GRUPO + "," + ROL_JEFATURA + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult SolicitarNueva(int id, string observacion = "")
        {
            var usuarioId = ObtenerCodigoUsuario();
            var usuarioNombre = ObtenerUsuarioActual();
            var op = _inspeccionService.AprobarNoConformidadParaNuevaInspeccion(id, observacion, usuarioId, usuarioNombre);

            TempData[op.Exitoso ? "Success" : "Error"] = op.Mensaje;
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "AprobarNcSubsanacionDocumental", CodigoInspeccionParameter = "id")]
        [Authorize(Roles = ROL_COORD + "," + ROL_COORD_ALIAS + "," + ROL_COORD_GRUPO + "," + ROL_JEFATURA + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult AprobarNcSubsanacionDocumental(int id, string observacion = "")
        {
            var usuarioId = ObtenerCodigoUsuario();
            var usuarioNombre = ObtenerUsuarioActual();
            var op = _inspeccionService.AprobarNoConformidadParaSubsanacionDocumental(id, observacion, usuarioId, usuarioNombre);

            TempData[op.Exitoso ? "Success" : "Error"] = op.Mensaje;
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        [HttpPost]
        [AocrAuthorize(Modulo = "Inspeccion", Accion = "RegistrarNoConforme", CodigoInspeccionParameter = "id")]
        [Authorize(Roles = ROL_INSPECTOR + "," + ROL_ADMIN)]
        [ValidateAntiForgeryToken]
        public ActionResult RegistrarNoConforme(int id, string descripcion, string criticidad = "MEDIA")
        {
            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null) return HttpNotFound("Inspección no encontrada.");
            if (!PuedeAccederInspeccion(inspeccion)) return new HttpStatusCodeResult(403, "No autorizado.");
            if (!InspectorTieneRevisionDocumentalConfirmada(inspeccion))
            {
                TempData["Error"] = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var usuarioId = ObtenerCodigoUsuario();
            var usuarioNombre = ObtenerUsuarioActual();
            var op = _inspeccionService.RegistrarNoConformidad(id, descripcion, criticidad, usuarioId, usuarioNombre);

            TempData[op.Exitoso ? "Success" : "Error"] = op.Mensaje;
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        // ============================================================
        // ✅ HELPERS DE SEGURIDAD
        // ============================================================
        private static bool EstadoDocumentalHabilitaAccionesInspector(string estadoDocumental)
        {
            var estadoNormalizado = (estadoDocumental ?? string.Empty).Trim().ToUpperInvariant();

            return string.Equals(estadoNormalizado, "EN_REVISION", StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoNormalizado, "ACEPTADA", StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoNormalizado, "APROBADO", StringComparison.OrdinalIgnoreCase);
        }

        private static bool EstadoPermiteCargaCorreccionSolicitante(string estadoActual)
        {
            var estadoNormalizado = EstadosInspeccion.NormalizarEstado(estadoActual);

            return string.Equals(estadoNormalizado, EstadosInspeccion.OBSERVADA, StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoNormalizado, EstadosInspeccion.SUBSANADA, StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoNormalizado, EstadosInspeccion.OBSERVACION_DOCUMENTAL, StringComparison.OrdinalIgnoreCase);
        }

        private bool InspectorTieneRevisionDocumentalConfirmada(Inspeccion inspeccion)
        {
            if (!_revisionDocumentalService.EstaInspeccionHabilitadaParaEjecucion(inspeccion)) return false;
            if (RevisionDocumentalService.InspectorConfirmoCierreDocumental(inspeccion))
            {
                return true;
            }

            var cierre = CerrarRevisionDocumentalAutomaticamenteSiCorresponde(inspeccion);
            return cierre != null && cierre.HabilitaLv;
        }

        private ResultadoCierreDocumentalDto CerrarRevisionDocumentalAutomaticamenteSiCorresponde(Inspeccion inspeccion)
        {
            if (inspeccion == null || inspeccion.CodigoSolicitud <= 0)
            {
                return null;
            }

            if (!EsRolInspector() && !EsAdmin())
            {
                return null;
            }

            int inspectorId;
            try
            {
                inspectorId = ObtenerCodigoUsuario();
            }
            catch
            {
                inspectorId = 0;
            }

            _logger.LogInfo(
                "[REV_DOC][CIERRE_AUTO_IN] SolicitudId=" + inspeccion.CodigoSolicitud +
                "; InspectorId=" + inspectorId + ";");

            var resultado = _solicitudAocrInfraBL.CerrarRevisionDocumentalAutomaticamenteSiCorresponde(
                inspeccion.CodigoSolicitud,
                inspectorId);

            if (resultado != null && resultado.HabilitaLv)
            {
                _logger.LogInfo(
                    "[REV_DOC][CIERRE_AUTO_OK] SolicitudId=" + inspeccion.CodigoSolicitud +
                    "; EstadoNuevo=" + (resultado.EstadoNuevo ?? string.Empty) + ";");
            }
            else
            {
                _logger.LogInfo(
                    "[REV_DOC][CIERRE_AUTO_SKIP] SolicitudId=" + inspeccion.CodigoSolicitud +
                    "; Motivo=" + (resultado != null ? resultado.MotivoSkip : "No aplica") + ";");
            }

            return resultado;
        }

        private bool PuedeInspectorAccederDetalleDocumental(Inspeccion inspeccion, SolicitudAOCR solicitudDetalle, out string mensaje)
        {
            mensaje = string.Empty;

            if (inspeccion == null)
            {
                mensaje = ObtenerMensajeBloqueoRevisionDocumentalInspector();
                return false;
            }

            if (!_revisionDocumentalService.EsEstadoSolicitudCompatibleInspeccion(solicitudDetalle != null ? solicitudDetalle.Estado : null))
            {
                mensaje = _revisionDocumentalService.ObtenerMensajeInspeccionNoHabilitada(inspeccion, solicitudDetalle);
                return false;
            }

            if (!new AocrPostPagoWorkflowService().PuedeInspectorIniciarRevisionDocumental(inspeccion.CodigoInspeccion, out mensaje))
            {
                return false;
            }

            return true;
        }

        private string ObtenerMensajeBloqueoRevisionDocumentalInspector()
        {
            return "No se puede iniciar la inspección porque la fase documental aún no ha sido finalizada.";
        }

        private EstadoRevisionDocumental ObtenerEstadoRevisionDocumentalSeguro(int codigoSolicitud)
        {
            try
            {
                return _solicitudAocrInfraBL.ObtenerEstadoRevisionDocumental(codigoSolicitud)
                       ?? new EstadoRevisionDocumental
                       {
                           CodigoSolicitud = codigoSolicitud,
                           TienePendientes = true,
                           MensajeBloqueoDocumental = ObtenerMensajeBloqueoRevisionDocumentalInspector()
                       };
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] No se pudo evaluar estado revision documental. SolicitudId="
                    + codigoSolicitud + ", Error=" + ex.Message);
                return new EstadoRevisionDocumental
                {
                    CodigoSolicitud = codigoSolicitud,
                    TienePendientes = true,
                    MensajeBloqueoDocumental = ObtenerMensajeBloqueoRevisionDocumentalInspector()
                };
            }
        }

        private bool TieneFirmaPdf(HttpPostedFileBase archivo)
        {
            try
            {
                if (archivo == null || archivo.InputStream == null || !archivo.InputStream.CanRead)
                    return false;

                byte[] header = new byte[4];
                int read = archivo.InputStream.Read(header, 0, 4);
                archivo.InputStream.Position = 0;

                if (read < 4) return false;

                string sig = Encoding.ASCII.GetString(header);
                return sig == "%PDF";
            }
            catch
            {
                try { if (archivo?.InputStream != null) archivo.InputStream.Position = 0; } catch { }
                return false;
            }
        }

        private bool EsRutaDentroDeBase(string archivoFullPath, string baseDirFullPath)
        {
            try
            {
                var archivo = Path.GetFullPath(archivoFullPath);
                var baseDir = Path.GetFullPath(baseDirFullPath);

                if (!baseDir.EndsWith(Path.DirectorySeparatorChar.ToString()))
                    baseDir += Path.DirectorySeparatorChar;

                return archivo.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private bool ResolverInspectoresAs400(Inspeccion model, string tipoInspector, out string mensaje)
        {
            mensaje = string.Empty;
            if (model == null)
            {
                mensaje = "Modelo de inspección inválido.";
                return false;
            }

            var tipoInspectorNormalizado = NormalizarTipoInspector(tipoInspector);
            var cedulaPrincipal = (model.InspectorPrincipalCedula ?? string.Empty).Trim();
            var cedulaApoyo = (model.InspectorApoyoCedula ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(cedulaPrincipal) && string.IsNullOrWhiteSpace(cedulaApoyo))
            {
                return true;
            }

            var dao = new InspectorAS400DAO(new SecureConfigType());

            if (!string.IsNullOrWhiteSpace(cedulaPrincipal))
            {
                var principal = dao.ObtenerActivoPorCedula(cedulaPrincipal, tipoInspectorNormalizado);
                if (principal == null)
                {
                    mensaje = "El inspector principal seleccionado no existe o no está activo en OPINSPECTORES.";
                    return false;
                }

                model.InspectorPrincipalCedula = principal.Cedula;
                model.InspectorPrincipalNombre = principal.NombreCompleto;
                model.InspectorPrincipalTipo = principal.Tipo;

                int codigoInspector;
                if (!model.CodigoInspector.HasValue &&
                    int.TryParse((principal.Cedula ?? string.Empty).Trim(), out codigoInspector))
                {
                    model.CodigoInspector = codigoInspector;
                }
            }

            if (!string.IsNullOrWhiteSpace(cedulaApoyo))
            {
                var apoyo = dao.ObtenerActivoPorCedula(cedulaApoyo, tipoInspectorNormalizado);
                if (apoyo == null)
                {
                    mensaje = "El inspector de apoyo seleccionado no existe o no está activo en OPINSPECTORES.";
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(model.InspectorPrincipalCedula) &&
                    string.Equals(model.InspectorPrincipalCedula.Trim(), apoyo.Cedula.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    mensaje = "El inspector principal y el inspector de apoyo no pueden ser el mismo.";
                    return false;
                }

                model.InspectorApoyoCedula = apoyo.Cedula;
                model.InspectorApoyoNombre = apoyo.NombreCompleto;
                model.InspectorApoyoTipo = apoyo.Tipo;
            }

            return true;
        }

        private bool UsuarioActualPuedeCambiarEstadoInspeccion(string estadoActual, string estadoDestino)
        {
            if (EsAdmin())
            {
                return true;
            }

            var actual = EstadosInspeccion.NormalizarEstado(estadoActual);
            var destino = EstadosInspeccion.NormalizarEstado(estadoDestino);

            if (!EstadosInspeccion.EsTransicionValida(actual, destino))
            {
                return false;
            }

            if (EstadosInspeccion.EsEstadoBloqueCoordinacionJefatura(destino))
            {
                return EsRolDecisionCoordinacionJefatura();
            }

            if (EstadosInspeccion.EsEstadoBloqueInspector(destino))
            {
                return EsRolInspector();
            }

            if (destino == EstadosInspeccion.RESULTADO_SATISFACTORIO
                || destino == EstadosInspeccion.RESULTADO_NO_SATISFACTORIO
                || destino == EstadosInspeccion.VIATICOS_REQUERIDOS
                || destino == EstadosInspeccion.PAGO_VALIDADO)
            {
                return EsRolInspector() || EsRolDecisionCoordinacionJefatura();
            }

            return EsRolDecisionCoordinacionJefatura();
        }

        private ActionResult RedirigirTrasCambioEstado(int id, string returnUrl)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url != null && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        private bool PuedeIniciarInspeccionAocr(Inspeccion inspeccion, out SolicitudAOCR solicitud, out string mensaje, out string claveTempData)
        {
            solicitud = null;
            mensaje = string.Empty;
            claveTempData = "Error";

            if (inspeccion == null || inspeccion.CodigoSolicitud <= 0)
            {
                return true;
            }

            solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            if (solicitud == null)
            {
                mensaje = "No se pudo resolver la solicitud AOCR vinculada a esta inspección.";
                return false;
            }

            var estadoSolicitud = EstadoSolicitud.Normalizar(solicitud.Estado ?? string.Empty);
            if (!string.Equals(estadoSolicitud, EstadoSolicitud.PendienteAsignacionRT, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(estadoSolicitud, EstadoSolicitud.RequiereInspeccion, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(estadoSolicitud, EstadoSolicitud.EnInspeccion, StringComparison.OrdinalIgnoreCase))
            {
                claveTempData = "Warning";
                mensaje = "La solicitud AOCR vinculada no está en una etapa válida para iniciar la inspección desde este módulo.";
                return false;
            }

            if (!SolicitudAocrTieneInspectorAsignado(solicitud) && !InspeccionAocrTieneInspectorAsignado(inspeccion))
            {
                claveTempData = "Warning";
                mensaje = "Debe existir un inspector/RT asignado antes de iniciar la inspección.";
                return false;
            }

            if (!InspeccionPermiteInicioOperativoAocr(inspeccion))
            {
                claveTempData = "Warning";
                mensaje = "La inspección vinculada aún está en revisión o con observaciones. Complete primero ese flujo antes de iniciarla.";
                return false;
            }

            if (!SolicitudTieneAprobacionFinancieraAocr(solicitud.CodigoSolicitud))
            {
                mensaje = "La solicitud no tiene aprobación financiera registrada. No se puede iniciar inspección.";
                return false;
            }

            return true;
        }

        private bool SincronizarSolicitudAocrAlIniciarInspeccion(SolicitudAOCR solicitud, int usuarioId, out string mensajeCambio)
        {
            mensajeCambio = string.Empty;

            if (solicitud == null)
            {
                mensajeCambio = "No existe una solicitud AOCR vinculada para sincronizar.";
                return false;
            }

            if (usuarioId <= 0)
            {
                mensajeCambio = "No se pudo resolver el usuario actual para sincronizar la solicitud AOCR.";
                return false;
            }

            var estadoSolicitud = EstadoSolicitud.Normalizar(solicitud.Estado ?? string.Empty);
            if (string.Equals(estadoSolicitud, EstadoSolicitud.EnInspeccion, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return _solicitudEstadoTransitionBL.CambiarEstadoConReglasAocr(
                solicitud.CodigoSolicitud,
                EstadoSolicitud.EnInspeccion,
                "Inicio operativo desde el módulo de inspección.",
                usuarioId,
                destino => string.Equals(destino, EstadoSolicitud.EnInspeccion, StringComparison.OrdinalIgnoreCase),
                out mensajeCambio);
        }

        private bool SolicitudTieneAprobacionFinancieraAocr(int codigoSolicitud)
        {
            if (codigoSolicitud <= 0)
            {
                return false;
            }

            try
            {
                return new OrdenRecaudacionDAO().TieneAprobacionFinancieraSolicitud(codigoSolicitud);
            }
            catch
            {
                return false;
            }
        }

        private static bool SolicitudAocrTieneInspectorAsignado(SolicitudAOCR solicitud)
        {
            if (solicitud == null)
            {
                return false;
            }

            return (solicitud.CodigoTecnico.HasValue && solicitud.CodigoTecnico.Value > 0)
                || !string.IsNullOrWhiteSpace(solicitud.TecnicoResponsableCedula)
                || !string.IsNullOrWhiteSpace(solicitud.TecnicoResponsableNombre);
        }

        private static bool InspeccionAocrTieneInspectorAsignado(Inspeccion inspeccion)
        {
            if (inspeccion == null)
            {
                return false;
            }

            return (inspeccion.CodigoInspector.HasValue && inspeccion.CodigoInspector.Value > 0)
                || !string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalCedula)
                || !string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalNombre);
        }

        private static bool InspeccionPermiteInicioOperativoAocr(Inspeccion inspeccion)
        {
            if (inspeccion == null)
            {
                return false;
            }

            var estadoNormalizado = EstadosInspeccion.NormalizarEstado(inspeccion.Estado);
            return string.Equals(estadoNormalizado, EstadosInspeccion.ACEPTADA, StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoNormalizado, EstadosInspeccion.SUBSANADA, StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoNormalizado, EstadosInspeccion.PAGO_VALIDADO, StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoNormalizado, EstadosInspeccion.EN_INSPECCION, StringComparison.OrdinalIgnoreCase);
        }

        private bool PuedeAccederSolicitante(Inspeccion ins)
        {
            if (ins == null)
            {
                return false;
            }

            var solicitud = _solicitudDAO.ObtenerPorId(ins.CodigoSolicitud);
            if (solicitud == null)
            {
                return false;
            }

            var codigoUsuario = ObtenerCodigoUsuario();
            if (codigoUsuario > 0 && solicitud.CodigoUsuario == codigoUsuario)
            {
                return true;
            }

            var correoSesion = Session != null && Session["Correo"] != null
                ? (Session["Correo"].ToString() ?? string.Empty).Trim()
                : string.Empty;

            if (!string.IsNullOrWhiteSpace(correoSesion))
            {
                if (string.Equals(correoSesion, solicitud.Email ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (string.Equals(correoSesion, solicitud.CorreoRepresentanteTecnico ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private byte[] GenerarPdfInformeTecnico(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe, bool esVistaPrevia = false)
        {
            EnriquecerInspectoresInformeTecnico(inspeccion, solicitud);
            var usaFlujoLvEae = UsaFlujoListaVerificacionOperacionalEae(solicitud);

            var vm = new InformeTecnicoPdfViewModel
            {
                EstacionCodigo = ObtenerCodigoEstacionInforme(inspeccion, informe),
                Inspeccion = inspeccion,
                Solicitud = solicitud,
                Informe = informe,
                EsVistaPrevia = esVistaPrevia,
                EsDefinitivo = !esVistaPrevia,
                MostrarMarcaAguaBorrador = esVistaPrevia,
                MostrarFirmas = true,
                MostrarFirmaInspector = true,
                MostrarFirmaDirector = !esVistaPrevia && !usaFlujoLvEae,
                EstadoDocumento = esVistaPrevia ? "EN_PREVISUALIZACION" : FirstNonEmpty(informe != null ? informe.EstadoInforme : null, "GENERADO")
            };

            var pdf = new PartialViewAsPdf("InformeTecnicoPdf", vm)
            {
                PageSize = Rotativa.Options.Size.A4,
                PageOrientation = Rotativa.Options.Orientation.Portrait,
                CustomSwitches = ConstruirSwitchesPdfInformeTecnico()
            };

            return pdf.BuildFile(ControllerContext);
        }

        private byte[] GenerarPdfNoConformidad(Inspeccion inspeccion, SolicitudAOCR solicitud, CapaModelo.NoConformidad nc, InspeccionInformeTecnico informe, bool esVistaPrevia = false)
        {
            EnriquecerInspectoresInformeTecnico(inspeccion, solicitud);

            var vm = new CapaPresentacion.Models.ViewModels.NoConformidadPdfViewModel
            {
                Inspeccion = inspeccion,
                Solicitud = solicitud,
                NoConformidad = nc,
                Informe = informe,
                EsVistaPrevia = esVistaPrevia,
                MostrarMarcaAguaBorrador = esVistaPrevia,
                MostrarFirmas = true
            };

            var pdf = new PartialViewAsPdf("NoConformidadPdf", vm)
            {
                PageSize = Rotativa.Options.Size.A4,
                PageOrientation = Rotativa.Options.Orientation.Portrait,
                CustomSwitches = ConstruirSwitchesPdfInformeTecnico() // Reutilizamos estilos
            };

            return pdf.BuildFile(ControllerContext);
        }

        private string ConstruirSwitchesPdfInformeTecnico()
        {
            var switches = PdfBrandingHelper.StandardRotativaSwitches
                + " --encoding utf-8 --disable-smart-shrinking --margin-top 30mm --margin-bottom 26mm --margin-left 8mm --margin-right 8mm --header-spacing 0 --footer-spacing 0";

            var headerHtmlPath = CrearArchivoBrandingTemporalInformeTecnico(true);
            var footerHtmlPath = CrearArchivoBrandingTemporalInformeTecnico(false);

            if (!string.IsNullOrWhiteSpace(headerHtmlPath))
            {
                switches += " --header-html \"" + ConvertirRutaFisicaAUrlArchivo(headerHtmlPath) + "\"";
            }

            if (!string.IsNullOrWhiteSpace(footerHtmlPath))
            {
                switches += " --footer-html \"" + ConvertirRutaFisicaAUrlArchivo(footerHtmlPath) + "\"";
            }

            return switches;
        }

        private string CrearArchivoBrandingTemporalInformeTecnico(bool esHeader)
        {
            if (Server == null)
            {
                return null;
            }

            var carpetaTemporal = ObtenerDirectorioTemporalPdfBranding();
            if (!Directory.Exists(carpetaTemporal))
            {
                Directory.CreateDirectory(carpetaTemporal);
            }

            var fileName = "informe_tecnico_" + (esHeader ? "header_" : "footer_") + Guid.NewGuid().ToString("N") + ".html";
            var htmlPath = Path.Combine(carpetaTemporal, fileName);
            var html = esHeader ? ConstruirHtmlHeaderHojaInformeTecnico() : ConstruirHtmlFooterHojaInformeTecnico();

            if (string.IsNullOrWhiteSpace(html))
            {
                html = ConstruirHtmlBrandingFallbackInformeTecnico(esHeader);
            }

            if (string.IsNullOrWhiteSpace(html))
            {
                return null;
            }

            System.IO.File.WriteAllText(htmlPath, html, Encoding.UTF8);
            return htmlPath;
        }

        private string ResolverInspectorAsignadoNombre(Inspeccion inspeccion, SolicitudAOCR solicitud)
        {
            if (inspeccion == null)
            {
                return "No asignado";
            }

            // ── 1. Nombre almacenado en la asignación (ya proviene de RT) ──
            var nombreAlmacenado = FirstNonEmpty(
                inspeccion.InspectorPrincipalNombre,
                solicitud != null ? solicitud.TecnicoResponsableNombre : null);

            var cedulaAlmacenada = FirstNonEmpty(
                inspeccion.InspectorPrincipalCedula,
                solicitud != null ? solicitud.TecnicoResponsableCedula : null);

            // ── 2. Catálogo RT / Inspectores (fuente oficial) ──
            UsuarioInternoRTRegistro registroRt = null;
            try
            {
                // Buscar por tecnico_id / usuario_id si hay código numérico
                if (inspeccion.CodigoInspector.HasValue && inspeccion.CodigoInspector.Value > 0)
                {
                    registroRt = _usuarioInternoRTDAO.ObtenerInspectorActivoPorTecnicoIdOUsuarioId(
                        inspeccion.CodigoInspector.Value);
                }

                // Buscar por cédula/código si no se encontró por ID
                if (registroRt == null && !string.IsNullOrWhiteSpace(cedulaAlmacenada))
                {
                    registroRt = _usuarioInternoRTDAO.ObtenerInspectorAsignableActivo(cedulaAlmacenada);
                }
            }
            catch
            {
            }

            // Si encontró en RT, usar nombre completo oficial
            if (registroRt != null && !string.IsNullOrWhiteSpace(registroRt.NombreVisual))
            {
                var identificacionRt = FirstNonEmpty(registroRt.Identificacion, registroRt.CodigoUsuario);
                return string.IsNullOrWhiteSpace(identificacionRt)
                    ? registroRt.NombreVisual.Trim()
                    : registroRt.NombreVisual.Trim() + " - " + identificacionRt.Trim();
            }

            // ── 3. Nombre almacenado como respaldo ──
            if (!string.IsNullOrWhiteSpace(nombreAlmacenado))
            {
                return string.IsNullOrWhiteSpace(cedulaAlmacenada)
                    ? nombreAlmacenado
                    : nombreAlmacenado + " - " + cedulaAlmacenada;
            }

            if (!inspeccion.CodigoInspector.HasValue || inspeccion.CodigoInspector.Value <= 0)
            {
                return "No asignado";
            }

            var codigoInspector = inspeccion.CodigoInspector.Value;

            // ── 4. Fallback tablas legacy (tbtecnico/usuario) ──
            try
            {
                var tecnicoRt = _usuarioInternoRTDAO.ObtenerTecnicoDisponiblePorId(codigoInspector);
                if (tecnicoRt != null && !string.IsNullOrWhiteSpace(tecnicoRt.NombreCompleto))
                {
                    var identificacionRt = FirstNonEmpty(tecnicoRt.CodigoUsuario, tecnicoRt.Identificacion);
                    return string.IsNullOrWhiteSpace(identificacionRt)
                        ? tecnicoRt.NombreCompleto.Trim()
                        : tecnicoRt.NombreCompleto.Trim() + " - " + identificacionRt.Trim();
                }
            }
            catch
            {
            }

            try
            {
                var usuario = UsuarioDAO.ObtenerPorId(codigoInspector);
                if (usuario != null)
                {
                    var nombreUsuario = FirstNonEmpty(
                        usuario.NombreCompleto,
                        string.Join(" ", new[] { usuario.NombreUsuario, usuario.ApellidoUsuario }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim());

                    if (!string.IsNullOrWhiteSpace(nombreUsuario))
                    {
                        var codigoUsuario = usuario.CodigoUsuario;
                        return string.IsNullOrWhiteSpace(codigoUsuario)
                            ? nombreUsuario.Trim()
                            : nombreUsuario.Trim() + " - " + codigoUsuario.Trim();
                    }
                }
            }
            catch
            {
            }

            return codigoInspector.ToString();
        }

        private void EnriquecerInspectoresInformeTecnico(Inspeccion inspeccion, SolicitudAOCR solicitud)
        {
            EnriquecerInspectoresDetalle(inspeccion, solicitud);

            if (inspeccion == null || !string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalNombre))
            {
                return;
            }

            var inspectorAsignado = ResolverInspectorAsignadoNombre(inspeccion, solicitud);
            var codigoInspector = inspeccion.CodigoInspector.HasValue ? inspeccion.CodigoInspector.Value.ToString() : null;
            if (string.IsNullOrWhiteSpace(inspectorAsignado)
                || string.Equals(inspectorAsignado, "No asignado", StringComparison.OrdinalIgnoreCase)
                || string.Equals(inspectorAsignado, codigoInspector, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var separador = inspectorAsignado.LastIndexOf(" - ", StringComparison.Ordinal);
            if (separador > 0)
            {
                inspeccion.InspectorPrincipalNombre = inspectorAsignado.Substring(0, separador).Trim();
                if (string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalCedula))
                {
                    inspeccion.InspectorPrincipalCedula = inspectorAsignado.Substring(separador + 3).Trim();
                }

                return;
            }

            inspeccion.InspectorPrincipalNombre = inspectorAsignado.Trim();
        }

        private string ConstruirHtmlHeaderHojaInformeTecnico()
        {
            var barra = ObtenerFuenteBrandingHojaInformeTecnico("barra.png");
            var escudo = ObtenerFuenteBrandingHojaInformeTecnico("escudo.png");
            var dgca = ObtenerFuenteBrandingHojaInformeTecnico("DGCA.png");

            if (string.IsNullOrWhiteSpace(barra) || string.IsNullOrWhiteSpace(escudo) || string.IsNullOrWhiteSpace(dgca))
            {
                return null;
            }

            return string.Format(
                "<!DOCTYPE html><html><head><meta charset=\"utf-8\" />"
                + "<style>html,body{{margin:0;padding:0;width:194mm;height:26mm;background:transparent;overflow:hidden;}}"
                + ".header{{position:relative;width:194mm;height:26mm;}}"
                + ".barra{{position:absolute;top:0;right:0;width:129mm;height:3.2mm;}}"
                + ".escudo{{position:absolute;left:0;top:6.2mm;width:34mm;height:auto;}}"
                + ".dgca{{position:absolute;right:0;top:8.2mm;width:82mm;height:auto;}}</style>"
                + "</head><body><div class=\"header\">"
                + "<img class=\"barra\" src=\"{0}\" alt=\"\" />"
                + "<img class=\"escudo\" src=\"{1}\" alt=\"Escudo Republica del Ecuador\" />"
                + "<img class=\"dgca\" src=\"{2}\" alt=\"Direccion General de Aviacion Civil\" />"
                + "</div></body></html>",
                HttpUtility.HtmlAttributeEncode(barra),
                HttpUtility.HtmlAttributeEncode(escudo),
                HttpUtility.HtmlAttributeEncode(dgca));
        }

        private string ConstruirHtmlFooterHojaInformeTecnico()
        {
            var barra = ObtenerFuenteBrandingHojaInformeTecnico("barra.png");
            var direccion = ObtenerFuenteBrandingHojaInformeTecnico("direccion.png");
            var nuevo = ObtenerFuenteBrandingHojaInformeTecnico("nuevo.png");

            if (string.IsNullOrWhiteSpace(barra) || string.IsNullOrWhiteSpace(direccion) || string.IsNullOrWhiteSpace(nuevo))
            {
                return null;
            }

            return string.Format(
                "<!DOCTYPE html><html><head><meta charset=\"utf-8\" />"
                + "<style>html,body{{margin:0;padding:0;width:194mm;height:26mm;background:transparent;overflow:hidden;}}"
                + ".footer{{position:relative;width:194mm;height:26mm;}}"
                + ".barra{{position:absolute;left:0;top:0;width:72mm;height:3.2mm;}}"
                + ".direccion{{position:absolute;left:0mm;top:7.2mm;width:64mm;height:auto;}}"
                + ".nuevo{{position:absolute;right:0;top:6.2mm;width:44mm;height:auto;}}</style>"
                + "</head><body><div class=\"footer\">"
                + "<img class=\"barra\" src=\"{0}\" alt=\"\" />"
                + "<img class=\"direccion\" src=\"{1}\" alt=\"Direccion DGAC\" />"
                + "<img class=\"nuevo\" src=\"{2}\" alt=\"El Nuevo Ecuador\" />"
                + "</div></body></html>",
                HttpUtility.HtmlAttributeEncode(barra),
                HttpUtility.HtmlAttributeEncode(direccion),
                HttpUtility.HtmlAttributeEncode(nuevo));
        }

        private string ConstruirHtmlBrandingFallbackInformeTecnico(bool esHeader)
        {
            var assets = PdfBrandingHelper.ResolveAssets(Server, "InspeccionController.CrearArchivoBrandingTemporalInformeTecnico");
            var imageSrc = esHeader
                ? ObtenerFuenteBrandingInformeTecnico(assets != null ? assets.HeaderPhysicalPath : null, assets != null ? assets.HeaderDataUri : null)
                : ObtenerFuenteBrandingInformeTecnico(assets != null ? assets.FooterPhysicalPath : null, assets != null ? assets.FooterDataUri : null);

            if (string.IsNullOrWhiteSpace(imageSrc))
            {
                return null;
            }

            return string.Format(
                "<!DOCTYPE html><html><head><meta charset=\"utf-8\" />"
                + "<style>html,body{{margin:0;padding:0;width:194mm;background:transparent;}}"
                + ".wrap{{width:100%;text-align:center;line-height:0;}}"
                + ".wrap img{{display:block;width:194mm;max-width:194mm;height:auto;margin:0 auto;}}</style>"
                + "</head><body><div class=\"wrap\"><img src=\"{0}\" alt=\"{1}\" /></div></body></html>",
                HttpUtility.HtmlAttributeEncode(imageSrc),
                esHeader ? "Header institucional DGAC" : "Footer institucional DGAC");
        }

        private string ObtenerFuenteBrandingHojaInformeTecnico(string fileName)
        {
            var physicalPath = Server.MapPath("~/Content/assets/imganes/hoja/" + fileName);
            if (string.IsNullOrWhiteSpace(physicalPath) || !System.IO.File.Exists(physicalPath))
            {
                return null;
            }

            return ConvertirImagenFisicaADataUri(physicalPath);
        }

        private static string ObtenerFuenteBrandingInformeTecnico(string physicalPath, string dataUri)
        {
            if (!string.IsNullOrWhiteSpace(dataUri))
            {
                return dataUri;
            }

            return ConvertirImagenFisicaADataUri(physicalPath);
        }

        private static string ConvertirRutaFisicaAUrlArchivo(string physicalPath)
        {
            if (string.IsNullOrWhiteSpace(physicalPath))
            {
                return null;
            }

            return new Uri(Path.GetFullPath(physicalPath)).AbsoluteUri;
        }

        private static string ConvertirImagenFisicaADataUri(string physicalPath)
        {
            if (string.IsNullOrWhiteSpace(physicalPath) || !System.IO.File.Exists(physicalPath))
            {
                return null;
            }

            var extension = Path.GetExtension(physicalPath);
            var mediaType = string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase)
                ? "image/jpeg"
                : string.Equals(extension, ".gif", StringComparison.OrdinalIgnoreCase)
                    ? "image/gif"
                    : "image/png";

            return "data:" + mediaType + ";base64," + Convert.ToBase64String(System.IO.File.ReadAllBytes(physicalPath));
        }

        private string GuardarInformeTecnicoPdf(int codigoInspeccion, int version, byte[] pdfBytes)
        {
            var basePath = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_INFORMES_TECNICOS);
            if (!Directory.Exists(basePath))
            {
                Directory.CreateDirectory(basePath);
            }

            var fileName = string.Format("InformeTecnico_{0}_v{1}_{2}.pdf", codigoInspeccion, version, DateTime.Now.ToString("yyyyMMddHHmmss"));
            var fullPath = Path.Combine(basePath, fileName);
            System.IO.File.WriteAllBytes(fullPath, pdfBytes ?? new byte[0]);
            return ConstruirRutaStorage(CARPETA_STORAGE_INFORMES_TECNICOS, fileName);
        }

        private string GuardarInformeTecnicoPreviewPdf(int codigoInspeccion, int usuarioId, byte[] pdfBytes)
        {
            LimpiarPdfTemporalesAntiguos();
            var basePath = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_TEMP_PDF);
            if (!Directory.Exists(basePath))
            {
                Directory.CreateDirectory(basePath);
            }

            var token = string.Format(
                "InformeTecnico_Preview_{0}_{1}_{2}_{3}",
                codigoInspeccion,
                usuarioId,
                DateTime.Now.ToString("yyyyMMddHHmmss"),
                Guid.NewGuid().ToString("N"));
            var fullPath = Path.Combine(basePath, token + ".pdf");
            System.IO.File.WriteAllBytes(fullPath, pdfBytes ?? new byte[0]);
            return token;
        }

        private void LimpiarPdfTemporalesAntiguos()
        {
            try
            {
                var basePath = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_TEMP_PDF);
                if (!Directory.Exists(basePath))
                {
                    return;
                }

                var limite = DateTime.Now.AddHours(-6);
                foreach (var file in Directory.GetFiles(basePath, "InformeTecnico_Preview_*.pdf"))
                {
                    try
                    {
                        if (System.IO.File.GetLastWriteTime(file) < limite)
                        {
                            System.IO.File.Delete(file);
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        private string ObtenerCodigoEstacionInforme(Inspeccion inspeccion, InspeccionInformeTecnico informe)
        {
            if (inspeccion == null || informe?.EstacionId == null) return null;
            var estacion = ObtenerEstacionInforme(inspeccion, informe.EstacionId);
            if (estacion == null || string.IsNullOrWhiteSpace(estacion.EstacionCodigo))
                throw new InvalidOperationException("No se pudo identificar la estación del informe.");
            return estacion.EstacionCodigo;
        }

        private static SolicitudEstacionInspeccion ObtenerEstacionInforme(Inspeccion inspeccion, int? estacionId)
        {
            if (!estacionId.HasValue) return null;
            return new SolicitudEstacionDAO().ListarPorSolicitud(inspeccion.CodigoSolicitud)
                .FirstOrDefault(e => e.Id == estacionId);
        }

        private string RutaInformeGeneralCompatible(Inspeccion inspeccion)
        {
            if (inspeccion == null) return null;
            return ResolverEstacionInforme(inspeccion.CodigoInspeccion).HasValue ? null : inspeccion.RutaInforme;
        }

        private int? ResolverEstacionInforme(int inspeccionId)
        {
            var raw = Request?.Unvalidated?.Form["estacionId"] ?? Request?.QueryString["estacionId"];
            if (string.IsNullOrWhiteSpace(raw))
            {
                var informeRaw = Request?.Unvalidated?.Form["codigoInforme"] ?? Request?.QueryString["codigoInforme"];
                int informeId;
                if (int.TryParse(informeRaw, out informeId) && informeId > 0)
                {
                    var seleccionado = _informeDAO.ObtenerPorId(informeId);
                    if (seleccionado != null && seleccionado.CodigoInspeccion == inspeccionId)
                        raw = seleccionado.EstacionId?.ToString();
                }
            }
            var inspeccion = _inspeccionDAO.ObtenerPorId(inspeccionId);
            if (inspeccion == null) throw new HttpException(404, "Inspección no encontrada.");
            var estaciones = new SolicitudEstacionDAO().ListarPorSolicitud(inspeccion.CodigoSolicitud)
                .Where(e => !e.InspeccionId.HasValue || e.InspeccionId == inspeccionId).ToList();
            int id;
            if (!string.IsNullOrWhiteSpace(raw) && (!int.TryParse(raw, out id) || !estaciones.Any(e => e.Id == id)))
                throw new HttpException(400, "Seleccione una estación válida para el informe.");
            var estacion = string.IsNullOrWhiteSpace(raw) ? estaciones.FirstOrDefault() : estaciones.First(e => e.Id == int.Parse(raw, CultureInfo.InvariantCulture));
            if (Request?.HttpMethod == "POST" && EsRolInspector() && estacion?.InspectorId > 0
                && !ObtenerIdsInspectorActual().Contains(estacion.InspectorId.Value))
                throw new HttpException(403, "Solo el inspector asignado a la estación puede modificar su informe.");
            return estacion?.Id;
        }

        private InspeccionInformeTecnico ObtenerInformeEstacionActual(int inspeccionId)
        {
            // Las decisiones institucionales ya identifican el informe por su ID.
            var raw = Request?.Unvalidated?.Form["codigoInforme"] ?? Request?.QueryString["codigoInforme"];
            int informeId;
            if (int.TryParse(raw, out informeId) && informeId > 0)
            {
                var informe = _informeDAO.ObtenerPorId(informeId);
                if (informe == null || informe.CodigoInspeccion != inspeccionId)
                    throw new HttpException(400, "El informe no pertenece a esta inspección.");
                if (Request?.HttpMethod == "POST" && EsRolInspector() && informe.EstacionId != ResolverEstacionInforme(inspeccionId))
                    throw new HttpException(400, "El informe no corresponde a la estación seleccionada.");
                return informe;
            }
            return _informeDAO.ObtenerUltimoPorInspeccion(inspeccionId, ResolverEstacionInforme(inspeccionId));
        }

        private bool EsInspectorApoyoLv(Inspeccion inspeccion)
        {
            return EsRolInspectorSeleccionado() && AocrAuthorizationService.EsApoyoLv(inspeccion, ObtenerIdUsuarioActual());
        }

        private static bool EsEstacionDeLaDesignacionPrincipal(Inspeccion inspeccion, SolicitudEstacionInspeccion estacion)
        {
            return !(estacion?.InspectorId > 0) || estacion.InspectorId == inspeccion.CodigoInspector;
        }

        private ActionResult ValidarEstacionLista(Inspeccion inspeccion, int? estacionId, bool escritura, bool permitirApoyo = false)
        {
            if (!_listaVerificacionService.EsRolAutorizadoLectura(ObtenerRolActual()))
                return DevolverResultadoListaVerificacionOperacionalEae(403, "No autorizado para consultar listas de verificación.");
            var estaciones = new SolicitudEstacionDAO().ListarPorSolicitud(inspeccion.CodigoSolicitud);
            var estacion = estaciones.FirstOrDefault(e => e.Id == estacionId);
            if ((estacionId.HasValue && (estacion == null ||
                    (estacion.InspeccionId.HasValue && estacion.InspeccionId != inspeccion.CodigoInspeccion)))
                || (!estacionId.HasValue && estaciones.Any()))
                return DevolverResultadoListaVerificacionOperacionalEae(400, "Seleccione una estación válida de esta inspección.");

            if (escritura)
            {
                var esApoyoLv = EsInspectorApoyoLv(inspeccion);
                var puedeOperarEstacion = esApoyoLv
                    ? permitirApoyo && EsEstacionDeLaDesignacionPrincipal(inspeccion, estacion)
                    : PuedeAccederInspeccion(inspeccion)
                        && (!(estacion?.InspectorId > 0) || ObtenerIdsInspectorActual().Contains(estacion.InspectorId.Value));
                if (!_listaVerificacionService.EsRolAutorizadoOperacion(ObtenerRolActual()) || !puedeOperarEstacion)
                    return DevolverResultadoListaVerificacionOperacionalEae(403, "Solo el responsable de la estación puede finalizar o firmar la LV. El inspector de apoyo puede guardar el borrador.");

                var actual = _listaVerificacionOperacionalEaeDAO.ObtenerUltimaPorInspeccion(inspeccion.CodigoInspeccion, estacionId);
                int codigoEnviado;
                if (!int.TryParse(Request.Unvalidated.Form["lvCodigoLista"], out codigoEnviado)
                    || codigoEnviado != (actual?.CodigoListaVerificacion ?? 0))
                    return DevolverResultadoListaVerificacionOperacionalEae(409, "La LV del formulario no coincide con la estación seleccionada. Recargue la página.");
            }
            return null;
        }

        private bool UsaFlujoListaVerificacionOperacionalEae(SolicitudAOCR solicitud)
        {
            if (solicitud == null)
            {
                return false;
            }

            // En el modulo AOCR el informe tecnico debe pasar siempre por la LV RDAC 129.
            // No se condiciona a campos opcionales de la solicitud, porque en registros
            // incompletos el bloque desaparecia de la pantalla del informe tecnico.
            if (solicitud.CodigoSolicitud > 0)
            {
                return true;
            }

            var resumenOperaciones = FirstNonEmpty(solicitud.ResumenOperacionesEae, solicitud.DescripcionOperacion);
            if (!string.IsNullOrWhiteSpace(resumenOperaciones)
                || !string.IsNullOrWhiteSpace(solicitud.AprobacionesEspeciales)
                || !string.IsNullOrWhiteSpace(solicitud.AeropuertosEcuador)
                || !string.IsNullOrWhiteSpace(solicitud.CompaniasSeleccionadas))
            {
                return true;
            }

            var tipoOperacion = solicitud.TipoOperacion ?? string.Empty;
            return tipoOperacion.IndexOf("EAE", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void HidratarListaVerificacionOperacionalEae(ListaVerificacionOperacionalEae lista, SolicitudAOCR solicitud, Inspeccion inspeccion = null)
        {
            if (lista == null)
            {
                return;
            }

            CompletarCabeceraListaVerificacionOperacionalEae(lista, solicitud, inspeccion);

            var plantilla = new ListaVerificacionCatalogService().HidratarRespuestas(lista.ItemsJson);

            UnificarNotasListaVerificacionOperacionalEae(plantilla);

            lista.Items = plantilla;
            if (string.IsNullOrWhiteSpace(lista.ResultadoGeneral))
            {
                lista.ResultadoGeneral = CalcularResultadoGeneralListaVerificacionOperacionalEae(plantilla);
            }
        }

        private static string ObtenerClavePreguntaListaVerificacionOperacionalEae(ListaVerificacionOperacionalEaeItem item)
        {
            if (item == null)
            {
                return string.Empty;
            }

            var codigoPregunta = (item.CodigoPregunta ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(codigoPregunta))
            {
                return codigoPregunta;
            }

            return (item.Codigo ?? string.Empty).Trim();
        }

        private static void UnificarNotasListaVerificacionOperacionalEae(IList<ListaVerificacionOperacionalEaeItem> items)
        {
            if (items == null || items.Count == 0)
            {
                return;
            }

            foreach (var grupo in items
                .Where(item => item != null)
                .GroupBy(ObtenerClavePreguntaListaVerificacionOperacionalEae, StringComparer.OrdinalIgnoreCase))
            {
                ListaVerificacionOperacionalEaeItem itemBase = null;
                foreach (var item in grupo.OrderBy(valor => valor.Orden))
                {
                    if (!item.EsNotaOrientacion || itemBase == null)
                    {
                        itemBase = item;
                        continue;
                    }

                    var cumplimiento = !string.IsNullOrWhiteSpace(itemBase.EstadoCumplimiento)
                        ? itemBase.EstadoCumplimiento
                        : item.EstadoCumplimiento;
                    var implementacion = !string.IsNullOrWhiteSpace(itemBase.EstadoImplementacion)
                        ? itemBase.EstadoImplementacion
                        : item.EstadoImplementacion;
                    var comentarios = !string.IsNullOrWhiteSpace(itemBase.PruebasNotasComentarios)
                        ? itemBase.PruebasNotasComentarios
                        : item.PruebasNotasComentarios;

                    itemBase.EstadoCumplimiento = NormalizarCumplimientoListaVerificacionOperacionalEae(cumplimiento);
                    itemBase.EstadoImplementacion = NormalizarImplementacionListaVerificacionOperacionalEae(implementacion);
                    itemBase.PruebasNotasComentarios = (comentarios ?? string.Empty).Trim();

                    item.EstadoCumplimiento = itemBase.EstadoCumplimiento;
                    item.EstadoImplementacion = itemBase.EstadoImplementacion;
                    item.PruebasNotasComentarios = itemBase.PruebasNotasComentarios;
                }
            }
        }

        private void CompletarCabeceraListaVerificacionOperacionalEae(ListaVerificacionOperacionalEae lista, SolicitudAOCR solicitud, Inspeccion inspeccion = null)
        {
            if (lista == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(lista.NombreEae))
            {
                lista.NombreEae = FirstNonEmpty(solicitud != null ? solicitud.NombreOperador : null, solicitud != null ? solicitud.NombreComercial : null, solicitud != null ? solicitud.RazonSocial : null);
            }

            if (string.IsNullOrWhiteSpace(lista.NumeroAocFechaValidez))
            {
                lista.NumeroAocFechaValidez = FirstNonEmpty(solicitud != null ? solicitud.NumeroAOC : null);
            }

            if (string.IsNullOrWhiteSpace(lista.DireccionEstadoExplotador))
            {
                lista.DireccionEstadoExplotador = FirstNonEmpty(solicitud != null ? solicitud.Direccion : null, solicitud != null ? solicitud.Pais : null);
            }

            // El inspector confirma el contacto del Estado y la aeronave inspeccionada.
            // No completar estos campos con el país o toda la flota del operador.

            if (string.IsNullOrWhiteSpace(lista.TipoOperacion))
            {
                lista.TipoOperacion = FirstNonEmpty(solicitud != null ? solicitud.TipoOperacion : null, solicitud != null ? solicitud.DescripcionOperacion : null);
            }

            if (lista.EstacionId.HasValue && solicitud != null && solicitud.CodigoSolicitud > 0)
            {
                try
                {
                    var estaciones = new CapaDatos.DAOs.SolicitudEstacionDAO().ListarPorSolicitud(solicitud.CodigoSolicitud);
                    var est = estaciones != null ? estaciones.FirstOrDefault(e => e.Id == lista.EstacionId.Value) : null;
                    if (est != null)
                    {
                        if (string.IsNullOrWhiteSpace(lista.EstacionCodigo))
                        {
                            lista.EstacionCodigo = est.EstacionCodigo;
                        }
                        if (string.IsNullOrWhiteSpace(lista.EstacionNombre))
                        {
                            lista.EstacionNombre = est.EstacionNombre;
                        }
                        if (!lista.FechaLista.HasValue && est.FechaInicio != default(DateTime))
                        {
                            lista.FechaLista = est.FechaInicio;
                        }
                    }
                }
                catch
                {
                }
            }

            if (!lista.FechaLista.HasValue)
            {
                lista.FechaLista = DateTime.Now;
            }

            if (string.IsNullOrWhiteSpace(lista.InspectorResponsable))
            {
                var inspeccionBase = inspeccion;
                if (inspeccionBase == null && lista.CodigoInspeccion > 0)
                {
                    try
                    {
                        inspeccionBase = _inspeccionDAO.ObtenerPorId(lista.CodigoInspeccion);
                    }
                    catch
                    {
                    }
                }

                var inspectorPrincipal = string.Empty;
                if (inspeccionBase != null)
                {
                    inspectorPrincipal = ResolverInspectorAsignadoNombre(inspeccionBase, solicitud);
                    if (string.Equals(inspectorPrincipal, "No asignado", StringComparison.OrdinalIgnoreCase))
                    {
                        inspectorPrincipal = string.Empty;
                    }
                }

                lista.InspectorResponsable = FirstNonEmpty(
                    inspectorPrincipal,
                    inspeccionBase != null ? inspeccionBase.InspectorPrincipalNombre : null,
                    solicitud != null ? solicitud.TecnicoResponsableNombre : null,
                    ObtenerUsuarioActual());
            }

            if (string.IsNullOrWhiteSpace(lista.CargoInspector))
            {
                lista.CargoInspector = FirstNonEmpty(solicitud != null ? solicitud.TecnicoResponsableTipo : null, "Tecnico / Inspector responsable");
            }
        }

        private string ObtenerResumenAeronavesSolicitud(int codigoSolicitud)
        {
            try
            {
                var aeronaves = new AeronaveSolicitudDAO().ObtenerPorSolicitud(codigoSolicitud);
                if (aeronaves == null || aeronaves.Count == 0)
                {
                    return string.Empty;
                }

                return string.Join("; ", aeronaves.Select(aeronave => string.Join(" ", new[]
                {
                    aeronave != null ? aeronave.Marca : null,
                    aeronave != null ? aeronave.Modelo : null,
                    aeronave != null ? aeronave.Serie : null,
                    aeronave != null ? aeronave.Matricula : null
                }.Where(valor => !string.IsNullOrWhiteSpace(valor)))));
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] No se pudo cargar flota para LV EAE. SolicitudId=" + codigoSolicitud + ", Error=" + ex.Message);
                return string.Empty;
            }
        }

        private sealed class OrientacionPlantillaLvEae
        {
            public string Texto { get; set; }
            public bool EsNotaOrientacion { get; set; }
            public bool EsLiteral { get; set; }
            public bool EsSubnumeral { get; set; }
        }

        private List<ListaVerificacionOperacionalEaeItem> ObtenerPlantillaListaVerificacionOperacionalEae(SolicitudAOCR solicitud)
        {
            return new ListaVerificacionCatalogService().ObtenerCatalogoPreguntas();
        }

        private List<ListaVerificacionOperacionalEaeItem> DeserializarItemsListaVerificacionOperacionalEae(string itemsJson)
        {
            if (string.IsNullOrWhiteSpace(itemsJson))
            {
                return new List<ListaVerificacionOperacionalEaeItem>();
            }

            try
            {
                return JsonConvert.DeserializeObject<List<ListaVerificacionOperacionalEaeItem>>(itemsJson) ?? new List<ListaVerificacionOperacionalEaeItem>();
            }
            catch
            {
                return new List<ListaVerificacionOperacionalEaeItem>();
            }
        }

        private static string NormalizarCumplimientoListaVerificacionOperacionalEae(string resultado)
        {
            return ListaVerificacionCatalogService.NormalizarCumplimiento(resultado);
        }

        private static string NormalizarImplementacionListaVerificacionOperacionalEae(string resultado)
        {
            return ListaVerificacionCatalogService.NormalizarImplementacion(resultado);
        }

        private static string CalcularResultadoGeneralListaVerificacionOperacionalEae(IEnumerable<ListaVerificacionOperacionalEaeItem> items)
        {
            var lista = items != null ? items.Where(item => item != null).ToList() : new List<ListaVerificacionOperacionalEaeItem>();
            if (lista.Count == 0 || lista.Any(item => string.IsNullOrWhiteSpace(item.EstadoCumplimiento) || string.IsNullOrWhiteSpace(item.EstadoImplementacion)))
            {
                return "PENDIENTE";
            }

            if (lista.Any(item => string.Equals(item.EstadoCumplimiento, "NO_SATISFACTORIO", StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.EstadoImplementacion, "NO_IMPLEMENTADO", StringComparison.OrdinalIgnoreCase)))
            {
                return "NO CONFORME";
            }

            if (lista.All(item => string.Equals(item.EstadoCumplimiento, "NO_APLICABLE", StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.EstadoImplementacion, "NO_APLICABLE", StringComparison.OrdinalIgnoreCase)))
            {
                return "NO APLICA";
            }

            return "CONFORME";
        }

        private bool ValidarPrecondicionListaVerificacionOperacionalEae(Inspeccion inspeccion, SolicitudAOCR solicitud, out ListaVerificacionOperacionalEae lista, out string mensaje)
        {
            lista = null;
            mensaje = string.Empty;

            var inspectorId = 0;
            try
            {
                inspectorId = ObtenerCodigoUsuario();
            }
            catch
            {
                inspectorId = 0;
            }

            _logger.LogInfo(
                "[LV_EAE][OPEN_IN] SolicitudId=" + (inspeccion != null ? inspeccion.CodigoSolicitud : 0) +
                "; InspectorId=" + inspectorId + ";");

            if (inspeccion == null)
            {
                mensaje = "No existe inspección asociada para abrir la LV/EAE.";
                _logger.LogWarning("[LV_EAE][OPEN_BLOCKED] SolicitudId=0; Motivo=" + mensaje + ";");
                return false;
            }

            if (!_revisionDocumentalService.PuedeInspectorAbrirFaseOperativaLv(inspeccion, solicitud))
            {
                mensaje = _revisionDocumentalService.ObtenerMensajeInspeccionNoHabilitada(inspeccion, solicitud);
                _logger.LogWarning(
                    "[LV_EAE][OPEN_BLOCKED] SolicitudId=" + inspeccion.CodigoSolicitud +
                    "; Motivo=" + mensaje + ";");
                return false;
            }

            if (!UsaFlujoListaVerificacionOperacionalEae(solicitud))
            {
                _logger.LogInfo(
                    "[LV_EAE][OPEN_OK] SolicitudId=" + inspeccion.CodigoSolicitud +
                    "; Habilitada=True;");
                return true;
            }

            lista = _listaVerificacionOperacionalEaeDAO.ObtenerUltimaPorInspeccion(inspeccion.CodigoInspeccion);
            HidratarListaVerificacionOperacionalEae(lista, solicitud, inspeccion);
            _logger.LogInfo(
                "[LV_EAE][OPEN_OK] SolicitudId=" + inspeccion.CodigoSolicitud +
                "; Habilitada=True;");
            return true;
        }

        private bool ValidarPrecondicionInformeTecnico(Inspeccion inspeccion, SolicitudAOCR solicitud, bool requiereListaFirmada, out ListaVerificacionOperacionalEae lista, out string mensaje)
        {
            lista = null;
            mensaje = string.Empty;

            if (inspeccion == null)
            {
                mensaje = "No existe inspeccion asociada para elaborar el Informe Tecnico.";
                return false;
            }

            if (!_revisionDocumentalService.PuedeInspectorAbrirFaseOperativaLv(inspeccion, solicitud))
            {
                mensaje = _revisionDocumentalService.ObtenerMensajeInspeccionNoHabilitada(inspeccion, solicitud);
                _logger.LogWarning(
                    "[INFORME_TECNICO][OPEN_BLOCKED] SolicitudId=" + inspeccion.CodigoSolicitud +
                    "; Motivo=" + mensaje + ";");
                return false;
            }

            if (!UsaFlujoListaVerificacionOperacionalEae(solicitud))
            {
                return true;
            }

            var estacionId = ResolverEstacionInforme(inspeccion.CodigoInspeccion);
            lista = _listaVerificacionOperacionalEaeDAO.ObtenerUltimaPorInspeccion(inspeccion.CodigoInspeccion, estacionId);
            HidratarListaVerificacionOperacionalEae(lista, solicitud, inspeccion);
            if (lista == null || !lista.Finalizado || (requiereListaFirmada && !lista.FirmadoTecnico))
            {
                mensaje = "Debe finalizar y firmar la LV de esta estación antes de elaborar su Informe Técnico.";
                return false;
            }

            return true;
        }

        private bool ValidarInformeTecnicoParaFinalizar(InspeccionInformeTecnico informe, out string mensaje)
        {
            mensaje = string.Empty;
            if (informe == null)
            {
                mensaje = "No existe un Informe Técnico registrado para finalizar.";
                return false;
            }

            var camposObligatorios = new[]
            {
                new { Nombre = "Antecedentes", Valor = informe.Antecedentes },
                new { Nombre = "Objetivo de la inspección", Valor = informe.Resumen },
                new { Nombre = "Base legal", Valor = informe.BaseLegal },
                new { Nombre = "Hallazgos", Valor = informe.NoConformidades },
                new { Nombre = "Desarrollo técnico", Valor = informe.Desarrollo },
                new { Nombre = "Fecha de inspección", Valor = informe.FechasInspeccionManual },
                new { Nombre = "Conclusiones", Valor = informe.Conclusiones },
                new { Nombre = "Recomendaciones", Valor = informe.Recomendaciones },
                new { Nombre = "Resultado técnico final", Valor = informe.Resultado }
            };

            var campoPendiente = camposObligatorios.FirstOrDefault(campo => string.IsNullOrWhiteSpace(campo.Valor));
            if (campoPendiente != null)
            {
                mensaje = "Complete el campo obligatorio del Informe Técnico: " + campoPendiente.Nombre + ".";
                return false;
            }

            if (!InformeTecnicoTemplateHelper.IsResultadoSatisfactorio(informe.Resultado)
                && !InformeTecnicoTemplateHelper.IsResultadoInsatisfactorio(informe.Resultado))
            {
                mensaje = "Seleccione un resultado técnico válido: SATISFACTORIO o INSATISFACTORIO.";
                return false;
            }

            if (InformeTecnicoTemplateHelper.IsResultadoInsatisfactorio(informe.Resultado)
                && string.IsNullOrWhiteSpace(InformeTecnicoTemplateHelper.NormalizeTipoResultadoInsatisfactorio(informe.TipoResultadoInsatisfactorio)))
            {
                mensaje = "Debe seleccionar si el resultado insatisfactorio requiere una nueva inspección o no requiere inspección.";
                return false;
            }


            if (InformeTecnicoTemplateHelper.IsResultadoInsatisfactorio(informe.Resultado)
                && string.IsNullOrWhiteSpace(informe.NoConformidades))
            {
                mensaje = "Registre los hallazgos técnicos del resultado insatisfactorio antes de finalizar el Informe Técnico.";
                return false;
            }

            return true;
        }

        private static void NormalizarSeccionesResultadoInformeTecnico(InspeccionInformeTecnico informe)
        {
            if (informe == null) return;
            informe.Resultado = InformeTecnicoTemplateHelper.NormalizeResultadoInformeTecnico(informe.Resultado);
            // AC-09: un cambio de resultado nunca elimina el contenido del expediente.
            if (!InformeTecnicoTemplateHelper.IsResultadoInsatisfactorio(informe.Resultado))
                informe.TipoResultadoInsatisfactorio = null;
        }

        private string ConstruirDetalleAuditoriaResultadoInforme(string mensajeBase, InspeccionInformeTecnico informe)
        {
            var detalle = string.IsNullOrWhiteSpace(mensajeBase)
                ? "Informe técnico actualizado."
                : mensajeBase.Trim();
            var resultadoLabel = InformeTecnicoTemplateHelper.GetResultadoLabel(informe != null ? informe.Resultado : null);
            if (!string.IsNullOrWhiteSpace(resultadoLabel) && !string.Equals(resultadoLabel, "Pendiente", StringComparison.OrdinalIgnoreCase))
            {
                detalle += " Resultado técnico final: " + resultadoLabel + ".";
            }

            if (informe != null && InformeTecnicoTemplateHelper.IsResultadoInsatisfactorio(informe.Resultado))
            {
                var tipoResultadoLabel = InformeTecnicoTemplateHelper.GetTipoResultadoInsatisfactorioLabel(informe.TipoResultadoInsatisfactorio);
                if (!string.IsNullOrWhiteSpace(tipoResultadoLabel))
                {
                    detalle += " Tipo de resultado insatisfactorio: " + tipoResultadoLabel + ".";
                }
            }

            detalle += " IP=" + ObtenerIpCliente();
            return detalle;
        }

        private ListaVerificacionOperacionalEae ConstruirListaVerificacionOperacionalEaeDesdeFormulario(int codigoInspeccion, System.Collections.Specialized.NameValueCollection form, ListaVerificacionOperacionalEae listaActual, SolicitudAOCR solicitud)
        {
            var items = new ListaVerificacionCatalogService().LeerRespuestasFormulario(form);

            UnificarNotasListaVerificacionOperacionalEae(items);

            int? estacionId = null;
            var estacionIdRaw = form != null ? form["lvEstacionId"] ?? form["estacionId"] : null;
            if (!string.IsNullOrWhiteSpace(estacionIdRaw) && int.TryParse(estacionIdRaw, out var estParsed) && estParsed > 0)
            {
                estacionId = estParsed;
            }
            else if (listaActual != null && listaActual.EstacionId.HasValue)
            {
                estacionId = listaActual.EstacionId;
            }

            var lista = new ListaVerificacionOperacionalEae
            {
                CodigoListaVerificacion = int.TryParse(form?["lvCodigoLista"], out var codigoEnviado) ? codigoEnviado : 0,
                Version = listaActual?.Version ?? 0,
                CodigoInspeccion = codigoInspeccion,
                SolicitudId = solicitud != null ? (int?)solicitud.CodigoSolicitud : listaActual?.SolicitudId,
                EstacionId = estacionId,
                TipoLista = "EAE",
                Vigente = true,
                EstadoLista = AocrEstadosListaVerificacion.Borrador,
                NombreEae = TomarCampoTexto(form, "lvNombreEae", 500, listaActual != null ? listaActual.NombreEae : string.Empty),
                NumeroAocFechaValidez = TomarCampoTexto(form, "lvNumeroAocFechaValidez", 500, listaActual != null ? listaActual.NumeroAocFechaValidez : string.Empty),
                DireccionEstadoExplotador = TomarCampoTexto(form, "lvDireccionEstadoExplotador", 1000, listaActual != null ? listaActual.DireccionEstadoExplotador : string.Empty),
                DireccionEstadoReconocimiento = TomarCampoTexto(form, "lvDireccionEstadoReconocimiento", 1000, listaActual != null ? listaActual.DireccionEstadoReconocimiento : string.Empty),
                TiposAeronaves = TomarCampoTexto(form, "lvTiposAeronaves", 1000, listaActual != null ? listaActual.TiposAeronaves : string.Empty),
                TipoOperacion = TomarCampoTexto(form, "lvTipoOperacion", 500, listaActual != null ? listaActual.TipoOperacion : string.Empty),
                FechaLista = ParseDateTimeSeguro(form != null ? form["lvFecha"] : null) ?? (listaActual != null ? listaActual.FechaLista : null) ?? DateTime.Now,
                InspectorResponsable = TomarCampoTexto(form, "lvInspectorResponsable", 500, listaActual != null ? listaActual.InspectorResponsable : string.Empty),
                CargoInspector = TomarCampoTexto(form, "lvCargoInspector", 500, listaActual != null ? listaActual.CargoInspector : string.Empty),
                ResumenVerificacion = TomarCampoTexto(form, "lvResumenVerificacion", 4000, listaActual != null ? listaActual.ResumenVerificacion : (solicitud != null ? solicitud.ResumenOperacionesEae : string.Empty)),
                ObservacionesGenerales = TomarCampoTexto(form, "lvObservacionesGenerales", 4000, listaActual != null ? listaActual.ObservacionesGenerales : string.Empty),
                ResultadoGeneral = CalcularResultadoGeneralListaVerificacionOperacionalEae(items),
                ItemsJson = ListaVerificacionCatalogService.SerializarRespuestas(items),
                Items = items,
                RutaPdf = listaActual != null ? listaActual.RutaPdf : string.Empty,
                RutaDocumentoFirmado = listaActual != null ? listaActual.RutaDocumentoFirmado : string.Empty,
                Finalizado = listaActual != null && listaActual.Finalizado,
                FirmadoTecnico = listaActual != null && listaActual.FirmadoTecnico
            };

            CompletarCabeceraListaVerificacionOperacionalEae(lista, solicitud);

            string mensajeCompletitud;
            lista.EstadoLista = ValidarListaVerificacionOperacionalEaeParaFinalizar(lista, out mensajeCompletitud)
                ? AocrEstadosListaVerificacion.Completa
                : AocrEstadosListaVerificacion.EnProceso;

            return lista;
        }

        private bool ValidarListaVerificacionOperacionalEaeParaFinalizar(ListaVerificacionOperacionalEae lista, out string mensaje)
        {
            return _listaVerificacionService.ValidarCompletitudParaFinalizar(lista, out mensaje);
        }

        private static string ObtenerEtiquetaItemListaVerificacionOperacionalEae(ListaVerificacionOperacionalEaeItem item)
        {
            if (item == null)
            {
                return string.Empty;
            }

            var codigo = !string.IsNullOrWhiteSpace(item.CodigoPregunta)
                ? item.CodigoPregunta.Trim()
                : (item.Codigo ?? string.Empty).Trim();
            var orientacion = (item.OrientacionEvidencia ?? string.Empty).Replace("\r\n", " ").Replace("\n", " ").Trim();
            if (orientacion.Length > 120)
            {
                orientacion = orientacion.Substring(0, 117).TrimEnd() + "...";
            }

            if (string.IsNullOrWhiteSpace(orientacion))
            {
                return codigo;
            }

            if (string.IsNullOrWhiteSpace(codigo))
            {
                return orientacion;
            }

            return codigo + " - " + orientacion;
        }

        private ListaVerificacionOperacionalEaePdfViewModel ConstruirViewModelListaVerificacionOperacionalEaePdfOficial(Inspeccion inspeccion, SolicitudAOCR solicitud, ListaVerificacionOperacionalEae lista)
        {
            EnriquecerInspectoresInformeTecnico(inspeccion, solicitud);
            HidratarListaVerificacionOperacionalEae(lista, solicitud, inspeccion);

            return new ListaVerificacionOperacionalEaePdfViewModel
            {
                Inspeccion = inspeccion,
                Solicitud = solicitud,
                ListaVerificacion = lista,
                MostrarFirmas = false,
                MostrarMarcaAguaBorrador = false,
                EstadoDocumento = FirstNonEmpty(lista != null ? lista.EstadoLista : null, "BORRADOR")
            };
        }

        private string ConstruirNombrePdfInformeTecnico(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe, string sufijo = null)
        {
            var codigoInspeccion = inspeccion != null ? inspeccion.CodigoInspeccion : 0;
            var numeroSolicitud = solicitud != null && !string.IsNullOrWhiteSpace(solicitud.NumeroSolicitud)
                ? solicitud.NumeroSolicitud
                : (inspeccion != null ? inspeccion.CodigoSolicitud.ToString(CultureInfo.InvariantCulture) : null);
            var fecha = informe != null
                ? (informe.FechaFirma1 ?? informe.FechaFinalizacion ?? informe.UpdatedAt ?? informe.CreatedAt)
                : (DateTime?)null;

            return PdfFileNameHelper.CrearNombreInformeTecnico(numeroSolicitud, codigoInspeccion, fecha, sufijo);
        }

        private string ConstruirNombrePdfListaVerificacionOperacionalEae(Inspeccion inspeccion, SolicitudAOCR solicitud, ListaVerificacionOperacionalEae lista)
        {
            var codigoInspeccion = inspeccion != null ? inspeccion.CodigoInspeccion : 0;
            var nombreEae = PdfFileNameHelper.PrimerValorNoVacio(
                lista != null ? lista.NombreEae : null,
                PdfFileNameHelper.CombinarSegmentos(solicitud != null ? solicitud.Ruc : null, solicitud != null ? solicitud.NombreOperador : null),
                PdfFileNameHelper.CombinarSegmentos(solicitud != null ? solicitud.Ruc : null, solicitud != null ? solicitud.NombreComercial : null),
                PdfFileNameHelper.CombinarSegmentos(solicitud != null ? solicitud.Ruc : null, solicitud != null ? solicitud.RazonSocial : null),
                solicitud != null ? solicitud.NombreOperador : null,
                solicitud != null ? solicitud.NombreComercial : null,
                solicitud != null ? solicitud.RazonSocial : null,
                solicitud != null ? solicitud.Ruc : null);
            var fecha = lista != null
                ? (lista.FechaFirma ?? lista.FechaFinalizacion ?? lista.UpdatedAt ?? lista.FechaLista ?? lista.CreatedAt)
                : (DateTime?)null;

            return PdfFileNameHelper.CrearNombreListaVerificacionEae(nombreEae, codigoInspeccion, fecha);
        }

        private ViewAsPdf CrearPdfListaVerificacionOperacionalEaeOficial(ListaVerificacionOperacionalEaePdfViewModel vm, string fileName = null)
        {
            return new ViewAsPdf("~/Views/ListaVerificacion/PdfListaVerificacionEaeOficial.cshtml", vm)
            {
                FileName = fileName,
                PageSize = Rotativa.Options.Size.A4,
                PageOrientation = Rotativa.Options.Orientation.Portrait,
                PageMargins = new Rotativa.Options.Margins
                {
                    Top = 0,
                    Bottom = 0,
                    Left = 0,
                    Right = 0
                },
                CustomSwitches = ConstruirSwitchesPdfListaVerificacionOperacionalEaeOficial()
            };
        }

        private byte[] GenerarPdfListaVerificacionOperacionalEae(Inspeccion inspeccion, SolicitudAOCR solicitud, ListaVerificacionOperacionalEae lista)
        {
            var vm = ConstruirViewModelListaVerificacionOperacionalEaePdfOficial(inspeccion, solicitud, lista);
            var pdf = CrearPdfListaVerificacionOperacionalEaeOficial(vm);

            return pdf.BuildFile(ControllerContext);
        }

        private string ConstruirSwitchesPdfListaVerificacionOperacionalEaeOficial()
        {
            return "--print-media-type --enable-local-file-access --disable-smart-shrinking --background --dpi 96 --encoding utf-8";
        }

        private string CrearArchivoTemporalListaVerificacionOperacionalEaeOficial(bool esHeader)
        {
            if (Server == null)
            {
                return null;
            }

            var carpetaTemporal = ObtenerDirectorioTemporalPdfBranding();
            if (!Directory.Exists(carpetaTemporal))
            {
                Directory.CreateDirectory(carpetaTemporal);
            }

            var fileName = esHeader ? "lv_eae_oficial_header.html" : "lv_eae_oficial_footer.html";
            var htmlPath = Path.Combine(carpetaTemporal, fileName);
            var html = esHeader ? ConstruirHtmlHeaderListaVerificacionOperacionalEaeOficial() : ConstruirHtmlFooterListaVerificacionOperacionalEaeOficial();

            if (string.IsNullOrWhiteSpace(html))
            {
                return null;
            }

            System.IO.File.WriteAllText(htmlPath, html, Encoding.UTF8);
            return htmlPath;
        }

        private string ConstruirHtmlHeaderListaVerificacionOperacionalEaeOficial()
        {
            return @"<!DOCTYPE html>
<html>
<head>
    <meta charset=""utf-8"" />
    <style>
        html, body { margin: 0; padding: 0; width: 100%; font-family: Arial, Helvetica, sans-serif; font-size: 8px; color: #000; }
        .header-table { width: 100%; border-collapse: collapse; table-layout: fixed; }
        .header-table td { vertical-align: top; font-weight: bold; padding: 0; }
        .header-left { width: 28%; text-align: left; }
        .header-center { width: 44%; text-align: center; }
        .header-right { width: 28%; text-align: right; }
    </style>
</head>
<body>
    <table class=""header-table"">
        <tr>
            <td class=""header-left"">Manual del Inspector de Operaciones Ecuador</td>
            <td class=""header-center"">Volumen VII – Vigilancia de explotadores extranjeros en operaciones de transporte aéreo comercial<br />Capítulo 2 – Solicitud, evaluación y aprobación de un explotador extranjero</td>
            <td class=""header-right"">Parte II - Explotadores de servicios aéreos</td>
        </tr>
    </table>
</body>
</html>";
        }

        private string ConstruirHtmlFooterListaVerificacionOperacionalEaeOficial()
        {
            return @"<!DOCTYPE html>
<html>
<head>
    <meta charset=""utf-8"" />
    <style>
        html, body { margin: 0; padding: 0; width: 100%; font-family: Arial, Helvetica, sans-serif; font-size: 8px; color: #000; }
        .footer-table { width: 100%; border-collapse: collapse; table-layout: fixed; }
        .footer-table td { vertical-align: top; font-weight: bold; padding: 0; }
        .footer-left { width: 33%; text-align: left; }
        .footer-center { width: 34%; text-align: center; }
        .footer-right { width: 33%; text-align: right; }
    </style>
    <script>
        function subst() {
            var vars = {};
            var query = document.location.search.substring(1).split('&');
            for (var i = 0; i < query.length; i++) {
                var pair = query[i].split('=', 2);
                if (pair.length === 2) {
                    vars[pair[0]] = decodeURIComponent(pair[1].replace(/\+/g, ' '));
                }
            }

            var page = parseInt(vars.page || '1', 10);
            if (isNaN(page) || page < 1) {
                page = 1;
            }

            document.getElementById('page-code').textContent = 'PII-VVII-C2-' + (8 + page);
        }
    </script>
</head>
<body onload=""subst()"">
    <table class=""footer-table"">
        <tr>
            <td class=""footer-left"">31/12/2025</td>
            <td id=""page-code"" class=""footer-center"">PII-VVII-C2-9</td>
            <td class=""footer-right"">Tercera Edición</td>
        </tr>
    </table>
</body>
</html>";
        }

        private string GuardarListaVerificacionOperacionalEaePdf(int codigoInspeccion, int version, byte[] pdfBytes)
        {
            var basePath = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_LV_EAE);
            if (!Directory.Exists(basePath))
            {
                Directory.CreateDirectory(basePath);
            }

            var fileName = string.Format("ListaVerificacionEae_{0}_v{1}_{2}.pdf", codigoInspeccion, version, DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + Guid.NewGuid().ToString("N"));
            var fullPath = Path.Combine(basePath, fileName);
            System.IO.File.WriteAllBytes(fullPath, pdfBytes ?? new byte[0]);
            return ConstruirRutaStorage(CARPETA_STORAGE_LV_EAE, fileName);
        }

        private string GuardarOReemplazarListaVerificacionOperacionalEaePdfHistorico(ListaVerificacionOperacionalEae lista, byte[] pdfBytes, int usuarioId)
        {
            var rutaRelativa = NormalizarRutaRelativaInforme(lista != null ? lista.RutaPdf : null);
            var baseDir = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_LV_EAE);

            if (!string.IsNullOrWhiteSpace(rutaRelativa))
            {
                var fullPath = ResolverRutaAbsolutaInforme(rutaRelativa);
                if (!string.IsNullOrWhiteSpace(fullPath) && EsRutaDentroDeBase(fullPath, baseDir))
                {
                    var directory = Path.GetDirectoryName(fullPath);
                    if (!string.IsNullOrWhiteSpace(directory) && !Directory.Exists(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    System.IO.File.WriteAllBytes(fullPath, pdfBytes ?? new byte[0]);
                    return rutaRelativa;
                }
            }

            var nuevaRuta = GuardarListaVerificacionOperacionalEaePdf(lista != null ? lista.CodigoInspeccion : 0, lista != null ? lista.Version : 0, pdfBytes);
            if (lista != null && lista.CodigoListaVerificacion > 0)
            {
                _listaVerificacionOperacionalEaeDAO.ActualizarRutaPdf(lista.CodigoListaVerificacion, nuevaRuta, usuarioId);
            }

            return nuevaRuta;
        }

        private string GuardarListaVerificacionOperacionalEaeFirmadaPdf(int codigoInspeccion, int version, byte[] pdfBytes)
        {
            var basePath = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_LV_EAE_FIRMADAS);
            if (!Directory.Exists(basePath))
            {
                Directory.CreateDirectory(basePath);
            }

            var fileName = string.Format("ListaVerificacionEae_{0}_v{1}_firmada_{2}.pdf", codigoInspeccion, version, DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + Guid.NewGuid().ToString("N"));
            var fullPath = Path.Combine(basePath, fileName);
            System.IO.File.WriteAllBytes(fullPath, pdfBytes ?? new byte[0]);
            return ConstruirRutaStorage(CARPETA_STORAGE_LV_EAE_FIRMADAS, fileName);
        }

        private int ObtenerNumeroPaginasPdf(byte[] pdfBytes)
        {
            if (pdfBytes == null || pdfBytes.Length == 0)
            {
                return 0;
            }

            try
            {
                using (var reader = new PdfReader(pdfBytes))
                {
                    return reader.NumberOfPages > 0 ? reader.NumberOfPages : 0;
                }
            }
            catch
            {
                return 0;
            }
        }

        private int ObtenerNumeroPaginasPdfArchivo(string rutaRelativa)
        {
            var fullPath = ResolverRutaAbsolutaInforme(rutaRelativa);
            if (string.IsNullOrWhiteSpace(fullPath) || !System.IO.File.Exists(fullPath))
            {
                return 0;
            }

            try
            {
                return ObtenerNumeroPaginasPdf(System.IO.File.ReadAllBytes(fullPath));
            }
            catch
            {
                return 0;
            }
        }

        private bool TryLeerPdfListaVerificacionOperacionalEaeFinalizada(ListaVerificacionOperacionalEae lista, out byte[] pdfBytes, out string mensaje)
        {
            pdfBytes = null;
            mensaje = null;

            if (lista == null || lista.CodigoListaVerificacion <= 0)
            {
                mensaje = "No existe una lista de verificacion operacional EAE valida para firmar.";
                return false;
            }

            var rutaRelativa = NormalizarRutaRelativaInforme(lista.RutaPdf);
            if (string.IsNullOrWhiteSpace(rutaRelativa))
            {
                mensaje = "Debe finalizar la LV/EAE para generar el PDF antes de firmar.";
                return false;
            }

            var rutaFisica = ResolverRutaAbsolutaInforme(rutaRelativa);
            var baseDir = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_LV_EAE);
            if (string.IsNullOrWhiteSpace(rutaFisica) || !EsRutaDentroDeBase(rutaFisica, baseDir))
            {
                _logger.LogError("[FIRMA_LV][RUTA_SEGURA_ERROR] RutaRegistrada=" + (lista.RutaPdf ?? string.Empty)
                    + ", RutaNormalizada=" + (rutaRelativa ?? string.Empty)
                    + ", RutaFisica=" + (rutaFisica ?? string.Empty)
                    + ", BasePermitida=" + (baseDir ?? string.Empty));
                mensaje = "La ruta del PDF de la LV/EAE no pertenece al repositorio seguro de listas de verificacion.";
                return false;
            }

            if (!System.IO.File.Exists(rutaFisica))
            {
                mensaje = "El PDF finalizado de la LV/EAE no existe en el servidor. Genere/finalice la lista antes de firmar.";
                return false;
            }

            var fileInfo = new FileInfo(rutaFisica);
            if (fileInfo.Length <= 0)
            {
                mensaje = "El PDF finalizado de la LV/EAE esta vacio o no se encuentra disponible.";
                return false;
            }

            try
            {
                pdfBytes = System.IO.File.ReadAllBytes(rutaFisica);
                var paginas = ObtenerNumeroPaginasPdf(pdfBytes);
                if (paginas <= 0)
                {
                    pdfBytes = null;
                    mensaje = "El archivo finalizado de la LV/EAE no es un PDF valido.";
                    return false;
                }

                lista.RutaPdf = rutaRelativa;
                return true;
            }
            catch (Exception ex)
            {
                pdfBytes = null;
                mensaje = "No se pudo leer el PDF finalizado de la LV/EAE: " + ex.Message;
                return false;
            }
        }

        private InspeccionInformeTecnico ConstruirContenidoPreviewInforme(int id, System.Collections.Specialized.NameValueCollection form, InspeccionInformeTecnico actual, bool puedeEditar)
        {
            return puedeEditar
                ? ConstruirInformeTecnicoDesdeFormulario(id, form, actual, false, ResolverEstacionInforme(id))
                : Newtonsoft.Json.JsonConvert.DeserializeObject<InspeccionInformeTecnico>(Newtonsoft.Json.JsonConvert.SerializeObject(actual));
        }

        private InspeccionInformeTecnico ConstruirInformeTecnicoDesdeFormulario(int codigoInspeccion, System.Collections.Specialized.NameValueCollection form, InspeccionInformeTecnico informeActual, bool guardarAdjuntos, int? estacionId)
        {
            var documentosAdjuntosItems = InformeTecnicoTemplateHelper.SplitLines(TomarDocumentosAdjuntos(form, informeActual != null ? informeActual.DocumentosAdjuntos : null)).ToList();
            var documentosAdjuntosArchivoItems = InformeTecnicoTemplateHelper.ParseDocumentosAdjuntosArchivoItems(informeActual != null ? informeActual.DocumentosAdjuntosArchivos : null).ToList();
            var otrosAdjuntos = TomarCampoTexto(form, "otrosAdjuntos", 4000, informeActual != null ? informeActual.OtrosAdjuntos : null);
            if (guardarAdjuntos)
            {
                var archivosNuevos = GuardarArchivosAdjuntosInforme(
                    codigoInspeccion,
                    informeActual != null ? informeActual.CodigoInforme : 0,
                    documentosAdjuntosArchivoItems);
                documentosAdjuntosArchivoItems.AddRange(archivosNuevos);

                foreach (var adjuntoBase in archivosNuevos
                    .Where(x => x != null && !EsCategoriaOtrosAdjuntosInforme(x.Categoria))
                    .GroupBy(x => x.Categoria, StringComparer.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(adjuntoBase.Key))
                    {
                        continue;
                    }

                    if (!documentosAdjuntosItems.Any(x => string.Equals(x, adjuntoBase.Key, StringComparison.OrdinalIgnoreCase)))
                    {
                        documentosAdjuntosItems.Add(adjuntoBase.Key);
                    }
                }

                var archivosOtrosAdjuntos = archivosNuevos
                    .Where(x => x != null && EsCategoriaOtrosAdjuntosInforme(x.Categoria))
                    .Select(x => x.NombreOriginal)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToList();
                if (archivosOtrosAdjuntos.Count > 0)
                {
                    var otrosAdjuntosItems = InformeTecnicoTemplateHelper.SplitLines(otrosAdjuntos).ToList();
                    foreach (var nombreArchivo in archivosOtrosAdjuntos)
                    {
                        if (string.IsNullOrWhiteSpace(nombreArchivo))
                        {
                            continue;
                        }

                        if (!otrosAdjuntosItems.Any(x => string.Equals(x, nombreArchivo, StringComparison.OrdinalIgnoreCase)))
                        {
                            otrosAdjuntosItems.Add(nombreArchivo);
                        }
                    }

                    otrosAdjuntos = InformeTecnicoTemplateHelper.SerializeLines(otrosAdjuntosItems);
                }
            }

            foreach (var categoriaConArchivo in documentosAdjuntosArchivoItems
                .Where(x => x != null && !EsCategoriaOtrosAdjuntosInforme(x.Categoria) && !string.IsNullOrWhiteSpace(x.Categoria))
                .Select(x => x.Categoria)
                .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!documentosAdjuntosItems.Any(x => string.Equals(x, categoriaConArchivo, StringComparison.OrdinalIgnoreCase)))
                {
                    documentosAdjuntosItems.Add(categoriaConArchivo);
                }
            }

            var documentosAdjuntosNormalizados = new HashSet<string>(
                documentosAdjuntosItems.Where(x => !string.IsNullOrWhiteSpace(x)),
                StringComparer.OrdinalIgnoreCase);
            documentosAdjuntosArchivoItems = documentosAdjuntosArchivoItems
                .Where(x => x != null
                    && !string.IsNullOrWhiteSpace(x.NombreOriginal)
                    && (EsCategoriaOtrosAdjuntosInforme(x.Categoria) || documentosAdjuntosNormalizados.Contains(x.Categoria)))
                .GroupBy(x => new
                {
                    Categoria = (x.Categoria ?? string.Empty).Trim().ToUpperInvariant(),
                    NombreOriginal = (x.NombreOriginal ?? string.Empty).Trim().ToUpperInvariant(),
                    NombreFisico = (x.NombreFisico ?? string.Empty).Trim().ToUpperInvariant()
                })
                .Select(g => g.First())
                .ToList();
            var documentosAdjuntos = InformeTecnicoTemplateHelper.SerializeLines(documentosAdjuntosItems);
            var resultadoInforme = InformeTecnicoTemplateHelper.NormalizeResultadoInformeTecnico(
                TomarCampoTexto(form, "resultado", 120, informeActual != null ? informeActual.Resultado : null));
            var tipoResultadoInsatisfactorio = InformeTecnicoTemplateHelper.NormalizeTipoResultadoInsatisfactorio(
                TomarCampoTexto(form, "tipoResultadoInsatisfactorio", 30, informeActual != null ? informeActual.TipoResultadoInsatisfactorio : null));
            if (!string.Equals(resultadoInforme, "INSATISFACTORIO", StringComparison.OrdinalIgnoreCase))
            {
                tipoResultadoInsatisfactorio = null;
            }

            var informeFormulario = new InspeccionInformeTecnico
            {
                CodigoInspeccion = codigoInspeccion,
                EstacionId = estacionId,
                CodigoInforme = informeActual?.CodigoInforme ?? 0,
                Titulo = TomarCampoTexto(form, "titulo", 250, informeActual != null ? informeActual.Titulo : null),
                Resumen = TomarCampoTexto(form, "resumen", 8000, informeActual != null ? informeActual.Resumen : null),
                Antecedentes = TomarCampoTexto(form, "antecedentes", 8000, informeActual != null ? informeActual.Antecedentes : null),
                BaseLegal = TomarCampoTexto(form, "baseLegal", 8000, informeActual != null ? informeActual.BaseLegal : null),
                Alcance = informeActual != null ? informeActual.Alcance : null,
                Desarrollo = TomarCampoTexto(form, "desarrollo", 12000, informeActual != null ? informeActual.Desarrollo : null),
                Evidencias = TomarCampoTexto(form, "evidencias", 12000, informeActual != null ? informeActual.Evidencias : null),
                NumeroLicenciaInspector = TomarCampoTexto(form, "numeroLicenciaInspector", 120, informeActual != null ? informeActual.NumeroLicenciaInspector : null),
                TrabajosRealizados = TomarCampoTexto(form, "trabajosRealizados", 12000, informeActual != null ? informeActual.TrabajosRealizados : null),
                FechasInspeccionManual = TomarCampoTexto(form, "fechasInspeccionManual", 500, informeActual != null ? informeActual.FechasInspeccionManual : null),
                EstacionesInspeccionManual = informeActual != null ? informeActual.EstacionesInspeccionManual : null,
                OperacionComercial = TomarCampoTexto(form, "operacionComercial", 500, informeActual != null ? informeActual.OperacionComercial : null),
                ServiciosEstaciones = TomarServiciosEstaciones(form, informeActual != null ? informeActual.ServiciosEstaciones : null),
                Notas = TomarCampoTexto(form, "notas", 8000, informeActual != null ? informeActual.Notas : null),
                NoConformidades = TomarCampoTexto(form, "noConformidades", 8000, informeActual != null ? informeActual.NoConformidades : null),
                DocumentosAdjuntos = documentosAdjuntos,
                DocumentosAdjuntosArchivos = InformeTecnicoTemplateHelper.SerializeDocumentosAdjuntosArchivoItems(documentosAdjuntosArchivoItems),
                OtrosAdjuntos = otrosAdjuntos,
                Resultado = resultadoInforme,
                TipoResultadoInsatisfactorio = tipoResultadoInsatisfactorio,
                Observaciones = informeActual != null ? informeActual.Observaciones : null,
                Conclusiones = TomarCampoTexto(form, "conclusiones", 8000, informeActual != null ? informeActual.Conclusiones : null),
                Recomendaciones = TomarCampoTexto(form, "recomendaciones", 8000, informeActual != null ? informeActual.Recomendaciones : null),
                RutaPdf = informeActual != null ? informeActual.RutaPdf : null,
                EstadoInforme = informeActual != null ? informeActual.EstadoInforme : "BORRADOR_INFORME",
                Finalizado = informeActual != null && informeActual.Finalizado,
                CorreoEnviado = informeActual != null && informeActual.CorreoEnviado
            };

            NormalizarSeccionesResultadoInformeTecnico(informeFormulario);
            return informeFormulario;
        }

        private InformeTecnicoModalVm ConstruirInformeTecnicoModalViewModel(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe, ListaVerificacionOperacionalEae listaVerificacion, IList<DocumentoInspeccion> documentosSolicitante)
        {
            var usaFlujoLv = UsaFlujoListaVerificacionOperacionalEae(solicitud);
            var rutaInformeDisponible = ResolverRutaRelativaInformeDisponible(
                informe != null ? informe.RutaDocumentoFirmado : null,
                inspeccion != null ? RutaInformeGeneralCompatible(inspeccion) : null,
                informe != null ? informe.RutaPdf : null);
            var estadoInforme = !string.IsNullOrWhiteSpace(informe != null ? informe.EstadoInforme : null)
                ? informe.EstadoInforme
                : (informe != null && informe.Finalizado ? "GENERADO" : "BORRADOR_INFORME");
            var estadoLista = !usaFlujoLv
                ? "NO_APLICA"
                : FirstNonEmpty(
                    listaVerificacion != null ? listaVerificacion.EstadoLista : null,
                    listaVerificacion != null && listaVerificacion.Finalizado ? "LV_FINALIZADA" : null,
                    "LV_BORRADOR");
            var puedeEditarInformeTecnico = PuedeEditarInformeTecnicoModal(inspeccion) && InformePuedeEditarsePorInspector(informe);
            var estadoRevisionDocumental = ObtenerEstadoRevisionDocumentalSeguro(inspeccion != null ? inspeccion.CodigoSolicitud : 0);
            var puedeAbrirLvEae = _revisionDocumentalService.PuedeInspectorAbrirFaseOperativaLv(inspeccion);
            var puedeAbrirInformeTecnico = puedeAbrirLvEae
                && (!usaFlujoLv || (listaVerificacion != null && listaVerificacion.Finalizado && listaVerificacion.FirmadoTecnico));
            var mensajeBloqueo = (EsRolInspector() || EsAdmin()) && !puedeEditarInformeTecnico
                ? ObtenerMensajeBloqueoEdicionInformeTecnico(informe)
                : string.Empty;
            if (string.IsNullOrWhiteSpace(mensajeBloqueo) && !puedeAbrirInformeTecnico && !string.IsNullOrWhiteSpace(estadoRevisionDocumental.MensajeBloqueoDocumental))
            {
                mensajeBloqueo = estadoRevisionDocumental.MensajeBloqueoDocumental;
            }

            return new InformeTecnicoModalVm
            {
                CodigoInspeccion = inspeccion != null ? inspeccion.CodigoInspeccion : 0,
                Inspeccion = inspeccion ?? new Inspeccion(),
                Solicitud = solicitud ?? new SolicitudAOCR(),
                InformeTecnico = informe ?? new InspeccionInformeTecnico
                {
                    CodigoInspeccion = inspeccion != null ? inspeccion.CodigoInspeccion : 0,
                    Titulo = "INFORME TÉCNICO AOCR"
                },
                ListaVerificacion = listaVerificacion ?? new ListaVerificacionOperacionalEae
                {
                    CodigoInspeccion = inspeccion != null ? inspeccion.CodigoInspeccion : 0,
                    EstadoLista = "LV_BORRADOR"
                },
                DocumentosSolicitante = documentosSolicitante ?? new List<DocumentoInspeccion>(),
                UsaFlujoListaVerificacionOperacionalEae = usaFlujoLv,
                LvEaeFinalizada = !usaFlujoLv || (listaVerificacion != null && listaVerificacion.Finalizado),
                PuedeGestionarInformeTecnico = PuedeGestionarInformeTecnicoModal(inspeccion),
                PuedeEditarInformeTecnico = puedeEditarInformeTecnico,
                ExisteInformeTecnico = informe != null && informe.CodigoInforme > 0,
                ExistePdfInformeTecnico = !string.IsNullOrWhiteSpace(rutaInformeDisponible),
                EstadoInformeTecnico = estadoInforme,
                EstadoListaVerificacion = estadoLista,
                CodigoInformeTecnico = informe != null && informe.CodigoInforme > 0 ? (int?)informe.CodigoInforme : null,
                MensajeBloqueo = mensajeBloqueo,
                UrlGuardar = Url.Action("GuardarInformeTecnico", "Inspeccion", new { estacionId = informe?.EstacionId }),
                UrlPrevisualizar = Url.Action("PrevisualizarInformeTecnico", "Inspeccion", new { estacionId = informe?.EstacionId }),
                UrlVerPdf = inspeccion != null && inspeccion.CodigoInspeccion > 0
                    ? Url.Action("VerInforme", "Inspeccion", new { id = inspeccion.CodigoInspeccion, estacionId = informe?.EstacionId })
                    : string.Empty,
                UrlDescargarPdf = inspeccion != null && inspeccion.CodigoInspeccion > 0
                    ? Url.Action("DescargarInforme", "Inspeccion", new { id = inspeccion.CodigoInspeccion, estacionId = informe?.EstacionId })
                    : string.Empty,
                FirmaInspectorPanel = ConstruirFirmaInspectorPanelViewModel(inspeccion, solicitud, informe, listaVerificacion),
                TieneDocumentosObservados = estadoRevisionDocumental.TieneDocumentosObservados,
                TieneDocumentosSubsanadosPendientes = estadoRevisionDocumental.TieneDocumentosSubsanadosPendientes,
                DocumentacionAprobada = estadoRevisionDocumental.DocumentacionAprobada,
                PuedeAbrirLvEae = puedeAbrirLvEae,
                PuedeAbrirInformeTecnico = puedeAbrirInformeTecnico,
                MensajeBloqueoDocumental = estadoRevisionDocumental.MensajeBloqueoDocumental
            };
        }

        private DireccionJefaturaPanelVm ConstruirDireccionJefaturaPanelViewModel(Inspeccion inspeccion, InspeccionInformeTecnico informe)
        {
            var estadoInformeTecnico = !string.IsNullOrWhiteSpace(informe != null ? informe.EstadoInforme : null)
                ? informe.EstadoInforme
                : (informe != null && informe.Finalizado ? "GENERADO" : "BORRADOR");
            var informeEnviadoADirdac = InformeEstaEnviadoADirdac(informe);
            var informeDevueltoDireccion = string.Equals(estadoInformeTecnico, "DEVUELTO_DIRECCION", StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoInformeTecnico, AocrEstadosProceso.InformeTecnicoDevueltoInspector, StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoInformeTecnico, "RECHAZADO_DIRDAC", StringComparison.OrdinalIgnoreCase);
            var informeAprobadoDireccion = string.Equals(estadoInformeTecnico, "APROBADO_COORDINADOR", StringComparison.OrdinalIgnoreCase)
                || InformeTieneDecisionInstitucionalFinal(informe);
            var notificacionFormalDirdac = informe != null && informeEnviadoADirdac && informe.CorreoEnviado;
            var esRolDireccionOJefatura = EsRolDireccionOJefatura();
            var puedeTomarDecisionInstitucionalFinal = EsRolDcavSeleccionado() && InformePuedeTomarDecisionInstitucionalFinal(informe);
            var puedeEnviarADirdac = (EsAdmin() || EsRolInspector() || esRolDireccionOJefatura)
                && informe != null
                && informe.Finalizado
                && informe.FirmadoInspector
                && !informeEnviadoADirdac
                && !InformeEstaDevueltoParaCorreccion(informe)
                && !informeAprobadoDireccion;
            var puedeReintentarNotificacionDirdac = (EsAdmin() || UsuarioTieneAlMenosUnRol(ROL_COORD, ROL_COORD_ALIAS, ROL_COORD_GRUPO) || esRolDireccionOJefatura)
                && informe != null
                && informe.Finalizado
                && informeEnviadoADirdac
                && !notificacionFormalDirdac
                && !informeAprobadoDireccion;

            return new DireccionJefaturaPanelVm
            {
                CodigoInspeccion = inspeccion != null ? inspeccion.CodigoInspeccion : 0,
                InformeTecnico = informe ?? new InspeccionInformeTecnico
                {
                    CodigoInspeccion = inspeccion != null ? inspeccion.CodigoInspeccion : 0
                },
                EsDirdac = esRolDireccionOJefatura,
                EsRolDireccionOJefatura = esRolDireccionOJefatura,
                EsInspectorTecnico = EsRolInspector(),
                RolUsuarioActual = ObtenerRolActual(),
                PuedeEnviarADirdac = puedeEnviarADirdac,
                PuedeReintentarNotificacionDirdac = puedeReintentarNotificacionDirdac,
                PuedeFirmarDirdac = puedeTomarDecisionInstitucionalFinal,
                PuedeTomarDecisionInstitucionalFinal = puedeTomarDecisionInstitucionalFinal,
                InformeEnviadoADirdac = informeEnviadoADirdac,
                InformeAprobadoDireccion = informeAprobadoDireccion,
                InformeDevueltoDireccion = informeDevueltoDireccion,
                EstadoInformeTecnico = estadoInformeTecnico,
                RutaInformeVisual = ResolverRutaRelativaInformeDisponible(
                    informe != null ? informe.RutaDocumentoFirmado : null,
                    inspeccion != null ? RutaInformeGeneralCompatible(inspeccion) : null,
                    informe != null ? informe.RutaPdf : null)
            };
        }

        private PendienteRevisionDireccionItemViewModel ConstruirPendienteRevisionDireccionItem(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe)
        {
            var codigoSolicitud = solicitud != null ? solicitud.CodigoSolicitud : (inspeccion != null ? inspeccion.CodigoSolicitud : 0);
            var workflow = codigoSolicitud > 0 ? _direccionWorkflowRouter.ObtenerAccionSiguiente(codigoSolicitud) : null;
            var urlAccion = ConstruirUrlAccionDireccion(workflow, informe, codigoSolicitud);
            var etiquetaAccion = ObtenerEtiquetaAccionDireccion(workflow);
            var iconoAccion = ObtenerIconoAccionDireccion(workflow);
            if (informe != null && informe.FirmadoInspector && !informe.FirmadoDirdac)
            {
                urlAccion = ConstruirUrlRevisionDireccion(informe.CodigoInforme);
                etiquetaAccion = "Revisar siguiente informe";
            }

            return new PendienteRevisionDireccionItemViewModel
            {
                EstacionInforme = informe?.EstacionesInspeccionManual,
                CodigoInforme = informe != null ? informe.CodigoInforme : 0,
                CodigoInspeccion = inspeccion != null ? inspeccion.CodigoInspeccion : 0,
                CodigoSolicitud = codigoSolicitud,
                NumeroSolicitud = ObtenerNumeroSolicitudVisible(solicitud),
                NombreOperadora = FirstNonEmpty(solicitud != null ? solicitud.RazonSocial : null, solicitud != null ? solicitud.NombreOperador : null, "No disponible"),
                NombreInspector = FirstNonEmpty(
                    informe != null ? informe.UsuarioFirma1 : null,
                    inspeccion != null ? inspeccion.InspectorPrincipalNombre : null,
                    solicitud != null ? solicitud.TecnicoResponsableNombre : null,
                    "No disponible"),
                FechaFirmaInspector = informe != null ? informe.FechaFirma1 : null,
                ResultadoTecnicoFinal = FirstNonEmpty(informe != null ? informe.Resultado : null, inspeccion != null ? inspeccion.Resultado : null, "No definido"),
                EstadoInforme = FirstNonEmpty(informe != null ? informe.EstadoInforme : null, "BORRADOR"),
                NotificacionFormalEnviada = informe != null && informe.CorreoEnviado,
                UrlRevision = urlAccion,
                EtiquetaAccionPrincipal = etiquetaAccion,
                IconoAccionPrincipal = iconoAccion,
                AccionSiguienteDireccion = workflow != null ? workflow.Accion.ToString() : string.Empty,
                MotivoAccionSiguiente = workflow != null ? workflow.Motivo : string.Empty,
                UrlPdfInformeFirmadoInspector = informe != null && informe.CodigoInforme > 0
                    ? Url.Action("VerInformeFirmadoInspectorDireccion", "Inspeccion", new { codigoInforme = informe.CodigoInforme })
                    : string.Empty
            };
        }

        private string ConstruirUrlAccionDireccion(DireccionWorkflowSiguiente workflow, InspeccionInformeTecnico informe, int codigoSolicitud)
        {
            if (workflow == null)
            {
                return codigoSolicitud > 0 ? Url.Action("Detalle", "SolicitudAOCR", new { id = codigoSolicitud }) : string.Empty;
            }

            switch (workflow.Accion)
            {
                case DireccionWorkflowAccion.RevisionDireccion:
                    var codigoInforme = workflow.Contexto != null && workflow.Contexto.InformeTecnicoId.HasValue
                        ? workflow.Contexto.InformeTecnicoId.Value
                        : (informe != null ? informe.CodigoInforme : 0);
                    return codigoInforme > 0
                        ? ConstruirUrlRevisionDireccion(codigoInforme)
                        : (codigoSolicitud > 0 ? Url.Action("Detalle", "SolicitudAOCR", new { id = codigoSolicitud }) : string.Empty);
                case DireccionWorkflowAccion.ValidarAocr:
                case DireccionWorkflowAccion.FirmarAocr:
                case DireccionWorkflowAccion.FirmarCondiciones:
                    return codigoSolicitud > 0
                        ? Url.Action("Index", "FirmaAocr", new { solicitudId = codigoSolicitud })
                        : string.Empty;
                case DireccionWorkflowAccion.DocumentosFirmados:
                    return codigoSolicitud > 0
                        ? Url.Action("GeneradasFirmadas", "SolicitudAOCR", new { solicitudId = codigoSolicitud })
                        : string.Empty;
                default:
                    return codigoSolicitud > 0 ? Url.Action("Detalle", "SolicitudAOCR", new { id = codigoSolicitud }) : string.Empty;
            }
        }

        private static string ObtenerEtiquetaAccionDireccion(DireccionWorkflowSiguiente workflow)
        {
            if (workflow == null)
            {
                return "Abrir tramite";
            }

            switch (workflow.Accion)
            {
                case DireccionWorkflowAccion.RevisionDireccion:
                    return "Revisar informe";
                case DireccionWorkflowAccion.ValidarAocr:
                    return "Firma institucional AOCR";
                case DireccionWorkflowAccion.FirmarAocr:
                    return "Firma institucional AOCR";
                case DireccionWorkflowAccion.FirmarCondiciones:
                    return "Firmar condiciones";
                case DireccionWorkflowAccion.DocumentosFirmados:
                    return "Ver documentos";
                default:
                    return "Abrir tramite";
            }
        }

        private static string ObtenerIconoAccionDireccion(DireccionWorkflowSiguiente workflow)
        {
            if (workflow == null)
            {
                return "fas fa-route";
            }

            switch (workflow.Accion)
            {
                case DireccionWorkflowAccion.RevisionDireccion:
                    return "fas fa-balance-scale";
                case DireccionWorkflowAccion.ValidarAocr:
                    return "fas fa-stamp";
                case DireccionWorkflowAccion.FirmarAocr:
                case DireccionWorkflowAccion.FirmarCondiciones:
                    return "fas fa-signature";
                case DireccionWorkflowAccion.DocumentosFirmados:
                    return "fas fa-file-circle-check";
                default:
                    return "fas fa-route";
            }
        }

        private RevisionInformeTecnicoDireccionViewModel ConstruirRevisionInformeTecnicoDireccionViewModel(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe, IList<InspeccionHistorialEstado> historial)
        {
            var historialResumen = (historial ?? new List<InspeccionHistorialEstado>())
                .Where(h => h != null && EsHistorialRelacionadoConInformeTecnico(h))
                .OrderByDescending(h => h.FechaCambio)
                .Take(8)
                .Select(h => new HistorialInformeViewModel
                {
                    EstadoAnterior = FirstNonEmpty(h.EstadoAnterior, "-"),
                    EstadoNuevo = FirstNonEmpty(h.EstadoNuevo, "-"),
                    Observacion = FirstNonEmpty(h.Observacion, "Sin observaciones adicionales."),
                    Origen = FirstNonEmpty(h.Origen, "SIN_ORIGEN"),
                    UsuarioNombre = FirstNonEmpty(h.UsuarioNombre, "Sistema"),
                    FechaCambio = h.FechaCambio
                })
                .ToList();

            var codigoSolicitud = solicitud != null ? solicitud.CodigoSolicitud : (inspeccion != null ? inspeccion.CodigoSolicitud : 0);
            var disponibilidadAocr = codigoSolicitud > 0
                ? _generacionAocrService.Evaluar(codigoSolicitud, ObtenerCodigoUsuario(), ObtenerRolesActualesParaGeneracionAocr())
                : null;
            var aocrYaGenerada = disponibilidadAocr != null && disponibilidadAocr.YaGenerado;
            var disponibilidadPdfFirmadoInspector = ObtenerDisponibilidadPdfFirmadoInspectorDireccion(informe);
            var esDcav = EsRolDcavSeleccionado();
            var condiciones = esDcav && codigoSolicitud > 0
                ? new AocrDocumentoGeneradoDAO().ObtenerUltimoPorSolicitudTipo(codigoSolicitud, "CONDICIONES_LIMITACIONES")
                : null;
            var revisaEstacionesParaFirmaCl = DocumentosFinalesWorkflowDAO.CondicionesPendientesFirmaDePaquete(condiciones);
            var validacion = new AocrFlujoValidacionService();
            var siguienteInforme = revisaEstacionesParaFirmaCl && informe != null
                ? validacion.ObtenerSiguienteInformePendienteDcav(codigoSolicitud, informe.CodigoInforme)
                : null;
            var puedeIrAFirmaCl = revisaEstacionesParaFirmaCl && siguienteInforme == null
                && validacion.PuedePrepararDocumentosFinales(codigoSolicitud, out _, requiereAprobacion: true);

            RegistrarTrazaGeneracionAocr("RevisionDireccion", disponibilidadAocr);

            return new RevisionInformeTecnicoDireccionViewModel
            {
                CodigoInforme = informe != null ? informe.CodigoInforme : 0,
                CodigoInspeccion = inspeccion != null ? inspeccion.CodigoInspeccion : 0,
                CodigoSolicitud = codigoSolicitud,
                NumeroSolicitud = ObtenerNumeroSolicitudVisible(solicitud),
                NombreOperadora = FirstNonEmpty(solicitud != null ? solicitud.RazonSocial : null, solicitud != null ? solicitud.NombreOperador : null, "No disponible"),
                NombreInspector = FirstNonEmpty(
                    informe != null ? informe.UsuarioFirma1 : null,
                    inspeccion != null ? inspeccion.InspectorPrincipalNombre : null,
                    solicitud != null ? solicitud.TecnicoResponsableNombre : null,
                    "No disponible"),
                FechaFirmaInspector = informe != null ? informe.FechaFirma1 : null,
                EstadoSolicitud = FirstNonEmpty(solicitud != null ? solicitud.Estado : null, disponibilidadAocr != null ? disponibilidadAocr.EstadoSolicitud : null, "No definido"),
                EstadoInspeccion = FirstNonEmpty(inspeccion != null ? inspeccion.Estado : null, disponibilidadAocr != null ? disponibilidadAocr.EstadoInspeccion : null, "No definido"),
                EstadoInforme = FirstNonEmpty(informe != null ? informe.EstadoInforme : null, "BORRADOR"),
                ResultadoTecnicoFinal = FirstNonEmpty(informe != null ? informe.Resultado : null, inspeccion != null ? inspeccion.Resultado : null, "No definido"),
                TipoResultadoInsatisfactorio = FirstNonEmpty(informe != null ? informe.TipoResultadoInsatisfactorio : null, "No aplica"),
                Antecedentes = FirstNonEmpty(informe != null ? informe.Antecedentes : null, "No registra antecedentes."),
                Objetivo = FirstNonEmpty(informe != null ? informe.Resumen : null, informe != null ? informe.TrabajosRealizados : null, "No registra objetivo técnico."),
                BaseLegal = FirstNonEmpty(informe != null ? informe.BaseLegal : null, "No registrada en el informe original."),
                DesarrolloTecnico = FirstNonEmpty(informe != null ? InformeTecnicoTemplateHelper.ConsolidarTexto(informe.Alcance, informe.Desarrollo) : null, informe != null ? informe.Evidencias : null, "No registra desarrollo técnico."),
                Hallazgos = FirstNonEmpty(informe != null ? informe.NoConformidades : null, inspeccion != null ? inspeccion.HallazgosPrincipales : null, "Sin hallazgos registrados en el informe."),
                Conclusiones = FirstNonEmpty(informe != null ? InformeTecnicoTemplateHelper.ConsolidarTexto(informe.Conclusiones, informe.Observaciones) : null, "Sin conclusiones registradas."),
                Recomendaciones = FirstNonEmpty(informe != null ? informe.Recomendaciones : null, "Sin recomendaciones registradas."),
                UrlPdfInformeFirmadoInspector = informe != null && informe.CodigoInforme > 0 && disponibilidadPdfFirmadoInspector.Disponible
                    ? Url.Action("VerInformeFirmadoInspectorDireccion", "Inspeccion", new { codigoInforme = informe.CodigoInforme })
                    : string.Empty,
                UrlDescargarPdfInformeFirmadoInspector = informe != null && informe.CodigoInforme > 0 && disponibilidadPdfFirmadoInspector.Disponible
                    ? Url.Action("DescargarInformeFirmadoInspectorDireccion", "Inspeccion", new { codigoInforme = informe.CodigoInforme })
                    : string.Empty,
                InformeFirmadoInspectorDisponible = disponibilidadPdfFirmadoInspector.Disponible,
                MensajePdfFirmadoInspector = disponibilidadPdfFirmadoInspector.Mensaje,
                PuedeAprobarDecisionFinal = esDcav && InformePuedeTomarDecisionInstitucionalFinal(informe) && disponibilidadPdfFirmadoInspector.Disponible,
                PuedeDevolverConObservacion = esDcav && InformePuedeTomarDecisionInstitucionalFinal(informe),
                RevisaEstacionesParaFirmaCl = revisaEstacionesParaFirmaCl,
                Estacion = informe?.EstacionesInspeccionManual,
                UrlSiguienteEstacion = siguienteInforme != null
                    ? Url.Action("RevisionDireccion", new { codigoInforme = siguienteInforme.CodigoInforme, estacionId = siguienteInforme.EstacionId })
                    : null,
                UrlAprobacionFinalCl = puedeIrAFirmaCl ? Url.Action("Index", "FirmaAocr", new { solicitudId = codigoSolicitud }) : null,
                PuedeReenviarNotificacionRt = false,
                RequiereFirmaDireccion = false,
                NotificadoRt = informe != null && informe.NotificadoRt,
                FechaNotificacionRt = informe != null ? informe.FechaNotificacionRt : null,
                EstadoAocr = ObtenerEstadoAocrVisibleRevision(solicitud, disponibilidadAocr),
                PuedeGenerarAocr = disponibilidadAocr != null && disponibilidadAocr.Habilitado,
                AocrYaGenerada = aocrYaGenerada,
                MotivoBloqueoGenerarAocr = disponibilidadAocr != null ? disponibilidadAocr.Motivo : string.Empty,
                UrlDetalleSolicitudAocr = codigoSolicitud > 0 ? Url.Action("Detalle", "SolicitudAOCR", new { id = codigoSolicitud }) : string.Empty,
                UrlVistaPreviaAocr = aocrYaGenerada && codigoSolicitud > 0 ? Url.Action("DescargarAOCRGenerada", "SolicitudAOCR", new { id = codigoSolicitud, vistaPrevia = true }) : string.Empty,
                ObservacionDireccion = string.Empty,
                UrlVolverPendientes = ConstruirUrlPendientesDireccion(),
                RolUsuarioActual = ObtenerRolActual(),
                Historial = historialResumen
            };
        }

        private IEnumerable<string> ObtenerRolesActualesParaGeneracionAocr()
        {
            var roles = new List<string>();
            if (User == null)
            {
                return roles;
            }

            var rolesConocidos = new[]
            {
                ROL_ADMIN,
                ROL_DIRDAC,
                ROL_DIRECCION,
                ROL_DIRECCION_JEFATURA_TECNICA,
                ROL_DIRECTOR,
                ROL_DIRECTOR_GENERAL,
                ROL_JEFATURA,
                ROL_JEFE,
                ROL_INSPECTOR,
                ROL_COORD,
                ROL_COORD_ALIAS,
                ROL_COORD_GRUPO
            };

            foreach (var rol in rolesConocidos)
            {
                if (User.IsInRole(rol) && !roles.Contains(rol, StringComparer.OrdinalIgnoreCase))
                {
                    roles.Add(rol);
                }
            }

            if (EsRolDireccionOJefatura() && !roles.Contains("DireccionJefaturaTecnica", StringComparer.OrdinalIgnoreCase))
            {
                roles.Add("DireccionJefaturaTecnica");
            }

            return roles;
        }

        private static string ObtenerEstadoAocrVisibleRevision(SolicitudAOCR solicitud, GeneracionAOCRService.Disponibilidad disponibilidadAocr)
        {
            if (disponibilidadAocr != null && disponibilidadAocr.YaGenerado)
            {
                return "AOCR generada";
            }

            var estadoNormalizado = EstadoSolicitud.Normalizar(solicitud != null ? solicitud.Estado : null);
            if (string.Equals(estadoNormalizado, EstadoSolicitud.AOCR_EnElaboracion, StringComparison.OrdinalIgnoreCase))
            {
                return "Pendiente de generación";
            }

            if (string.Equals(estadoNormalizado, EstadoSolicitud.AOCR_EnRevision, StringComparison.OrdinalIgnoreCase))
            {
                return "AOCR en revisión";
            }

            if (string.Equals(estadoNormalizado, EstadoSolicitud.AOCR_Validado, StringComparison.OrdinalIgnoreCase))
            {
                return "AOCR validada";
            }

            if (string.Equals(estadoNormalizado, EstadoSolicitud.AOCR_Legalizado, StringComparison.OrdinalIgnoreCase))
            {
                return "AOCR legalizada";
            }

            if (disponibilidadAocr != null && disponibilidadAocr.Habilitado)
            {
                return "Disponible para generar";
            }

            return (solicitud != null && !string.IsNullOrWhiteSpace(solicitud.Estado))
                ? solicitud.Estado
                : "No habilitada";
        }

        private static void RegistrarTrazaGeneracionAocr(string origen, GeneracionAOCRService.Disponibilidad disponibilidad)
        {
            if (disponibilidad == null)
            {
                System.Diagnostics.Debug.WriteLine("[GenerarAOCR] Origen=" + (origen ?? "Desconocido") + " Disponibilidad=null");
                return;
            }

            var informeId = disponibilidad.InformeAprobado != null ? disponibilidad.InformeAprobado.CodigoInforme : 0;
            System.Diagnostics.Debug.WriteLine("[GenerarAOCR] Origen=" + (origen ?? "Desconocido")
                + " SolicitudId=" + (disponibilidad.Solicitud != null ? disponibilidad.Solicitud.CodigoSolicitud : 0)
                + " InspeccionId=" + (disponibilidad.InspeccionAprobada != null ? disponibilidad.InspeccionAprobada.CodigoInspeccion : 0)
                + " InformeTecnicoId=" + informeId
                + " EstadoSolicitud=" + (disponibilidad.EstadoSolicitud ?? string.Empty)
                + " EstadoInspeccion=" + (disponibilidad.EstadoInspeccion ?? string.Empty)
                + " EstadoInforme=" + (disponibilidad.EstadoInforme ?? string.Empty)
                + " ResultadoTecnicoFinal=" + (disponibilidad.ResultadoTecnicoFinal ?? string.Empty)
                + " AprobadoDireccion=" + disponibilidad.AprobadoDireccion
                + " AprobadoDIRDAC=" + disponibilidad.AprobadoDirdac
                + " TieneObservacionesPendientes=" + disponibilidad.TieneObservacionesPendientes
                + " ExisteAOCR=" + disponibilidad.YaGenerado
                + " PuedeGenerarAOCR=" + disponibilidad.Habilitado
                + " MotivoBloqueo=" + (disponibilidad.Motivo ?? string.Empty));
        }

        private bool EsHistorialRelacionadoConInformeTecnico(InspeccionHistorialEstado historial)
        {
            var origen = FirstNonEmpty(historial != null ? historial.Origen : null, string.Empty);
            if (string.IsNullOrWhiteSpace(origen))
            {
                return false;
            }

            return origen.IndexOf("INFORME_TECNICO", StringComparison.OrdinalIgnoreCase) >= 0
                || origen.IndexOf("INFORME_", StringComparison.OrdinalIgnoreCase) >= 0
                || string.Equals(origen, "FIRMA_DIGITAL_INSPECTOR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(origen, "FIRMA_DIGITAL_DIRDAC", StringComparison.OrdinalIgnoreCase)
                || string.Equals(origen, "REENVIO_NOTIFICACION_RT", StringComparison.OrdinalIgnoreCase);
        }

        private void RegistrarAperturaRevisionInstitucionalSiCorresponde(Inspeccion inspeccion, InspeccionInformeTecnico informe, IList<InspeccionHistorialEstado> historial)
        {
            if (inspeccion == null || informe == null)
            {
                return;
            }

            var usuarioId = ObtenerCodigoUsuario();
            var ultimoRegistro = (historial ?? new List<InspeccionHistorialEstado>())
                .Where(h => h != null
                    && string.Equals(h.Origen, "INFORME_TECNICO_ABIERTO_POR_DIRECCION", StringComparison.OrdinalIgnoreCase)
                    && h.CodigoUsuario.GetValueOrDefault() == usuarioId)
                .OrderByDescending(h => h.FechaCambio)
                .FirstOrDefault();

            if (ultimoRegistro != null && (DateTime.Now - ultimoRegistro.FechaCambio).TotalMinutes < 5)
            {
                return;
            }

            RegistrarAuditoriaInformeDigital(
                inspeccion.CodigoInspeccion,
                FirstNonEmpty(informe.EstadoInforme, "SIN_ESTADO"),
                FirstNonEmpty(informe.EstadoInforme, "SIN_ESTADO"),
                FirstNonEmpty(informe.RutaDocumentoFirmado, informe.RutaPdf, RutaInformeGeneralCompatible(inspeccion)),
                informe.HashDocumento,
                string.Format("Vista institucional del informe técnico abierta por {0}. InformeId={1}. IP={2}", ObtenerUsuarioActual(), informe.CodigoInforme, ObtenerIpCliente()),
                usuarioId,
                ObtenerUsuarioActual(),
                "INFORME_TECNICO_ABIERTO_POR_DIRECCION");
        }

        private void RegistrarIntentoNoAutorizadoDireccionSinContexto(string endpoint)
        {
            _logger.LogWarning("[GestionInspeccion] Intento no autorizado de acceso institucional sin contexto de informe. Endpoint=" + (endpoint ?? "N/D") + ", Usuario=" + ObtenerUsuarioActual() + ", Rol=" + ObtenerRolActual() + ", IP=" + ObtenerIpCliente());
        }

        private string ConstruirUrlRevisionDireccion(int codigoInforme)
        {
            if (codigoInforme <= 0)
            {
                return string.Empty;
            }

            return Url.Action("RevisionDireccion", "Inspeccion", new { codigoInforme })
                ?? ("/InformeTecnico/RevisionDireccion/" + codigoInforme);
        }

        private string ConstruirUrlPendientesDireccion()
        {
            return Url.Action("PendientesDireccion", "Inspeccion") ?? "/InformeTecnico/PendientesDireccion";
        }

        private static bool InformeHabilitadoParaFirmaNc(InspeccionInformeTecnico informe)
        {
            return informe != null && informe.Finalizado && informe.FirmadoInspector
                && InformeTecnicoTemplateHelper.IsResultadoInsatisfactorio(informe.Resultado)
                && !InformeEstaDevueltoParaCorreccion(informe);
        }

        private static bool EstadoNcPermiteFirmaInspector(NoConformidad nc)
        {
            var estado = nc?.Estado?.Trim().ToUpperInvariant();
            return nc == null || estado == "GENERADA" || estado == "DEVUELTA_INSPECTOR" || estado == "BORRADOR";
        }

        private FirmaInspectorPanelVm ConstruirFirmaInspectorPanelViewModel(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe, ListaVerificacionOperacionalEae listaVerificacion)
        {
            if (inspeccion == null || informe == null || (!EsRolInspector() && !EsAdmin()))
            {
                return null;
            }

            var usaFlujoLv = UsaFlujoListaVerificacionOperacionalEae(solicitud);
            var estadoInformeTecnico = !string.IsNullOrWhiteSpace(informe.EstadoInforme)
                ? informe.EstadoInforme
                : (informe.Finalizado ? "GENERADO" : "BORRADOR_INFORME");
            var listaVerificacionFirmada = !usaFlujoLv
                || (listaVerificacion != null && listaVerificacion.Finalizado && listaVerificacion.FirmadoTecnico);
            var puedeEditarInformeTecnico = PuedeEditarInformeTecnicoModal(inspeccion) && InformePuedeEditarsePorInspector(informe);
            var informeEnviadoADirdac = InformeEstaEnviadoADirdac(informe);
            var informeEnviadoACoordinador = string.Equals(estadoInformeTecnico, "ENVIADO_A_COORDINADOR", StringComparison.OrdinalIgnoreCase);
            var informeDevueltoCoordinador = string.Equals(estadoInformeTecnico, "DEVUELTO_COORDINADOR", StringComparison.OrdinalIgnoreCase);
            var informeDevueltoDireccion = string.Equals(estadoInformeTecnico, "DEVUELTO_DIRECCION", StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoInformeTecnico, AocrEstadosProceso.InformeTecnicoDevueltoInspector, StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoInformeTecnico, "RECHAZADO_DIRDAC", StringComparison.OrdinalIgnoreCase);
            var informeAprobadoDireccion = string.Equals(estadoInformeTecnico, "APROBADO_COORDINADOR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoInformeTecnico, AocrEstadosProceso.InformeTecnicoAprobadoDirdac, StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoInformeTecnico, "APROBADO_DIRECCION", StringComparison.OrdinalIgnoreCase)
                || string.Equals(estadoInformeTecnico, "FIRMADO_FINAL", StringComparison.OrdinalIgnoreCase)
                || informe.NotificadoRt
                || informe.FirmadoDirdac;
            var notificacionFormalDirdac = informeEnviadoADirdac && informe.CorreoEnviado;
            var puedeFirmarInspector = puedeEditarInformeTecnico
                && informe.Finalizado
                && !informe.FirmadoInspector
                && listaVerificacionFirmada;
            var puedeEnviarADirdac = EsRolInspectorSeleccionado()
                && informe.Finalizado
                && informe.FirmadoInspector
                && !informeEnviadoADirdac
                && !InformeEstaDevueltoParaCorreccion(informe)
                && !informeAprobadoDireccion;
            var puedeReintentarNotificacionDirdac = EsRolInspectorSeleccionado()
                && informe.Finalizado
                && informeEnviadoADirdac
                && !notificacionFormalDirdac
                && !informeAprobadoDireccion;

            var requiereNoConformidad = InformeTecnicoTemplateHelper.IsResultadoInsatisfactorio(informe.Resultado);
            CapaModelo.NoConformidad nc = null;
            bool puedeFirmarNoConformidad = false;

            if (requiereNoConformidad && informe.FirmadoInspector)
            {
                var ncDao = new CapaDatos.DAOs.NoConformidadDAO();
                nc = ncDao.ObtenerUltimaPorInforme(informe.CodigoInforme);
                puedeFirmarNoConformidad = EsRolInspectorSeleccionado() && !EsInspectorApoyoLv(inspeccion)
                    && InformeHabilitadoParaFirmaNc(informe) && EstadoNcPermiteFirmaInspector(nc);
            }

            return new FirmaInspectorPanelVm
            {
                SolicitudId = inspeccion.CodigoSolicitud,
                CodigoInspeccion = inspeccion.CodigoInspeccion,
                InformeTecnico = informe,
                UsaFlujoListaVerificacionEae = usaFlujoLv,
                PuedeFirmarInspector = puedeFirmarInspector,
                PuedeEnviarADirdac = puedeEnviarADirdac,
                PuedeReintentarNotificacionDirdac = puedeReintentarNotificacionDirdac,
                InformeEnviadoADirdac = informeEnviadoADirdac,
                InformeDevueltoCoordinador = informeDevueltoCoordinador,
                InformeDevueltoDireccion = informeDevueltoDireccion,
                InformeAprobadoDireccion = informeAprobadoDireccion,
                EstadoInformeTecnico = estadoInformeTecnico,
                RequiereNoConformidad = requiereNoConformidad,
                NoConformidad = nc,
                PuedeFirmarNoConformidad = puedeFirmarNoConformidad
            };
        }

        private static bool EsCategoriaOtrosAdjuntosInforme(string categoria)
        {
            return string.Equals((categoria ?? string.Empty).Trim(), "OTROS ADJUNTOS", StringComparison.OrdinalIgnoreCase);
        }

        private List<InformeTecnicoTemplateHelper.DocumentoAdjuntoArchivoItem> GuardarArchivosAdjuntosInforme(
            int codigoInspeccion,
            int codigoInformeTecnico,
            IEnumerable<InformeTecnicoTemplateHelper.DocumentoAdjuntoArchivoItem> archivosExistentes)
        {
            var archivosGuardados = new List<InformeTecnicoTemplateHelper.DocumentoAdjuntoArchivoItem>();
            var documentosAdjuntosBase = InformeTecnicoTemplateHelper.GetDocumentosAdjuntosBase();
            if (Request == null || Request.Files == null || Request.Files.Count == 0) { return archivosGuardados; }

            var basePath = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_ADJUNTOS_INFORME);
            if (!Directory.Exists(basePath)) { Directory.CreateDirectory(basePath); }

            var allowedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".pdf", ".jpg", ".jpeg", ".png", ".doc", ".docx", ".xls", ".xlsx" };
            var existentes = (archivosExistentes ?? Enumerable.Empty<InformeTecnicoTemplateHelper.DocumentoAdjuntoArchivoItem>())
                .Where(x => x != null)
                .ToList();

            var recibidos = 0;
            var guardados = 0;
            _logger.LogInfo("[ANEXOS_INFORME_TECNICO] Inicio carga de adjuntos. InspeccionId=" + codigoInspeccion
                + ", Usuario=" + ObtenerUsuarioActual()
                + ", Rol=" + ObtenerRolActual()
                + ", RequestFiles=" + Request.Files.Count
                + ", ExistianArchivosPrevios=" + existentes.Count
                + ", Accion=AGREGAR");

            for (int i = 0; i < Request.Files.Count; i++)
            {
                var file = Request.Files[i];
                if (file == null || file.ContentLength <= 0) { continue; }
                var key = Request.Files.GetKey(i);
                if (string.IsNullOrWhiteSpace(key)) { continue; }

                var esAdjuntoBase = key.StartsWith("archivoAdjunto_", StringComparison.OrdinalIgnoreCase);
                var esAdjuntoLibre = key.StartsWith("otrosAdjuntosArchivo", StringComparison.OrdinalIgnoreCase);
                if (!esAdjuntoBase && !esAdjuntoLibre) { continue; }
                recibidos++;

                var ext = Path.GetExtension(file.FileName);
                if (string.IsNullOrWhiteSpace(ext) || !allowedExtensions.Contains(ext))
                {
                    _logger.LogWarning("[ANEXOS_INFORME_TECNICO] Archivo omitido por extension no permitida. InspeccionId=" + codigoInspeccion
                        + ", Campo=" + key
                        + ", NombreOriginal=" + (file.FileName ?? string.Empty)
                        + ", Extension=" + (ext ?? string.Empty)
                        + ", Bytes=" + file.ContentLength);
                    continue;
                }

                var keySeguro = new string(key.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_').ToArray());
                var safeFileName = string.Format("adj_{0}_{1}_{2}_{3}_{4}{5}",
                    codigoInspeccion,
                    keySeguro,
                    DateTime.Now.ToString("yyyyMMddHHmmssfff"),
                    i,
                    Guid.NewGuid().ToString("N"),
                    ext);
                var fullPath = Path.Combine(basePath, safeFileName);
                file.SaveAs(fullPath);
                guardados++;

                var nombreVisible = LimpiarNombreArchivoVisible(file.FileName);
                var categoria = "OTROS ADJUNTOS";
                if (esAdjuntoBase)
                {
                    var rawIndex = key.Substring("archivoAdjunto_".Length);
                    int indiceAdjunto;
                    if (int.TryParse(rawIndex, out indiceAdjunto) && indiceAdjunto >= 0 && indiceAdjunto < documentosAdjuntosBase.Count)
                    {
                        categoria = documentosAdjuntosBase[indiceAdjunto];
                    }
                }

                var version = existentes
                    .Concat(archivosGuardados)
                    .Count(x => x != null && string.Equals(x.Categoria, categoria, StringComparison.OrdinalIgnoreCase)) + 1;

                archivosGuardados.Add(new InformeTecnicoTemplateHelper.DocumentoAdjuntoArchivoItem
                {
                    Categoria = categoria,
                    NombreOriginal = nombreVisible,
                    NombreFisico = safeFileName,
                    FechaCarga = DateTime.Now,
                    UsuarioCarga = ObtenerUsuarioActual(),
                    ContentType = file.ContentType,
                    PesoBytes = file.ContentLength,
                    Version = version,
                    EsAutomatico = false
                });

                _logger.LogInfo("[ANEXOS_INFORME_TECNICO] Archivo guardado. InspeccionId=" + codigoInspeccion
                    + ", InformeTecnicoId=" + codigoInformeTecnico
                    + ", Campo=" + key
                    + ", Categoria=" + categoria
                    + ", Tipo=" + (esAdjuntoBase ? "DOCUMENTO_BASE" : "OTRO_ADJUNTO")
                    + ", NombreOriginal=" + (file.FileName ?? string.Empty)
                    + ", NombreVisible=" + (nombreVisible ?? string.Empty)
                    + ", NombreFisico=" + safeFileName
                    + ", RutaFisica=" + fullPath
                    + ", Ruta=" + CARPETA_VIRTUAL_ADJUNTOS_INFORME
                    + ", Bytes=" + file.ContentLength
                    + ", Version=" + version
                    + ", CantidadRecibida=" + recibidos
                    + ", CantidadGuardada=" + guardados
                    + ", ExistianArchivosPrevios=" + existentes.Any(x => x != null && string.Equals(x.Categoria, categoria, StringComparison.OrdinalIgnoreCase))
                    + ", Accion=AGREGAR");
            }

            _logger.LogInfo("[ANEXOS_INFORME_TECNICO] Fin carga de adjuntos. InspeccionId=" + codigoInspeccion
                + ", Recibidos=" + recibidos
                + ", Guardados=" + guardados
                + ", OtrosAdjuntosGuardados=" + archivosGuardados.Count(x => x != null && EsCategoriaOtrosAdjuntosInforme(x.Categoria))
                + ", DocumentosBaseConArchivo=" + archivosGuardados.Count(x => x != null && !EsCategoriaOtrosAdjuntosInforme(x.Categoria))
                + ", Accion=AGREGAR");

            return archivosGuardados;
        }

        private string GuardarInformeTecnicoFirmadoPdf(int codigoInspeccion, int version, string sufijo, byte[] pdfBytes)
        {
            var basePath = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_INFORMES_TECNICOS_FIRMADOS);
            if (!Directory.Exists(basePath))
            {
                Directory.CreateDirectory(basePath);
            }

            var fileName = string.Format(
                "InformeTecnico_{0}_v{1}_{2}_{3}.pdf",
                codigoInspeccion,
                version,
                (sufijo ?? "firmado").Trim().ToLowerInvariant(),
                DateTime.Now.ToString("yyyyMMddHHmmss"));
            var fullPath = Path.Combine(basePath, fileName);
            System.IO.File.WriteAllBytes(fullPath, pdfBytes ?? new byte[0]);
            return ConstruirRutaStorage(CARPETA_STORAGE_INFORMES_TECNICOS_FIRMADOS, fileName);
        }

        private bool EnviarInformeTecnicoAlSolicitante(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe, byte[] pdfBytes)
        {
            try
            {
                if (solicitud == null)
                {
                    return false;
                }

                var correo = !string.IsNullOrWhiteSpace(solicitud.CorreoRepresentanteTecnico)
                    ? solicitud.CorreoRepresentanteTecnico.Trim()
                    : (solicitud.Email ?? string.Empty).Trim();

                if (string.IsNullOrWhiteSpace(correo))
                {
                    return false;
                }

                var asunto = "DGAC AOCR - Informe técnico de inspección " + inspeccion.CodigoInspeccion;
                var enlace = ConstruirUrlDetalle(inspeccion.CodigoInspeccion);
                var model = new EmailTemplateModel
                {
                    Titulo = "Informe técnico de inspección",
                    MensajePrincipal = "Se ha finalizado el informe técnico de su inspección AOCR.",
                    Resumen = new System.Collections.Generic.List<EmailFieldItem>
                    {
                        new EmailFieldItem("Inspección", inspeccion.CodigoInspeccion.ToString()),
                        new EmailFieldItem("Resultado", informe != null ? informe.Resultado : inspeccion.Resultado)
                    },
                    EnlaceUrl = enlace,
                    EnlaceTexto = "Abrir detalle de inspeccion",
                    TextoCierre = "Se adjunta el informe tecnico en formato PDF.",
                    Footer = "Este es un mensaje automatico del workflow de inspeccion AOCR."
                };
                var cuerpo = EmailTemplateRenderer.Render(model);

                var servicioCorreo = new EnviarCorreo();
                var nombreAdjunto = string.Format("InformeTecnico_Inspeccion_{0}.pdf", inspeccion.CodigoInspeccion);
                return servicioCorreo.enviaMensajeCorreoConAdjunto(correo, asunto, cuerpo, pdfBytes, nombreAdjunto, "application/pdf");
            }
            catch (Exception ex)
            {
                _logger.LogError("[GestionInspeccion] Error enviando informe técnico al solicitante: " + ex);
                return false;
            }
        }

        private ActionResult FirmarInformePorRol(int id, string passwordCertificado, string nombreCampoArchivo, string rolFirma, string estadoFinal)
        {
            if (id <= 0)
            {
                return new HttpStatusCodeResult(400, "ID inválido.");
            }

            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (inspeccion == null)
            {
                return HttpNotFound("Inspección no encontrada.");
            }

            if (!PuedeAccederInspeccion(inspeccion) && !User.IsInRole(ROL_DIRECCION) && !User.IsInRole(ROL_DIRECTOR))
            {
                return new HttpStatusCodeResult(403, "No autorizado para firmar el informe técnico.");
            }

            var usuarioIdOperacion = ObtenerCodigoUsuario();
            var solicitudInforme = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            NormalizarDatosOperadorSolicitud(solicitudInforme);
            if (string.Equals(rolFirma, "INSPECTOR", StringComparison.OrdinalIgnoreCase))
            {
                estadoFinal = "FIRMADO_INSPECTOR";
            }

            ListaVerificacionOperacionalEae listaVerificacion;
            string mensajeLista;
            if (!ValidarPrecondicionListaVerificacionOperacionalEae(inspeccion, solicitudInforme, out listaVerificacion, out mensajeLista))
            {
                TempData["Error"] = mensajeLista;
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            var informe = ObtenerInformeEstacionActual(id);
            informe = AsegurarInformeTecnicoFirmable(inspeccion, informe, usuarioIdOperacion);
            if (informe == null || !informe.Finalizado)
            {
                _logger.LogWarning("[INFTEC_FIRMA][RECHAZADA] InspeccionId=" + id
                    + "; RolFirma=" + rolFirma
                    + "; Motivo=INFORME_NO_FINALIZADO;");
                TempData["Error"] = "Debe generar el PDF del informe técnico antes de firmarlo.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            if (string.Equals(rolFirma, "INSPECTOR", StringComparison.OrdinalIgnoreCase) && informe.FirmadoInspector)
            {
                _logger.LogWarning("[INFTEC_FIRMA][RECHAZADA] InspeccionId=" + id
                    + "; InformeId=" + informe.CodigoInforme
                    + "; RolFirma=INSPECTOR; Motivo=YA_FIRMADO;");
                TempData["Error"] = "El informe técnico ya fue firmado por el inspector.";
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            if (string.Equals(rolFirma, "DIRDAC", StringComparison.OrdinalIgnoreCase))
            {
                if (!informe.FirmadoInspector)
                {
                    TempData["Error"] = "El informe debe contar primero con la firma del inspector.";
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                if (informe.FirmadoDirdac)
                {
                    TempData["Error"] = "El informe técnico ya cuenta con la firma final de DIRDAC.";
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }

                if (!string.Equals((informe.EstadoInforme ?? string.Empty).Trim(), "ENVIADO_A_DIRDAC", StringComparison.OrdinalIgnoreCase))
                {
                    TempData["Error"] = "El informe aún no ha sido enviado formalmente a DIRDAC para firma.";
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }
            }

            var certificadoArchivo = Request.Files[nombreCampoArchivo];
            string mensajeValidacion;
            if (!EsCertificadoDigitalValido(certificadoArchivo, out mensajeValidacion))
            {
                _logger.LogWarning("[INFTEC_FIRMA][RECHAZADA] InspeccionId=" + id
                    + "; InformeId=" + informe.CodigoInforme
                    + "; RolFirma=" + rolFirma
                    + "; Motivo=CERTIFICADO_ARCHIVO_INVALIDO"
                    + "; ArchivoPresente=" + (certificadoArchivo != null)
                    + "; Tamanio=" + (certificadoArchivo != null ? certificadoArchivo.ContentLength : 0)
                    + "; Extension=" + (certificadoArchivo != null ? Path.GetExtension(certificadoArchivo.FileName ?? string.Empty) : string.Empty)
                    + "; Mensaje=" + mensajeValidacion + ";");
                TempData["Error"] = mensajeValidacion;
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            // --- VERSIONADO: determinar el PDF fuente ---
            // Inspector: regenera un PDF limpio desde cero.
            // DIRDAC: firma sobre el PDF ya firmado por el inspector (que fue limpio).
            byte[] pdfFuente;
            string origenPdf;
            if (string.Equals(rolFirma, "DIRDAC", StringComparison.OrdinalIgnoreCase))
            {
                var rutaFirmadaInspector = FirstNonEmpty(informe.RutaDocumentoFirmado, informe.RutaPdf);
                var pathFirmado = ResolverRutaAbsolutaInforme(rutaFirmadaInspector);
                if (string.IsNullOrWhiteSpace(pathFirmado) || !System.IO.File.Exists(pathFirmado))
                {
                    TempData["Error"] = "No se encontró el PDF firmado por el inspector. Regenere el informe.";
                    return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                }
                pdfFuente = System.IO.File.ReadAllBytes(pathFirmado);
                origenPdf = "FIRMADO_INSPECTOR:" + rutaFirmadaInspector;
            }
            else
            {
                pdfFuente = GenerarPdfInformeTecnico(inspeccion, solicitudInforme, informe);
                origenPdf = "REGENERADO_LIMPIO";
            }

            byte[] pdfFirmado;
            string hashDocumento;
            byte[] certificadoBytes;
            using (var ms = new MemoryStream())
            {
                certificadoArchivo.InputStream.CopyTo(ms);
                certificadoBytes = ms.ToArray();
            }

            // Leer nombre del titular del certificado digital
            var infoCertificado = _firmaDigitalService.LeerCertificado(certificadoBytes, passwordCertificado);
            if (!infoCertificado.Exitoso)
            {
                _logger.LogWarning("[INFTEC_FIRMA][RECHAZADA] InspeccionId=" + id
                    + "; InformeId=" + informe.CodigoInforme
                    + "; RolFirma=" + rolFirma
                    + "; Motivo=CERTIFICADO_NO_LEIBLE"
                    + "; Tamanio=" + certificadoBytes.Length
                    + "; Mensaje=" + infoCertificado.Mensaje + ";");
                TempData["Error"] = infoCertificado.Mensaje;
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }
            var nombreFirmanteCertificado = !string.IsNullOrWhiteSpace(infoCertificado.NombreTitular)
                ? infoCertificado.NombreTitular
                : ObtenerUsuarioActual();

            _logger.LogInfo("[GestionInspeccion] Inicio firma digital. InspeccionId=" + id
                + ", RolFirma=" + rolFirma
                + ", InformeId=" + informe.CodigoInforme
                + ", VersionInforme=" + informe.Version
                + ", OrigenPdf=" + origenPdf
                + ", PdfBytes=" + pdfFuente.Length
                + ", CertificadoBytes=" + certificadoBytes.Length
                + ", NombreCertificado=" + nombreFirmanteCertificado
                + ", Usuario=" + ObtenerUsuarioActual());

            var resultadoFirma = _firmaDigitalService.FirmarPdf(
                pdfFuente,
                certificadoBytes,
                passwordCertificado,
                nombreFirmanteCertificado,
                string.Equals(rolFirma, "DIRDAC", StringComparison.OrdinalIgnoreCase)
                    ? "Firma institucional DIRDAC del informe técnico AOCR"
                    : "Firma del inspector sobre el informe técnico AOCR",
                "Sistema AOCR DGAC",
                string.Equals(rolFirma, "DIRDAC", StringComparison.OrdinalIgnoreCase)
                    ? "INFORME_TECNICO_DIRDAC"
                    : "INFORME_TECNICO_INSPECTOR",
                null,
                null);

            if (!resultadoFirma.Exitoso)
            {
                _logger.LogError("[GestionInspeccion] Firma digital fallida. InspeccionId=" + id
                    + ", RolFirma=" + rolFirma
                    + ", InformeId=" + informe.CodigoInforme
                    + ", Mensaje=" + resultadoFirma.Mensaje);
                TempData["Error"] = resultadoFirma.Mensaje;
                return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
            }

            pdfFirmado = resultadoFirma.PdfFirmado;
            hashDocumento = resultadoFirma.HashSha256;
            _logger.LogInfo("[GestionInspeccion] Firma digital generada. InspeccionId=" + id
                + ", RolFirma=" + rolFirma
                + ", InformeId=" + informe.CodigoInforme
                + ", Hash=" + hashDocumento
                + ", PdfFirmadoBytes=" + (pdfFirmado != null ? pdfFirmado.Length : 0));

            var rutaFirmada = GuardarInformeTecnicoFirmadoPdf(id, informe.Version, rolFirma, pdfFirmado);
            var usuarioId = usuarioIdOperacion;
            var usuarioActual = ObtenerUsuarioActual();
            var estadoAnterior = FirstNonEmpty(informe.EstadoInforme, informe.Finalizado ? "GENERADO" : "BORRADOR", "BORRADOR");

            _logger.LogInfo("[GestionInspeccion] Persistiendo firma digital. InspeccionId=" + id
                + ", RolFirma=" + rolFirma
                + ", InformeId=" + informe.CodigoInforme
                + ", RutaFirmada=" + rutaFirmada
                + ", EstadoAnterior=" + estadoAnterior
                + ", EstadoFinal=" + estadoFinal
                + ", UsuarioId=" + usuarioId);

            using (var scope = new TransactionScope(TransactionScopeOption.Required))
            {
                if (string.Equals(rolFirma, "DIRDAC", StringComparison.OrdinalIgnoreCase))
                {
                    _informeDAO.RegistrarFirmaDirdac(informe.CodigoInforme, rutaFirmada, hashDocumento, DateTime.Now, nombreFirmanteCertificado, estadoFinal, usuarioId);
                }
                else
                {
                    _informeDAO.RegistrarFirmaInspector(informe.CodigoInforme, rutaFirmada, hashDocumento, DateTime.Now, nombreFirmanteCertificado, estadoFinal, usuarioId);
                    new AocrProcesoEstadoDAO().CambiarEstado(
                        inspeccion.CodigoSolicitud,
                        id,
                        AocrEstadosProceso.InformeTecnicoFirmadoInspector,
                        "ENVIO_INFORME_DIRDAC",
                        ROL_INSPECTOR,
                        usuarioId,
                        "Informe Tecnico vigente firmado digitalmente por el Inspector asignado.");
                }

                _inspeccionBL.GuardarInforme(id, rutaFirmada, usuarioId);
                scope.Complete();
            }

            _logger.LogInfo("[GestionInspeccion] Firma digital persistida. InspeccionId=" + id
                + ", RolFirma=" + rolFirma
                + ", InformeId=" + informe.CodigoInforme
                + ", RutaFirmada=" + rutaFirmada);
            RegistrarAuditoriaInformeDigital(
                id,
                estadoAnterior,
                estadoFinal,
                rutaFirmada,
                hashDocumento,
                string.Format("Firma digital aplicada por {0} ({1}). Rol={2}. IP={3}", nombreFirmanteCertificado, usuarioActual, rolFirma, ObtenerIpCliente()),
                usuarioId,
                usuarioActual,
                string.Equals(rolFirma, "INSPECTOR", StringComparison.OrdinalIgnoreCase)
                    ? "INFORME_TECNICO_FIRMADO_INSPECTOR"
                    : "INFORME_TECNICO_FIRMADO_DIRECCION");

            var solicitudFinal = solicitudInforme;
            var informeFinal = _informeDAO.ObtenerPorId(informe.CodigoInforme) ?? informe;

            if (string.Equals(rolFirma, "DIRDAC", StringComparison.OrdinalIgnoreCase))
            {
                var resultadoSincronizacionAocr = SincronizarSolicitudAocrTrasFirmaFinal(inspeccion, solicitudFinal, informeFinal, usuarioId, usuarioActual);

                TempData[resultadoSincronizacionAocr.Exitoso ? "Success" : "Warning"] = FirstNonEmpty(
                    resultadoSincronizacionAocr.Mensaje,
                    resultadoSincronizacionAocr.Exitoso
                        ? "Firma institucional aplicada correctamente. La AOCR quedó habilitada para generación."
                        : "Firma institucional aplicada correctamente, pero no fue posible habilitar la AOCR automáticamente.");
            }
            else
            {
                if (string.Equals(rolFirma, "INSPECTOR", StringComparison.OrdinalIgnoreCase) && solicitudFinal != null)
                {
                    if (InformeTecnicoTemplateHelper.IsResultadoInsatisfactorio(informeFinal.Resultado))
                    {
                        TempData["Success"] = "Informe firmado. Firme la no conformidad para que Coordinación pueda remitirla a DCAV.";
                        return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
                    }

                    try
                    {
                        new DocumentosFinalesWorkflowDAO().RegistrarAvance(inspeccion.CodigoSolicitud,id,usuarioId,
                            "INFORME_ESTACION_FIRMADO",informeFinal.CodigoInforme.ToString(),"Informe t\u00e9cnico de estaci\u00f3n firmado por el Inspector.");
                        string motivo;
                        if(new AocrFlujoValidacionService().PuedePrepararDocumentosFinales(inspeccion.CodigoSolicitud,out motivo))
                        {
                            new AocrProcesoEstadoDAO().CambiarEstado(inspeccion.CodigoSolicitud,id,AocrEstadosProceso.DocumentosFinalesPorGenerar,
                                "PREPARACION_DOCUMENTOS_FINALES",ROL_INSPECTOR,usuarioId,"Todos los informes satisfactorios firmados. Preparar CL y AOCR.");
                            TempData["Success"]="Todos los informes est\u00e1n firmados. Ya puede generar CL y AOCR y enviarlos al Coordinador.";
                        }
                        else TempData["Success"]="Informe de esta estaci\u00f3n firmado. Puede continuar con otra estaci\u00f3n.";
                    }
                    catch(Exception ex) { _logger.LogWarning("[AVANCE_RT] Firma guardada; aviso pendiente: "+ex.Message); TempData["Warning"]="Firma guardada; no se pudo registrar el aviso de avance al RT."; }
                }
                else
                {
                    TempData["Success"] = "Informe técnico firmado correctamente.";
                }
            }

            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        private ResultadoOperacion SincronizarSolicitudAocrTrasFirmaFinal(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe, int usuarioId, string usuarioActual)
        {
            if (inspeccion == null || solicitud == null || usuarioId <= 0)
            {
                return ResultadoOperacion.Error("No existe contexto suficiente para habilitar la AOCR tras la aprobación institucional.");
            }

            string mensajeCambio;
            var sincronizado = _generacionAocrService.MarcarPendienteGeneracionAocr(
                solicitud.CodigoSolicitud,
                informe != null ? informe.CodigoInforme : 0,
                usuarioId,
                usuarioActual,
                out mensajeCambio);

            if (!sincronizado)
            {
                _logger.LogWarning("[GestionInspeccion] No se pudo sincronizar solicitud AOCR tras revision final. SolicitudId=" + solicitud.CodigoSolicitud + ", InspeccionId=" + inspeccion.CodigoInspeccion + ", Mensaje=" + mensajeCambio);
                return ResultadoOperacion.Error(string.IsNullOrWhiteSpace(mensajeCambio)
                    ? "No se pudo habilitar la AOCR tras la aprobación institucional."
                    : mensajeCambio);
            }

            var notificacionInterna = NotificarInternamenteAocrHabilitada(inspeccion, solicitud);

            _logger.LogInfo("[GestionInspeccion] Solicitud AOCR sincronizada tras revision final. SolicitudId=" + solicitud.CodigoSolicitud + ", EstadoNuevo=" + EstadoSolicitud.AOCR_EnElaboracion + ", Usuario=" + usuarioActual);
            return ResultadoOperacion.Ok(null,
                notificacionInterna
                    ? FirstNonEmpty(mensajeCambio, "La AOCR quedó habilitada para generación y se notificó internamente al módulo institucional.")
                    : FirstNonEmpty(mensajeCambio, "La AOCR quedó habilitada para generación."));
        }

        private ResultadoOperacion EnviarInformeADirdacInterno(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe, int usuarioId)
        {
            if(EsRolInspectorSeleccionado())
                return ResultadoOperacion.Error("Genere CL y AOCR y env\u00ede el paquete al Coordinador antes de DCAV.");
            if (inspeccion == null || solicitud == null || informe == null)
            {
                return ResultadoOperacion.Error("No existe contexto suficiente para enviar el informe técnico a Dirección / Jefatura.");
            }

            if (!informe.Finalizado)
            {
                return ResultadoOperacion.Error("El informe técnico aún no ha sido finalizado en PDF.");
            }

            if (!informe.FirmadoInspector)
            {
                return ResultadoOperacion.Error("El informe técnico debe estar firmado por el inspector antes de remitirse a DIRDAC / Dirección - Jefatura.");
            }

            if (!(string.Equals((informe.Resultado ?? string.Empty).Trim(), "SATISFACTORIO", StringComparison.OrdinalIgnoreCase) || string.Equals((informe.Resultado ?? string.Empty).Trim(), "INSATISFACTORIO", StringComparison.OrdinalIgnoreCase)))
            {
                return ResultadoOperacion.Error("Solo un informe técnico SATISFACTORIO puede enviarse a revisión DCAV.");
            }

            if (informe.FirmadoDirdac)
            {
                return ResultadoOperacion.Error("El informe técnico ya cuenta con aprobación final de Dirección / Jefatura.");
            }

            var yaEnviadoADirdac = InformeEstaEnviadoADirdac(informe);
            if (yaEnviadoADirdac && informe.CorreoEnviado)
            {
                return ResultadoOperacion.Error("El documento ya fue notificado a Dirección / Jefatura y está pendiente de revisión final.");
            }

            if (!yaEnviadoADirdac)
            {
                var estadoAnterior = FirstNonEmpty(informe.EstadoInforme, "GENERADO");
                using (var scope = new TransactionScope(TransactionScopeOption.Required))
                {
                    _informeDAO.MarcarEnviadoADirdac(informe.CodigoInforme, DateTime.Now, ObtenerUsuarioActual(), false, "PENDIENTE_REVISION_INFORME_DCAV", usuarioId);
                    new AocrProcesoEstadoDAO().CambiarEstado(
                        solicitud.CodigoSolicitud,
                        inspeccion.CodigoInspeccion,
                        AocrEstadosProceso.PendienteRevisionInformeDcav,
                        "REVISION_INFORME_DCAV",
                        "DIRCAV",
                        usuarioId,
                        "Informe técnico firmado SATISFACTORIO enviado por Inspector a DCAV.");
                    _solicitudDAO.CambiarEstado(solicitud.CodigoSolicitud, AocrEstadosProceso.PendienteRevisionInformeDcav,
                        usuarioId, "Informe firmado remitido a DCAV para revision.");
                    scope.Complete();
                }
                RegistrarAuditoriaInformeDigital(
                    inspeccion.CodigoInspeccion,
                    estadoAnterior,
                    "ENVIADO_A_DIRDAC",
                    FirstNonEmpty(informe.RutaDocumentoFirmado, informe.RutaPdf, RutaInformeGeneralCompatible(inspeccion)),
                    informe.HashDocumento,
                    "Documento transferido automáticamente a la bandeja de revisión de DIRDAC / Dirección - Jefatura. IP=" + ObtenerIpCliente(),
                    usuarioId,
                    ObtenerUsuarioActual(),
                    "INFORME_TECNICO_ENVIADO_REVISION_DIRECCION");

                informe = _informeDAO.ObtenerPorId(informe.CodigoInforme) ?? informe;
            }

            var detalle = ConstruirDetalleCorreoPendienteDirDac(inspeccion, solicitud, informe);
            var resultadoCorreo = _inspeccionCorreoService.NotificarEvento(inspeccion, solicitud, "PENDIENTE_FIRMA_DIRDAC", detalle);
            _informeDAO.ActualizarCorreoEnviado(informe.CodigoInforme, resultadoCorreo.Exitoso, usuarioId);

            var notificacionInternaOk = !yaEnviadoADirdac && NotificarInternamentePendienteDirdac(inspeccion, solicitud, informe);

            if (yaEnviadoADirdac)
            {
                RegistrarAuditoriaInformeDigital(
                    inspeccion.CodigoInspeccion,
                    "ENVIADO_A_DIRDAC",
                    "ENVIADO_A_DIRDAC",
                    FirstNonEmpty(informe.RutaDocumentoFirmado, informe.RutaPdf, RutaInformeGeneralCompatible(inspeccion)),
                    informe.HashDocumento,
                    "Reintento de notificación formal a Dirección / Jefatura. ResultadoCorreo=" + (resultadoCorreo.Exitoso ? "OK" : "ERROR") + ". IP=" + ObtenerIpCliente(),
                    usuarioId,
                    ObtenerUsuarioActual(),
                    "REENVIO_NOTIFICACION_DIRDAC");
            }

            if (resultadoCorreo.Exitoso)
            {
                return ResultadoOperacion.Ok(null,
                    yaEnviadoADirdac
                        ? "La notificacion formal a DIRDAC / Dirección - Jefatura se reenvio correctamente. El documento continua pendiente de revision."
                        : "Documento enviado a DIRDAC / Dirección - Jefatura para revisión.");
            }

            return ResultadoOperacion.Error(
                yaEnviadoADirdac
                    ? "El documento ya está en la bandeja de DIRDAC / Dirección - Jefatura, pero continúa pendiente el correo formal. Puede reintentar la notificación más tarde."
                    : (notificacionInternaOk
                        ? "El documento pasó a la bandeja de DIRDAC / Dirección - Jefatura, pero falló el correo formal. La notificación interna ya fue registrada."
                        : "El documento pasó a la bandeja de DIRDAC / Dirección - Jefatura, pero no fue posible enviar la notificación formal."));
        }

        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR)]
        [ValidateAntiForgeryToken]
        public ActionResult ReintentarNotificacionInformeDcav(int id)
        {
            var inspeccion = _inspeccionDAO.ObtenerPorId(id);
            if (!EsRolInspectorSeleccionado() || inspeccion == null || !PuedeAccederInspeccion(inspeccion))
                return new HttpStatusCodeResult(403, "Solo el inspector asignado puede reenviar el aviso a DCAV.");
            var informe = ObtenerInformeEstacionActual(id);
            var solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
            var resultado = EnviarInformeADirdacInterno(inspeccion, solicitud, informe, ObtenerCodigoUsuario());
            TempData[resultado.Exitoso ? "Success" : "Warning"] = resultado.Mensaje;
            return RedirectToAction("Detalle", new { id, estacionId = EstacionNavegacion() });
        }

        private bool InformeEstaEnviadoADirdac(InspeccionInformeTecnico informe)
        {
            // Una firma del Inspector habilita el envío, pero no significa que el
            // estado central de la bandeja DIRDAC ya haya sido creado. Mantener
            // separadas ambas condiciones evita omitir MarcarEnviadoADirdac y
            // AocrProcesoEstadoDAO.CambiarEstado tras la firma automática.
            return informe != null
                && InformeTecnicoEstadosInstitucionales.FueEnviadoDireccion(informe.EstadoInforme);
        }

        private ActionResult ValidarPermisoDecisionInstitucionalFinal(Inspeccion inspeccion, InspeccionInformeTecnico informe, string endpoint)
        {
            if (Request?.HttpMethod == "POST" && !EsRolDcavSeleccionado())
                return new HttpStatusCodeResult(403, "Solo DCAV puede decidir sobre el informe técnico; Dirección General consulta el expediente y firma AOCR.");
            if (EsRolDireccionOJefatura())
            {
                return null;
            }

            RegistrarIntentoNoAutorizadoDecisionFinal(inspeccion, informe, endpoint);

            const string mensaje = "No tiene permisos para tomar la decisión institucional final.";
            if (Request != null && Request.IsAjaxRequest())
            {
                Response.StatusCode = 403;
                Response.TrySkipIisCustomErrors = true;
                return Json(new
                {
                    success = false,
                    code = 403,
                    message = mensaje
                });
            }

            return new HttpStatusCodeResult(403, mensaje);
        }

        private void RegistrarIntentoNoAutorizadoDecisionFinal(Inspeccion inspeccion, InspeccionInformeTecnico informe, string endpoint)
        {
            var codigoInspeccion = inspeccion != null ? inspeccion.CodigoInspeccion : 0;
            var usuarioId = ObtenerCodigoUsuario();
            var usuarioActual = ObtenerUsuarioActual();
            var rolActual = ObtenerRolActual();
            var detalle = string.Format(
                "Intento no autorizado de decisión institucional final. Endpoint={0}. InformeId={1}. Usuario={2}. Rol={3}. IP={4}",
                endpoint ?? "N/D",
                informe != null ? informe.CodigoInforme : 0,
                usuarioActual,
                rolActual,
                ObtenerIpCliente());

            if (codigoInspeccion > 0)
            {
                RegistrarAuditoriaInformeDigital(
                    codigoInspeccion,
                    FirstNonEmpty(informe != null ? informe.EstadoInforme : null, "SIN_DECISION"),
                    FirstNonEmpty(informe != null ? informe.EstadoInforme : null, "SIN_DECISION"),
                    FirstNonEmpty(informe != null ? informe.RutaDocumentoFirmado : null, informe != null ? informe.RutaPdf : null),
                    informe != null ? informe.HashDocumento : null,
                    detalle,
                    usuarioId,
                    usuarioActual,
                    "INTENTO_NO_AUTORIZADO_DECISION_FINAL");
            }

            _logger.LogWarning("[GestionInspeccion] " + detalle + ", InspeccionId=" + codigoInspeccion);
        }

        private bool NotificarInternamentePendienteDirdac(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe)
        {
            if (inspeccion == null)
            {
                return false;
            }

            var usuariosDireccion = new[] { "DIRCAV", "DCAV", ROL_DIRECTOR_CERTIFICACIONES_DCAV }
                .SelectMany(rol => UsuarioDAO.ListarPorRol(rol) ?? new List<Usuario>())
                .Where(usuario => usuario != null && usuario.Id > 0)
                .GroupBy(usuario => usuario.Id)
                .Select(grupo => grupo.First())
                .ToList();

            if (!usuariosDireccion.Any())
            {
                return false;
            }

            var numeroSolicitud = ObtenerNumeroSolicitudVisible(solicitud);
            var compania = FirstNonEmpty(solicitud != null ? solicitud.RazonSocial : null, solicitud != null ? solicitud.NombreOperador : null, "No disponible");
            var titulo = "DCAV: informe firmado pendiente de revision";
            var mensaje = string.Format(
                "Tiene documentos por revisar en la inspección #{0} de la solicitud {1} ({2}). El informe técnico ya fue firmado por el inspector y quedó pendiente de revisión institucional de DIRDAC / Dirección - Jefatura.",
                inspeccion.CodigoInspeccion,
                numeroSolicitud,
                compania);
            var url = informe != null && informe.CodigoInforme > 0
                ? ConstruirUrlRevisionDireccion(informe.CodigoInforme)
                : ("/Inspeccion/Detalle/" + inspeccion.CodigoInspeccion);

            var enviado = false;
            foreach (var usuario in usuariosDireccion)
            {
                try
                {
                    enviado = NotificacionBL.EnviarNotificacion(
                        usuario.Id,
                        titulo,
                        mensaje,
                        "INFO",
                        url,
                        "Inspeccion",
                        inspeccion.CodigoInspeccion,
                        "aocr_tbinspeccion") || enviado;
                }
                catch (Exception ex)
                {
                    _logger.LogError("[GestionInspeccion] No se pudo enviar notificación interna pendiente DIRDAC. UsuarioId=" + usuario.Id + ", InspeccionId=" + inspeccion.CodigoInspeccion + ", Error=" + ex);
                }
            }

            return enviado;
        }

        private bool NotificarInternamenteAocrHabilitada(Inspeccion inspeccion, SolicitudAOCR solicitud)
        {
            if (inspeccion == null || solicitud == null)
            {
                return false;
            }

            var usuariosDireccion = new[]
                {
                    ROL_DIRDAC,
                    ROL_DIRECCION,
                    ROL_DIRECCION_JEFATURA_TECNICA,
                    ROL_DIRECTOR_GENERAL,
                    ROL_DIRECTOR,
                    ROL_JEFATURA,
                    ROL_JEFE,
                    ROL_ADMIN
                }
                .SelectMany(rol => UsuarioDAO.ListarPorRol(rol) ?? new List<Usuario>())
                .Where(usuario => usuario != null && usuario.Id > 0)
                .GroupBy(usuario => usuario.Id)
                .Select(grupo => grupo.First())
                .ToList();

            if (!usuariosDireccion.Any())
            {
                return false;
            }

            var titulo = "AOCR habilitada para generación";
            var mensaje = string.Format(
                "La solicitud {0} de la inspección #{1} ya cuenta con Informe Técnico aprobado por Dirección/DIRDAC. La AOCR quedó habilitada para generación.",
                ObtenerNumeroSolicitudVisible(solicitud),
                inspeccion.CodigoInspeccion);
            var url = Url.Action("Detalle", "SolicitudAOCR", new { id = solicitud.CodigoSolicitud }) ?? ("/SolicitudAOCR/Detalle/" + solicitud.CodigoSolicitud);

            var enviado = false;
            foreach (var usuario in usuariosDireccion)
            {
                try
                {
                    enviado = NotificacionBL.EnviarNotificacion(
                        usuario.Id,
                        titulo,
                        mensaje,
                        "INFO",
                        url,
                        "SolicitudAOCR",
                        solicitud.CodigoSolicitud,
                        "aocr_tbsolicitud") || enviado;
                }
                catch (Exception ex)
                {
                    _logger.LogError("[GestionInspeccion] No se pudo enviar notificación interna AOCR habilitada. UsuarioId=" + usuario.Id + ", SolicitudId=" + solicitud.CodigoSolicitud + ", Error=" + ex);
                }
            }

            return enviado;
        }

        private bool EsCertificadoDigitalValido(HttpPostedFileBase archivo, out string mensaje)
        {
            mensaje = string.Empty;
            if (archivo == null || archivo.ContentLength <= 0)
            {
                mensaje = "Debe cargar un certificado digital en formato .p12 o .pfx.";
                return false;
            }

            var extension = Path.GetExtension(archivo.FileName ?? string.Empty);
            if (!string.Equals(extension, ".p12", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".pfx", StringComparison.OrdinalIgnoreCase))
            {
                mensaje = "Solo se admiten certificados digitales .p12 o .pfx.";
                return false;
            }

            if (archivo.ContentLength > 5 * 1024 * 1024)
            {
                mensaje = "El certificado digital supera el tamaño máximo permitido.";
                return false;
            }

            return true;
        }

        private void AplicarPosicionesFirmaInformeTecnicoDetalle(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe)
        {
            if (inspeccion == null)
            {
                return;
            }

            var codigoInspeccion = inspeccion.CodigoInspeccion;
            var paginaDefault = ObtenerPaginaFinalInformeTecnico(inspeccion, solicitud, informe);
            var posicionInspector = _firmaPosicionDocumentoDAO.Obtener(codigoInspeccion, "INFORME_TECNICO", "INFORME_TECNICO_INSPECTOR");
            var posicionDirdac = _firmaPosicionDocumentoDAO.Obtener(codigoInspeccion, "INFORME_TECNICO", "INFORME_TECNICO_DIRDAC");

            AsignarViewBagPosicionFirma("Inspector", posicionInspector, paginaDefault, 0.655462m, 0.209026m, 0.248739m, 0.106888m);
            AsignarViewBagPosicionFirma("Dirdac", posicionDirdac, paginaDefault, 0.655462m, 0.209026m, 0.248739m, 0.106888m);
        }

        private int ObtenerPaginaFinalInformeTecnico(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe)
        {
            if (inspeccion == null || informe == null)
            {
                return 1;
            }

            try
            {
                var pdfBytes = GenerarPdfInformeTecnico(inspeccion, solicitud, informe);
                if (pdfBytes == null || pdfBytes.Length == 0)
                {
                    return 1;
                }

                using (var reader = new PdfReader(pdfBytes))
                {
                    return reader.NumberOfPages > 0 ? reader.NumberOfPages : 1;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] No se pudo calcular la página final del informe técnico para la firma. InspeccionId=" + inspeccion.CodigoInspeccion + ", Error=" + ex.Message);
                return 1;
            }
        }

        private void AsignarViewBagPosicionFirma(string prefijo, AocrFirmaPosicionDocumento posicion, int paginaDefault, decimal xDefault, decimal yDefault, decimal anchoDefault, decimal altoDefault)
        {
            var paginaReferencia = paginaDefault > 0 ? paginaDefault : 1;
            var paginaPosicion = posicion != null && posicion.NumeroPagina > 0
                ? Math.Min(posicion.NumeroPagina, paginaReferencia)
                : paginaReferencia;

            ViewData[prefijo + "FirmaUsaPosicionPersonalizada"] = posicion != null ? "true" : "false";
            ViewData[prefijo + "FirmaNumeroPagina"] = paginaPosicion;
            ViewData[prefijo + "FirmaPosicionX"] = FormatearDecimalInvariante(posicion != null ? posicion.PosicionXRatio : xDefault);
            ViewData[prefijo + "FirmaPosicionY"] = FormatearDecimalInvariante(posicion != null ? posicion.PosicionYRatio : yDefault);
            ViewData[prefijo + "FirmaAncho"] = FormatearDecimalInvariante(posicion != null ? posicion.AnchoRatio : anchoDefault);
            ViewData[prefijo + "FirmaAlto"] = FormatearDecimalInvariante(posicion != null ? posicion.AltoRatio : altoDefault);
        }

        private bool PuedeFirmarInformePorRol(Inspeccion inspeccion, string rolFirmaVisual)
        {
            var rolNormalizado = ObtenerClaveFirmaVisualInforme(rolFirmaVisual);
            if (string.Equals(rolNormalizado, "INFORME_TECNICO_INSPECTOR", StringComparison.OrdinalIgnoreCase))
            {
                return PuedeAccederInspeccion(inspeccion) && (User.IsInRole(ROL_INSPECTOR) || EsAdmin());
            }

            if (string.Equals(rolNormalizado, "INFORME_TECNICO_DIRDAC", StringComparison.OrdinalIgnoreCase))
            {
                return EsRolDireccionOJefatura();
            }

            return false;
        }

        private static string ObtenerClaveFirmaVisualInforme(string rolFirmaVisual)
        {
            var rol = (rolFirmaVisual ?? string.Empty).Trim().ToUpperInvariant();
            if (rol == "DIRDAC" || rol == "INFORME_TECNICO_DIRDAC")
            {
                return "INFORME_TECNICO_DIRDAC";
            }

            return "INFORME_TECNICO_INSPECTOR";
        }

        private PosicionFirmaVisualPdf ObtenerPosicionFirmaInformeDesdeRequest(int codigoInspeccion, string rolFirmaVisual)
        {
            var sufijo = string.Equals(rolFirmaVisual, "INFORME_TECNICO_DIRDAC", StringComparison.OrdinalIgnoreCase)
                ? "Dirdac"
                : "Inspector";
            var usaPersonalizada = (Request.Form["UsaPosicionFirmaPersonalizada" + sufijo] ?? string.Empty).Trim();
            if (!string.Equals(usaPersonalizada, "true", StringComparison.OrdinalIgnoreCase))
            {
                var posicionGuardada = _firmaPosicionDocumentoDAO.Obtener(codigoInspeccion, "INFORME_TECNICO", rolFirmaVisual);
                return ConvertirPosicionFirmaVisual(posicionGuardada);
            }

            var posicion = ConstruirPosicionFirmaVisualDesdeValores(
                ParseIntSeguro(Request.Form["NumeroPaginaFirma" + sufijo], 2),
                Request.Form["PosicionFirmaX" + sufijo],
                Request.Form["PosicionFirmaY" + sufijo],
                Request.Form["AnchoFirma" + sufijo],
                Request.Form["AltoFirma" + sufijo]);

            if (posicion != null && posicion.EsValida)
            {
                return posicion;
            }

            var fallback = _firmaPosicionDocumentoDAO.Obtener(codigoInspeccion, "INFORME_TECNICO", rolFirmaVisual);
            return ConvertirPosicionFirmaVisual(fallback);
        }

        private void GuardarPosicionFirmaInformeTecnico(Inspeccion inspeccion, string rolFirmaVisual, PosicionFirmaVisualPdf posicion)
        {
            if (inspeccion == null || posicion == null || !posicion.EsValida)
            {
                return;
            }

            _firmaPosicionDocumentoDAO.Guardar(new AocrFirmaPosicionDocumento
            {
                CodigoSolicitud = inspeccion.CodigoInspeccion,
                CodigoInspeccion = inspeccion.CodigoInspeccion,
                TipoDocumento = "INFORME_TECNICO",
                RolFirmante = ObtenerClaveFirmaVisualInforme(rolFirmaVisual),
                OrigenPosicion = "PUNTERO",
                NumeroPagina = posicion.NumeroPagina,
                PosicionXRatio = (decimal)posicion.PosicionXRatio,
                PosicionYRatio = (decimal)posicion.PosicionYRatio,
                AnchoRatio = (decimal)posicion.AnchoRatio,
                AltoRatio = (decimal)posicion.AltoRatio,
                CodigoUsuario = ObtenerCodigoUsuario() > 0 ? (int?)ObtenerCodigoUsuario() : null,
                UsuarioNombre = ObtenerUsuarioActual()
            });
        }

        private static PosicionFirmaVisualPdf ConvertirPosicionFirmaVisual(AocrFirmaPosicionDocumento posicion)
        {
            if (posicion == null)
            {
                return null;
            }

            return new PosicionFirmaVisualPdf
            {
                NumeroPagina = posicion.NumeroPagina > 0 ? posicion.NumeroPagina : 2,
                PosicionXRatio = (float)posicion.PosicionXRatio,
                PosicionYRatio = (float)posicion.PosicionYRatio,
                AnchoRatio = (float)posicion.AnchoRatio,
                AltoRatio = (float)posicion.AltoRatio
            };
        }

        private static PosicionFirmaVisualPdf ConstruirPosicionFirmaVisualDesdeValores(int numeroPagina, string posicionX, string posicionY, string ancho, string alto)
        {
            decimal x;
            decimal y;
            decimal width;
            decimal height;
            if (!TryParseDecimalInvariant(posicionX, out x)
                || !TryParseDecimalInvariant(posicionY, out y)
                || !TryParseDecimalInvariant(ancho, out width)
                || !TryParseDecimalInvariant(alto, out height))
            {
                return null;
            }

            return new PosicionFirmaVisualPdf
            {
                NumeroPagina = numeroPagina > 0 ? numeroPagina : 2,
                PosicionXRatio = (float)x,
                PosicionYRatio = (float)y,
                AnchoRatio = (float)width,
                AltoRatio = (float)height
            };
        }

        private static bool TryParseDecimalInvariant(string value, out decimal result)
        {
            return decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
        }

        private static int ParseIntSeguro(string value, int defaultValue)
        {
            int result;
            return int.TryParse(value, out result) ? result : defaultValue;
        }

        private static string FormatearDecimalInvariante(decimal value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }

        private InspeccionInformeTecnico AsegurarInformeTecnicoFirmable(Inspeccion inspeccion, InspeccionInformeTecnico informeActual, int usuarioId)
        {
            if (inspeccion == null || inspeccion.CodigoInspeccion <= 0)
            {
                return informeActual;
            }

            var informe = informeActual ?? ObtenerInformeEstacionActual(inspeccion.CodigoInspeccion);
            var rutaPdfDisponible = FirstNonEmpty(informe != null ? informe.RutaPdf : null, RutaInformeGeneralCompatible(inspeccion));

            if (informe == null)
            {
                if (string.IsNullOrWhiteSpace(rutaPdfDisponible))
                {
                    return null;
                }

                var informeCreado = _informeDAO.GuardarBorrador(new InspeccionInformeTecnico
                {
                    CodigoInspeccion = inspeccion.CodigoInspeccion,
                    Titulo = "INFORME TÉCNICO AOCR",
                    Resumen = "Registro técnico normalizado para habilitar el flujo de firma digital."
                }, usuarioId);

                _informeDAO.MarcarFinalizado(
                    informeCreado.CodigoInforme,
                    rutaPdfDisponible,
                    false,
                    "GENERADO",
                    usuarioId);

                _logger.LogInfo("[GestionInspeccion] Informe técnico creado desde ruta existente para habilitar firma. InspeccionId="
                    + inspeccion.CodigoInspeccion
                    + ", InformeId=" + informeCreado.CodigoInforme
                    + ", RutaPdf=" + rutaPdfDisponible
                    + ", UsuarioId=" + usuarioId);

                return _informeDAO.ObtenerPorId(informeCreado.CodigoInforme) ?? informeCreado;
            }

            var requiereNormalizacion = (!informe.Finalizado || string.IsNullOrWhiteSpace(informe.RutaPdf))
                && !string.IsNullOrWhiteSpace(rutaPdfDisponible);

            if (!requiereNormalizacion)
            {
                return informe;
            }

            var estado = FirstNonEmpty(informe.EstadoInforme, "GENERADO");
            _informeDAO.MarcarFinalizado(
                informe.CodigoInforme,
                rutaPdfDisponible,
                informe.CorreoEnviado,
                estado,
                usuarioId);

            _logger.LogInfo("[GestionInspeccion] Informe técnico normalizado para firma. InspeccionId="
                + inspeccion.CodigoInspeccion
                + ", InformeId=" + informe.CodigoInforme
                + ", Estado=" + estado
                + ", RutaPdf=" + rutaPdfDisponible
                + ", UsuarioId=" + usuarioId);

            return _informeDAO.ObtenerPorId(informe.CodigoInforme) ?? informe;
        }

        private string ResolverRutaAbsolutaInforme(string rutaRelativa)
        {
            var rutaNormalizada = NormalizarRutaRelativaInforme(rutaRelativa);
            if (string.IsNullOrWhiteSpace(rutaNormalizada))
            {
                return null;
            }

            // Las rutas persistidas de este flujo usan /App_Data/Uploads/... pero los
            // archivos viven directamente bajo RT_FileStorageRoot\Uploads. Resolver el
            // segmento de forma explicita evita que Windows lo convierta en C:\App_Data
            // y mantiene la comprobacion posterior de confinamiento en la carpeta LV.
            const string appDataPrefix = "/App_Data/";
            if (rutaNormalizada.StartsWith(appDataPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var relativaStorage = rutaNormalizada.Substring(appDataPrefix.Length)
                    .TrimStart('/', '\\')
                    .Replace('/', Path.DirectorySeparatorChar);
                return Path.GetFullPath(Path.Combine(
                    FileStorageHelper.GetPhysicalBasePath(null),
                    relativaStorage));
            }

            return FileStorageHelper.ResolvePhysicalPath(rutaNormalizada);
        }

        private static string ObtenerDirectorioFisicoStorage(string carpetaRelativa)
        {
            // RT_FileStorageRoot apunta a \\172.20.16.90\aocr. No agregar
            // RT_BasePathStorage (AOCR), porque las LV viven bajo la raiz Uploads.
            var basePath = FileStorageHelper.GetPhysicalBasePath(null);
            var carpeta = (carpetaRelativa ?? string.Empty).Trim('/', '\\')
                .Replace('/', Path.DirectorySeparatorChar);
            return string.IsNullOrWhiteSpace(carpeta) ? basePath : Path.Combine(basePath, carpeta);
        }

        private static string ObtenerDirectorioTemporalPdfBranding()
        {
            // wkhtmltopdf no puede cargar --header-html/--footer-html desde una ruta
            // UNC. Los archivos de branding son transitorios y deben permanecer en
            // el disco local del servidor para que el proceso hijo pueda leerlos.
            return Path.Combine(Path.GetTempPath(), "AOCR", "PdfBranding");
        }

        private static string ConstruirRutaStorage(string carpetaRelativa, string nombreArchivo)
        {
            var carpeta = (carpetaRelativa ?? string.Empty).Trim('/', '\\').Replace('\\', '/');
            return FileStorageHelper.NormalizeStoredPath("~/App_Data/" + carpeta + "/" + nombreArchivo);
        }

        private DisponibilidadPdfFirmadoInspector ObtenerDisponibilidadPdfFirmadoInspectorDireccion(InspeccionInformeTecnico informe)
        {
            var resultado = new DisponibilidadPdfFirmadoInspector();
            if (informe == null)
            {
                resultado.Mensaje = "Informe tecnico no encontrado.";
                return resultado;
            }

            if (!informe.FirmadoInspector)
            {
                resultado.Mensaje = "El informe tecnico aun no cuenta con firma del inspector.";
                return resultado;
            }

            var rutaRelativa = NormalizarRutaRelativaInforme(informe.RutaDocumentoFirmado);
            if (string.IsNullOrWhiteSpace(rutaRelativa))
            {
                resultado.Mensaje = "No existe ruta del informe firmado por Inspector registrada en el informe tecnico.";
                return resultado;
            }

            var rutaFisica = ResolverRutaAbsolutaInforme(rutaRelativa);
            var baseDir = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_INFORMES);
            resultado.RutaRelativa = rutaRelativa;
            resultado.RutaFisica = rutaFisica;

            if (!EsRutaDentroDeBase(rutaFisica, baseDir))
            {
                resultado.Mensaje = "La ruta del informe firmado no pertenece al repositorio seguro de informes tecnicos.";
                return resultado;
            }

            if (!System.IO.File.Exists(rutaFisica))
            {
                resultado.Mensaje = "El archivo del informe firmado ya no existe en el servidor.";
                return resultado;
            }

            var fileInfo = new FileInfo(rutaFisica);
            if (fileInfo.Length <= 0)
            {
                resultado.Mensaje = "El archivo del informe firmado esta vacio o no se encuentra disponible.";
                return resultado;
            }

            using (var stream = System.IO.File.OpenRead(rutaFisica))
            {
                var magic = new byte[4];
                if (stream.Read(magic, 0, magic.Length) != magic.Length
                    || magic[0] != 0x25 || magic[1] != 0x50 || magic[2] != 0x44 || magic[3] != 0x46)
                {
                    resultado.Mensaje = "El archivo firmado no tiene una cabecera PDF valida.";
                    return resultado;
                }
            }

            if (string.IsNullOrWhiteSpace(informe.HashDocumento))
            {
                resultado.Mensaje = "El informe firmado no tiene una huella de integridad persistida.";
                return resultado;
            }

            string hashActual;
            using (var stream = System.IO.File.OpenRead(rutaFisica))
            using (var sha = System.Security.Cryptography.SHA256.Create())
                hashActual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
            if (!string.Equals(hashActual, informe.HashDocumento.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                resultado.Mensaje = "La integridad del informe firmado no coincide con la evidencia persistida.";
                return resultado;
            }

            resultado.Disponible = true;
            resultado.Mensaje = string.Empty;
            return resultado;
        }

        private string ResolverRutaRelativaInformeDisponible(params string[] rutasRelativas)
        {
            var rutasCandidatas = (rutasRelativas ?? new string[0])
                .Where(ruta => !string.IsNullOrWhiteSpace(ruta))
                .Select(NormalizarRutaRelativaInforme)
                .Where(ruta => !string.IsNullOrWhiteSpace(ruta))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (rutasCandidatas.Count == 0)
            {
                return null;
            }

            var baseDir = ObtenerDirectorioFisicoStorage(CARPETA_STORAGE_INFORMES);
            foreach (var rutaCandidata in rutasCandidatas)
            {
                var fullPath = ResolverRutaAbsolutaInforme(rutaCandidata);
                if (!EsRutaDentroDeBase(fullPath, baseDir))
                {
                    continue;
                }

                if (System.IO.File.Exists(fullPath))
                {
                    return rutaCandidata;
                }
            }

            return null;
        }

        private static string NormalizarRutaRelativaInforme(string rutaRelativa)
        {
            if (string.IsNullOrWhiteSpace(rutaRelativa))
            {
                return null;
            }

            var ruta = rutaRelativa.Trim().Replace('\\', '/');
            if (ruta.StartsWith("~"))
            {
                ruta = ruta.Substring(1);
            }

            Uri uri;
            if (Uri.TryCreate(ruta, UriKind.Absolute, out uri) && !uri.IsFile)
            {
                return null;
            }

            const string marcadorAppData = "/App_Data/";
            var indiceAppData = ruta.IndexOf(marcadorAppData, StringComparison.OrdinalIgnoreCase);
            if (indiceAppData >= 0)
            {
                ruta = ruta.Substring(indiceAppData);
            }

            if (Path.IsPathRooted(ruta) && indiceAppData < 0)
            {
                return null;
            }

            if (!ruta.StartsWith("/"))
            {
                ruta = "/" + ruta;
            }

            return ruta;
        }

        private class DisponibilidadPdfFirmadoInspector
        {
            public bool Disponible { get; set; }
            public string RutaRelativa { get; set; }
            public string RutaFisica { get; set; }
            public string Mensaje { get; set; }
        }

        private static bool EsAccionFinalizarListaVerificacionOperacionalEae(string submitActionRaw, string finalizarRaw)
        {
            if (string.Equals((submitActionRaw ?? string.Empty).Trim(), "finalizar", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return ContieneValorVerdadero(finalizarRaw);
        }

        private static bool ContieneValorVerdadero(string rawValue)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                return false;
            }

            var valores = rawValue
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(valor => valor.Trim());

            foreach (var valor in valores)
            {
                if (string.Equals(valor, "true", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(valor, "1", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(valor, "on", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(valor, "yes", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private void RegistrarAuditoriaInformeDigital(int codigoInspeccion, string estadoAnterior, string estadoNuevo, string rutaDocumento, string hashDocumento, string detalle, int usuarioId, string usuarioNombre, string origen)
        {
            try
            {
                var observacion = string.Format(
                    "Documento={0}; Hash={1}; {2}",
                    string.IsNullOrWhiteSpace(rutaDocumento) ? "N/D" : rutaDocumento,
                    string.IsNullOrWhiteSpace(hashDocumento) ? "N/D" : hashDocumento,
                    string.IsNullOrWhiteSpace(detalle) ? string.Empty : detalle);

                _historialDAO.Registrar(
                    codigoInspeccion,
                    estadoAnterior,
                    estadoNuevo,
                    usuarioId,
                    usuarioNombre,
                    observacion,
                    origen);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] Error registrando auditoría de firma digital. InspeccionId=" + codigoInspeccion + ", Error=" + ex.Message);
            }
        }

        private string ConstruirDetalleCorreoPendienteDirDac(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe)
        {
            var numeroSolicitud = ObtenerNumeroSolicitudVisible(solicitud);
            var compania = FirstNonEmpty(solicitud != null ? solicitud.RazonSocial : null, solicitud != null ? solicitud.NombreOperador : null, "No disponible");
            return string.Format(
                "Solicitud: {0}. Compañía: {1}. Estado informe: {2}. Siguiente paso: revisión institucional de DIRDAC / Dirección - Jefatura y decisión final previa a la notificación del RT. Enlace: {3}",
                numeroSolicitud,
                compania,
                FirstNonEmpty(informe != null ? informe.EstadoInforme : null, "ENVIADO_A_DIRDAC"),
                informe != null ? ConstruirUrlRevisionDireccion(informe.CodigoInforme) : ConstruirUrlDetalle(inspeccion.CodigoInspeccion));
        }

        private string ConstruirDetalleCorreoFirmaFinal(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe)
        {
            var numeroSolicitud = ObtenerNumeroSolicitudVisible(solicitud);
            var compania = FirstNonEmpty(solicitud != null ? solicitud.RazonSocial : null, solicitud != null ? solicitud.NombreOperador : null, "No disponible");
            return string.Format(
                "Solicitud: {0}. Compañía: {1}. Fecha revisión final: {2:dd/MM/yyyy HH:mm}. Revisado por: {3}. Hash documento: {4}. Enlace: {5}",
                numeroSolicitud,
                compania,
                informe != null && informe.FechaFirma2.HasValue ? informe.FechaFirma2.Value : DateTime.Now,
                FirstNonEmpty(informe != null ? informe.UsuarioFirma2 : null, ObtenerUsuarioActual()),
                informe != null ? informe.HashDocumento : "N/D",
                ConstruirUrlDetalle(inspeccion.CodigoInspeccion));
        }

        private string ObtenerObservacionResultadoFinalInforme(InspeccionInformeTecnico informe)
        {
            return FirstNonEmpty(
                informe != null ? informe.Observaciones : null,
                informe != null ? informe.Conclusiones : null,
                informe != null ? informe.Recomendaciones : null,
                informe != null ? informe.ObservacionDevolucion : null,
                "Sin observaciones adicionales.");
        }

        private static string ObtenerDatoResultadoOperacion(IDictionary<string, string> datos, string clave)
        {
            if (datos == null || string.IsNullOrWhiteSpace(clave) || !datos.ContainsKey(clave))
            {
                return string.Empty;
            }

            return datos[clave] ?? string.Empty;
        }

        private ResultadoOperacion NotificarResultadoInformeTecnicoAlRtDesdeDireccion(Inspeccion inspeccion, SolicitudAOCR solicitud, InspeccionInformeTecnico informe, int usuarioId, string usuarioActual, bool reenvioManual)
        {
            if (inspeccion == null || solicitud == null || informe == null)
            {
                return ResultadoOperacion.Error("No existe contexto suficiente para notificar el resultado final del informe técnico al RT.");
            }

            if ((informe.NotificadoRt || informe.FechaNotificacionRt.HasValue) && !reenvioManual)
            {
                _logger.LogInfo("[GestionInspeccion] Informe ya notificado al RT, se omite reenvío. InspeccionId=" + inspeccion.CodigoInspeccion + ", InformeId=" + informe.CodigoInforme);
                return ResultadoOperacion.Error("El informe ya registra una notificación final al RT; se omite el reenvío automático.");
            }

            var resultado = _inspeccionCorreoService.EnviarResultadoInformeTecnicoDesdeDireccion(
                inspeccion,
                solicitud,
                informe,
                usuarioId,
                ConstruirUrlDetalle(inspeccion.CodigoInspeccion),
                ObtenerObservacionResultadoFinalInforme(informe),
                reenvioManual);

            if (resultado.Exitoso)
            {
                _informeDAO.MarcarNotificadoRt(informe.CodigoInforme, true, DateTime.Now, usuarioId);
                var datosNotificacion = resultado.Datos as IDictionary<string, string>;
                var destinatario = FirstNonEmpty(
                    ObtenerDatoResultadoOperacion(datosNotificacion, "Destinatario"),
                    solicitud.CorreoRepresentanteTecnico,
                    solicitud.Email,
                    "N/D");
                var asunto = FirstNonEmpty(
                    ObtenerDatoResultadoOperacion(datosNotificacion, "Asunto"),
                    "Notificacion institucional de resultado de informe tecnico");
                var resultadoTecnico = FirstNonEmpty(
                    ObtenerDatoResultadoOperacion(datosNotificacion, "ResultadoTecnico"),
                    informe.Resultado,
                    "No definido");
                var tipoInsatisfactorio = FirstNonEmpty(
                    ObtenerDatoResultadoOperacion(datosNotificacion, "TipoResultadoInsatisfactorio"),
                    informe.TipoResultadoInsatisfactorio,
                    "No aplica");
                var tipoNotificacion = FirstNonEmpty(
                    ObtenerDatoResultadoOperacion(datosNotificacion, "TipoNotificacion"),
                    "RESULTADO_INFORME_TECNICO_DIRDAC");

                RegistrarAuditoriaInformeDigital(
                    inspeccion.CodigoInspeccion,
                    FirstNonEmpty(informe.EstadoInforme, "APROBADO_DIRECCION"),
                    FirstNonEmpty(informe.EstadoInforme, "APROBADO_DIRECCION"),
                    FirstNonEmpty(informe.RutaDocumentoFirmado, informe.RutaPdf, RutaInformeGeneralCompatible(inspeccion)),
                    informe.HashDocumento,
                    string.Format(
                        "Notificación final al RT encolada correctamente por {0}. Destinatario: {1}. Asunto: {2}. Resultado técnico: {3}. Tipo insatisfactorio: {4}. Tipo de notificación: {5}. Solicitud: {6}. Informe: {7}. IP={8}",
                        usuarioActual,
                        destinatario,
                        asunto,
                        resultadoTecnico,
                        tipoInsatisfactorio,
                        tipoNotificacion,
                        solicitud.CodigoSolicitud,
                        informe.CodigoInforme,
                        ObtenerIpCliente()),
                    usuarioId,
                    usuarioActual,
                    reenvioManual ? "INFORME_TECNICO_REENVIADO_RT" : "INFORME_TECNICO_NOTIFICADO_RT");
            }

            return resultado;
        }

        private string ObtenerNumeroSolicitudVisible(SolicitudAOCR solicitud)
        {
            if (solicitud == null)
            {
                return "DGAC-GOP-2026-AOCR0000";
            }

            return string.IsNullOrWhiteSpace(solicitud.NumeroSolicitud)
                ? "DGAC-GOP-2026-AOCR" + solicitud.CodigoSolicitud
                : solicitud.NumeroSolicitud.Trim();
        }

        private void CargarNumerosVisiblesInspeccion(Inspeccion inspeccion)
        {
            if (inspeccion == null)
            {
                return;
            }

            SolicitudAOCR solicitud = null;
            try
            {
                if (inspeccion.CodigoSolicitud > 0)
                {
                    solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
                }
            }
            catch
            {
            }

            ViewBag.NumeroSolicitudVisible = ObtenerNumeroSolicitudVisible(solicitud);
            ViewBag.NumeroInspeccionVisible = ObtenerNumeroInspeccionVisible(inspeccion, solicitud);
        }

        private string ObtenerNumeroInspeccionVisible(Inspeccion inspeccion, SolicitudAOCR solicitud)
        {
            if (inspeccion == null)
            {
                return "DGAC-INS-" + DateTime.Now.Year + "-AOCR0000";
            }

            if (EsNumeroInspeccionInstitucional(inspeccion.NumeroInspeccion))
            {
                return inspeccion.NumeroInspeccion.Trim();
            }

            var numeroSolicitudVisible = ObtenerNumeroSolicitudVisible(solicitud);
            var numeroSolicitudRaw = string.IsNullOrWhiteSpace(numeroSolicitudVisible)
                ? string.Empty
                : numeroSolicitudVisible.Trim().ToUpperInvariant();
            var coincidenciaSolicitud = !string.IsNullOrWhiteSpace(numeroSolicitudRaw)
                ? System.Text.RegularExpressions.Regex.Match(numeroSolicitudRaw, @"AOCR\d+")
                : System.Text.RegularExpressions.Match.Empty;
            var referenciaSolicitud = coincidenciaSolicitud.Success
                ? coincidenciaSolicitud.Value
                : (inspeccion.CodigoSolicitud > 0 ? "AOCR" + inspeccion.CodigoSolicitud.ToString() : "AOCR");
            var coincidenciaAnio = !string.IsNullOrWhiteSpace(numeroSolicitudRaw)
                ? System.Text.RegularExpressions.Regex.Match(numeroSolicitudRaw, @"20\d{2}")
                : System.Text.RegularExpressions.Match.Empty;
            var anio = coincidenciaAnio.Success
                ? coincidenciaAnio.Value
                : (inspeccion.FechaProgramada.HasValue
                    ? inspeccion.FechaProgramada.Value.Year.ToString()
                    : DateTime.Now.Year.ToString());

            return string.Format("DGAC-INS-{0}-{1}", anio, referenciaSolicitud);
        }

        private Inspeccion ResolverInspeccionDetalle(string referenciaDetalle)
        {
            if (string.IsNullOrWhiteSpace(referenciaDetalle))
            {
                return null;
            }

            int codigoInspeccion;
            if (int.TryParse(referenciaDetalle.Trim(), out codigoInspeccion) && codigoInspeccion > 0)
            {
                return _inspeccionDAO.ObtenerPorId(codigoInspeccion);
            }

            return _inspeccionDAO.ObtenerPorReferenciaDetalle(referenciaDetalle);
        }

        private string ObtenerReferenciaDetalle(Inspeccion inspeccion, SolicitudAOCR solicitud)
        {
            if (inspeccion == null)
            {
                return string.Empty;
            }

            var referencia = ExtraerReferenciaDetalle(inspeccion.NumeroInspeccion);
            if (!string.IsNullOrWhiteSpace(referencia))
            {
                return referencia;
            }

            referencia = ExtraerReferenciaDetalle(solicitud != null ? solicitud.NumeroSolicitud : null);
            if (!string.IsNullOrWhiteSpace(referencia))
            {
                return referencia;
            }

            return inspeccion.CodigoInspeccion.ToString(CultureInfo.InvariantCulture);
        }

        private static string ExtraerReferenciaDetalle(string valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
            {
                return null;
            }

            var coincidencia = System.Text.RegularExpressions.Regex.Match(
                valor.Trim().ToUpperInvariant(),
                @"AOCR\d+(?:-[A-Z0-9]+)?",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            return coincidencia.Success ? coincidencia.Value.ToUpperInvariant() : null;
        }

        private static bool EsNumeroInspeccionInstitucional(string numeroInspeccion)
        {
            if (string.IsNullOrWhiteSpace(numeroInspeccion))
            {
                return false;
            }

            return System.Text.RegularExpressions.Regex.IsMatch(
                numeroInspeccion.Trim(),
                @"^DGAC-INS-20\d{2}-AOCR\d+(?:-[A-Z0-9]+)?$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        private string ObtenerIpCliente()
        {
            try
            {
                var forwarded = Request != null ? Request.ServerVariables["HTTP_X_FORWARDED_FOR"] : null;
                if (!string.IsNullOrWhiteSpace(forwarded))
                {
                    return forwarded.Split(',')[0].Trim();
                }

                return Request != null ? Request.UserHostAddress : "IP_NO_DISPONIBLE";
            }
            catch
            {
                return "IP_NO_DISPONIBLE";
            }
        }

        private string ConstruirRutaDetalle(string referenciaDetalle, string scheme = null)
        {
            if (string.IsNullOrWhiteSpace(referenciaDetalle))
            {
                return string.Empty;
            }

            try
            {
                if (!string.IsNullOrWhiteSpace(scheme))
                {
                    var rutaAbsoluta = Url.RouteUrl("InspeccionDetalleAmigable", new { id = referenciaDetalle }, scheme);
                    if (!string.IsNullOrWhiteSpace(rutaAbsoluta))
                    {
                        return rutaAbsoluta;
                    }

                    return Url.Action("Detalle", "Inspeccion", new { id = referenciaDetalle }, scheme);
                }

                var ruta = Url.RouteUrl("InspeccionDetalleAmigable", new { id = referenciaDetalle });
                if (!string.IsNullOrWhiteSpace(ruta))
                {
                    return ruta;
                }
            }
            catch
            {
            }

            return Url.Action("Detalle", "Inspeccion", new { id = referenciaDetalle }) ?? string.Empty;
        }

        private string EstacionNavegacion()
        {
            return Request?.Unvalidated?.Form["estacionId"] ?? Request?.Unvalidated?.Form["lvEstacionId"] ?? Request?.QueryString["estacionId"];
        }
        private string AgregarEstacionUrl(string url)
        {
            var estacion = EstacionNavegacion();
            return string.IsNullOrWhiteSpace(estacion) ? url : url + (url.Contains("?") ? "&" : "?") + "estacionId=" + HttpUtility.UrlEncode(estacion);
        }

        private string ConstruirUrlDetalle(int codigoInspeccion)
        {
            var referenciaDetalle = codigoInspeccion.ToString(CultureInfo.InvariantCulture);

            try
            {
                var inspeccion = _inspeccionDAO.ObtenerPorId(codigoInspeccion);
                if (inspeccion != null)
                {
                    SolicitudAOCR solicitud = null;
                    try
                    {
                        if (inspeccion.CodigoSolicitud > 0)
                        {
                            solicitud = _solicitudDAO.ObtenerPorId(inspeccion.CodigoSolicitud);
                        }
                    }
                    catch
                    {
                    }

                    referenciaDetalle = ObtenerReferenciaDetalle(inspeccion, solicitud);
                }

                if (Request != null && Request.Url != null)
                {
                    return AgregarEstacionUrl(ConstruirRutaDetalle(referenciaDetalle, Request.Url.Scheme));
                }
            }
            catch
            {
            }

            return AgregarEstacionUrl(ConstruirRutaDetalle(referenciaDetalle));
        }

        private string ConstruirUrlDetalle(int codigoInspeccion, IDictionary<string, string> queryParams)
        {
            var url = ConstruirUrlDetalle(codigoInspeccion);
            if (string.IsNullOrWhiteSpace(url) || queryParams == null || queryParams.Count == 0)
            {
                return url;
            }

            return CombinarParametrosNavegacion(url, queryParams);
        }

        private static string CombinarParametrosNavegacion(string url, IDictionary<string, string> parametros)
        {
            var partesFragmento = url.Split(new[] { '#' }, 2);
            var partesUrl = partesFragmento[0].Split(new[] { '?' }, 2);
            var consulta = HttpUtility.ParseQueryString(partesUrl.Length > 1 ? partesUrl[1] : string.Empty);
            foreach (var parametro in parametros.Where(p => !string.IsNullOrWhiteSpace(p.Key) && p.Value != null))
                consulta[parametro.Key] = parametro.Value;
            var query = consulta.ToString();
            return partesUrl[0] + (string.IsNullOrWhiteSpace(query) ? string.Empty : "?" + query)
                + (partesFragmento.Length > 1 ? "#" + partesFragmento[1] : string.Empty);
        }

        private static string LimpiarNombreArchivoVisible(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            var limpio = Path.GetFileName(fileName).Replace("\0", string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(limpio))
            {
                return null;
            }

            return limpio.Length <= 240 ? limpio : limpio.Substring(0, 240);
        }

        private static string TomarCampoTexto(System.Collections.Specialized.NameValueCollection form, string key, int maxLen, string valorActual)
        {
            if (!TieneCampo(form, key))
            {
                return valorActual;
            }

            return LimpiarTextoLibre(form[key], maxLen);
        }

        private static DateTime? ParseDateTimeSeguro(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            DateTime fecha;
            if (DateTime.TryParse(value, new CultureInfo("es-EC"), DateTimeStyles.None, out fecha)
                || DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out fecha))
            {
                return fecha;
            }

            return null;
        }

        private static string TomarServiciosEstaciones(System.Collections.Specialized.NameValueCollection form, string valorActual)
        {
            if (!TieneCampo(form, "serviciosEstacionesPresent"))
            {
                return valorActual;
            }

            var values = new Dictionary<string, string[]>();
            foreach (var row in InformeTecnicoTemplateHelper.GetServicioRows(null))
            {
                values[row.Key] = new[]
                {
                    form["servicio_" + row.Key + "_uio"],
                    form["servicio_" + row.Key + "_gye"],
                    form["servicio_" + row.Key + "_mec"],
                    form["servicio_" + row.Key + "_ltx"]
                };
            }

            return InformeTecnicoTemplateHelper.SerializeServicioRows(values);
        }

        private static string TomarDocumentosAdjuntos(System.Collections.Specialized.NameValueCollection form, string valorActual)
        {
            if (!TieneCampo(form, "documentosAdjuntosPresent"))
            {
                return valorActual;
            }

            var seleccionados = form.GetValues("documentosAdjuntos");
            return InformeTecnicoTemplateHelper.SerializeLines(seleccionados);
        }

        private static bool TieneCampo(System.Collections.Specialized.NameValueCollection form, string key)
        {
            if (form == null || string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            var keys = form.AllKeys;
            if (keys == null)
            {
                return false;
            }

            for (var i = 0; i < keys.Length; i++)
            {
                if (string.Equals(keys[i], key, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string LimpiarTextoLibre(string valor, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(valor))
            {
                return null;
            }

            var limpio = valor.Replace("\0", string.Empty).Trim();
            if (limpio.Length > maxLen)
            {
                limpio = limpio.Substring(0, maxLen);
            }

            return limpio;
        }

        private static string NormalizarTipoInspector(string tipoInspector)
        {
            if (string.IsNullOrWhiteSpace(tipoInspector))
            {
                return null;
            }

            var valor = tipoInspector.Trim().ToUpperInvariant();
            if (valor == "OPS" || valor == "AIR")
            {
                return valor;
            }

            return null;
        }

        private void EnriquecerInspectoresDetalle(Inspeccion inspeccion, SolicitudAOCR solicitud)
        {
            if (inspeccion == null)
            {
                return;
            }

            var cedulaPrincipal = FirstNonEmpty(
                inspeccion.InspectorPrincipalCedula,
                solicitud != null ? solicitud.TecnicoResponsableCedula : null,
                inspeccion.CodigoInspector.HasValue ? inspeccion.CodigoInspector.Value.ToString() : null,
                solicitud != null && solicitud.CodigoTecnico.HasValue ? solicitud.CodigoTecnico.Value.ToString() : null);

            var cedulaApoyo = FirstNonEmpty(
                inspeccion.InspectorApoyoCedula,
                solicitud != null ? solicitud.InspectorApoyoCedula : null);

            // ── Fuente principal: catálogo RT / Inspectores ──
            bool principalResuelto = false;
            bool apoyoResuelto = false;
            try
            {
                if (string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalNombre)
                    || string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalTipo)
                    || string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalCedula))
                {
                    UsuarioInternoRTRegistro rtPrincipal = null;
                    if (inspeccion.CodigoInspector.HasValue && inspeccion.CodigoInspector.Value > 0)
                    {
                        rtPrincipal = _usuarioInternoRTDAO.ObtenerInspectorActivoPorTecnicoIdOUsuarioId(
                            inspeccion.CodigoInspector.Value);
                    }
                    if (rtPrincipal == null && !string.IsNullOrWhiteSpace(cedulaPrincipal))
                    {
                        rtPrincipal = _usuarioInternoRTDAO.ObtenerInspectorAsignableActivo(cedulaPrincipal);
                    }
                    if (rtPrincipal != null)
                    {
                        inspeccion.InspectorPrincipalCedula = FirstNonEmpty(inspeccion.InspectorPrincipalCedula, rtPrincipal.Identificacion, rtPrincipal.CodigoUsuario);
                        inspeccion.InspectorPrincipalNombre = FirstNonEmpty(inspeccion.InspectorPrincipalNombre, rtPrincipal.NombreVisual);
                        inspeccion.InspectorPrincipalTipo = FirstNonEmpty(inspeccion.InspectorPrincipalTipo, rtPrincipal.Tipo);
                        principalResuelto = !string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalNombre)
                            && !string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalTipo);
                    }
                }
                else
                {
                    principalResuelto = true;
                }

                if (string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoNombre)
                    || string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoTipo)
                    || string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoCedula))
                {
                    if (!string.IsNullOrWhiteSpace(cedulaApoyo))
                    {
                        var rtApoyo = _usuarioInternoRTDAO.ObtenerInspectorAsignableActivo(cedulaApoyo);
                        if (rtApoyo != null)
                        {
                            inspeccion.InspectorApoyoCedula = FirstNonEmpty(inspeccion.InspectorApoyoCedula, rtApoyo.Identificacion, rtApoyo.CodigoUsuario);
                            inspeccion.InspectorApoyoNombre = FirstNonEmpty(inspeccion.InspectorApoyoNombre, rtApoyo.NombreVisual);
                            inspeccion.InspectorApoyoTipo = FirstNonEmpty(inspeccion.InspectorApoyoTipo, rtApoyo.Tipo);
                            apoyoResuelto = !string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoNombre)
                                && !string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoTipo);
                        }
                    }
                }
                else
                {
                    apoyoResuelto = true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] Error enriqueciendo inspectores desde RT. InspeccionId=" + inspeccion.CodigoInspeccion + ", Error=" + ex.Message);
            }

            // ── Fuente secundaria: Espejo PG (rápido, sin depender de AS400) ──
            try
            {
                var daoPg = new InspectorMirrorPGDAO();

                if (!principalResuelto && !string.IsNullOrWhiteSpace(cedulaPrincipal) &&
                    EsCedulaIdentificacionValida(cedulaPrincipal))
                {
                    var principal = daoPg.ObtenerPorCedula(cedulaPrincipal);
                    if (principal != null)
                    {
                        inspeccion.InspectorPrincipalCedula = FirstNonEmpty(inspeccion.InspectorPrincipalCedula, principal.Cedula);
                        inspeccion.InspectorPrincipalNombre = FirstNonEmpty(inspeccion.InspectorPrincipalNombre, principal.NombreCompleto);
                        inspeccion.InspectorPrincipalTipo   = FirstNonEmpty(inspeccion.InspectorPrincipalTipo, principal.Tipo);
                        principalResuelto = !string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalNombre)
                            && !string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalTipo);
                    }
                }

                if (!apoyoResuelto && !string.IsNullOrWhiteSpace(cedulaApoyo) &&
                    EsCedulaIdentificacionValida(cedulaApoyo))
                {
                    var apoyo = daoPg.ObtenerPorCedula(cedulaApoyo);
                    if (apoyo != null)
                    {
                        inspeccion.InspectorApoyoCedula = FirstNonEmpty(inspeccion.InspectorApoyoCedula, apoyo.Cedula);
                        inspeccion.InspectorApoyoNombre = FirstNonEmpty(inspeccion.InspectorApoyoNombre, apoyo.NombreCompleto);
                        inspeccion.InspectorApoyoTipo   = FirstNonEmpty(inspeccion.InspectorApoyoTipo, apoyo.Tipo);
                        apoyoResuelto = !string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoNombre)
                            && !string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoTipo);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] Error enriqueciendo inspectores desde espejo PG. InspeccionId="
                    + inspeccion.CodigoInspeccion + ", Error=" + ex.Message);
            }

            // ── Fuente terciaria: AS400 (fallback final si PG no tiene el registro) ──
            try
            {
                var daoAs400 = new InspectorAS400DAO(new SecureConfigType());

                if (!principalResuelto && !string.IsNullOrWhiteSpace(cedulaPrincipal) &&
                    EsCedulaIdentificacionValida(cedulaPrincipal) &&
                    (string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalNombre)
                    || string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalTipo)
                    || string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalCedula)))
                {
                    var principal = daoAs400.ObtenerActivoPorCedula(
                        cedulaPrincipal,
                        FirstNonEmpty(inspeccion.InspectorPrincipalTipo, solicitud != null ? solicitud.TecnicoResponsableTipo : null));
                    if (principal == null)
                    {
                        principal = daoAs400.ObtenerActivoPorCedula(cedulaPrincipal);
                    }
                    if (principal != null)
                    {
                        inspeccion.InspectorPrincipalCedula = FirstNonEmpty(inspeccion.InspectorPrincipalCedula, principal.Cedula);
                        inspeccion.InspectorPrincipalNombre = FirstNonEmpty(inspeccion.InspectorPrincipalNombre, principal.NombreCompleto);
                        inspeccion.InspectorPrincipalTipo = FirstNonEmpty(inspeccion.InspectorPrincipalTipo, principal.Tipo);
                    }
                }

                if (!apoyoResuelto && !string.IsNullOrWhiteSpace(cedulaApoyo) &&
                    EsCedulaIdentificacionValida(cedulaApoyo) &&
                    (string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoNombre)
                    || string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoTipo)
                    || string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoCedula)))
                {
                    var apoyo = daoAs400.ObtenerActivoPorCedula(
                        cedulaApoyo,
                        FirstNonEmpty(inspeccion.InspectorApoyoTipo, solicitud != null ? solicitud.InspectorApoyoTipo : null));
                    if (apoyo == null)
                    {
                        apoyo = daoAs400.ObtenerActivoPorCedula(cedulaApoyo);
                    }
                    if (apoyo != null)
                    {
                        inspeccion.InspectorApoyoCedula = FirstNonEmpty(inspeccion.InspectorApoyoCedula, apoyo.Cedula);
                        inspeccion.InspectorApoyoNombre = FirstNonEmpty(inspeccion.InspectorApoyoNombre, apoyo.NombreCompleto);
                        inspeccion.InspectorApoyoTipo = FirstNonEmpty(inspeccion.InspectorApoyoTipo, apoyo.Tipo);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[GestionInspeccion] Error enriqueciendo inspectores desde AS400. InspeccionId=" + inspeccion.CodigoInspeccion + ", Error=" + ex.Message);
            }

            if (string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalCedula))
            {
                inspeccion.InspectorPrincipalCedula = cedulaPrincipal;
            }

            if (string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalNombre) && !string.IsNullOrWhiteSpace(inspeccion.InspectorPrincipalCedula))
            {
                inspeccion.InspectorPrincipalNombre = inspeccion.InspectorPrincipalCedula;
            }

            if (string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoCedula))
            {
                inspeccion.InspectorApoyoCedula = cedulaApoyo;
            }

            if (string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoNombre) && !string.IsNullOrWhiteSpace(inspeccion.InspectorApoyoCedula))
            {
                inspeccion.InspectorApoyoNombre = inspeccion.InspectorApoyoCedula;
            }

            _logger.LogInfo("[GestionInspeccion] Detalle inspectores enriquecidos. InspeccionId=" + inspeccion.CodigoInspeccion
                + ", PrincipalCedula=" + (inspeccion.InspectorPrincipalCedula ?? "")
                + ", PrincipalNombre=" + (inspeccion.InspectorPrincipalNombre ?? "")
                + ", PrincipalTipo=" + (inspeccion.InspectorPrincipalTipo ?? "")
                + ", ApoyoCedula=" + (inspeccion.InspectorApoyoCedula ?? "")
                + ", ApoyoNombre=" + (inspeccion.InspectorApoyoNombre ?? "")
                + ", ApoyoTipo=" + (inspeccion.InspectorApoyoTipo ?? ""));
        }

        private static void NormalizarDatosOperadorSolicitud(SolicitudAOCR solicitud)
        {
            if (solicitud == null)
            {
                return;
            }

            var nombreOperador = (solicitud.NombreOperador ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(nombreOperador))
            {
                nombreOperador = FirstNonEmpty(solicitud.RazonSocial, solicitud.NombreComercial, solicitud.CodigoOaci, string.Empty);
            }

            solicitud.NombreOperador = nombreOperador;

            if (string.IsNullOrWhiteSpace(solicitud.Email))
            {
                solicitud.Email = FirstNonEmpty(solicitud.CorreoRepresentanteTecnico, string.Empty);
            }

            solicitud.Ruc = FirstNonEmpty(solicitud.Ruc, string.Empty);
            solicitud.CodigoOaci = FirstNonEmpty(solicitud.CodigoOaci, string.Empty);
            solicitud.Telefono = FirstNonEmpty(solicitud.Telefono, string.Empty);
            solicitud.Direccion = FirstNonEmpty(solicitud.Direccion, string.Empty);
            solicitud.RepresentanteLegal = FirstNonEmpty(solicitud.RepresentanteLegal, string.Empty);
        }

        /// <summary>
        /// Determina si la cadena parece una cédula/RUC/pasaporte real (≥7 caracteres)
        /// y no un ID numérico interno del sistema (p.ej. "35").
        /// Evita consultas innecesarias a AS400/DB2.
        /// </summary>
        private static bool EsCedulaIdentificacionValida(string cedula)
        {
            if (string.IsNullOrWhiteSpace(cedula)) return false;
            return cedula.Trim().Length >= 7;
        }

        private static string FirstNonEmpty(params string[] values)
        {
            if (values == null)
            {
                return null;
            }

            foreach (var value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim();
                }
            }

            return null;
        }

        private string ObtenerUsuarioActual()
        {
            var ctx = _usuarioContexto.ObtenerContextoActual();
            return ctx.Nombre;
        }

        private string ObtenerRolActual()
        {
            var roles = new List<string>();
            if (User != null)
            {
                if (User.IsInRole(ROL_ADMIN)) roles.Add(ROL_ADMIN);
                if (User.IsInRole(ROL_COORD)) roles.Add(ROL_COORD);
                if (User.IsInRole(ROL_COORD_ALIAS)) roles.Add(ROL_COORD_ALIAS);
                if (User.IsInRole(ROL_COORD_GRUPO)) roles.Add(ROL_COORD_GRUPO);
                if (User.IsInRole(ROL_INSPECTOR)) roles.Add(ROL_INSPECTOR);
                if (User.IsInRole(ROL_JEFATURA)) roles.Add(ROL_JEFATURA);
                if (User.IsInRole(ROL_JEFE)) roles.Add(ROL_JEFE);
                if (User.IsInRole(ROL_DIRECCION)) roles.Add(ROL_DIRECCION);
                if (User.IsInRole(ROL_DIRECCION_JEFATURA_TECNICA)) roles.Add(ROL_DIRECCION_JEFATURA_TECNICA);
                if (User.IsInRole(ROL_DIRECTOR)) roles.Add(ROL_DIRECTOR);
                if (User.IsInRole(ROL_DIRECTOR_GENERAL)) roles.Add(ROL_DIRECTOR_GENERAL);
                if (User.IsInRole(ROL_DIRDAC)) roles.Add(ROL_DIRDAC);
                if (User.IsInRole(ROL_DIRCAV)) roles.Add(ROL_DIRCAV);
                if (User.IsInRole("DCAV")) roles.Add("DCAV");
                if (User.IsInRole(ROL_DIRECTOR_CERTIFICACIONES_DCAV)) roles.Add(ROL_DIRECTOR_CERTIFICACIONES_DCAV);
                if (User.IsInRole(ROL_LEGAL)) roles.Add(ROL_LEGAL);
                if (User.IsInRole(ROL_COORD_LEGAL)) roles.Add(ROL_COORD_LEGAL);
                if (User.IsInRole(ROL_COORDINADOR_LEGAL)) roles.Add(ROL_COORDINADOR_LEGAL);
            }

            return roles.Count == 0 ? "SIN_ROL_DETECTADO" : string.Join(",", roles);
        }

        // =====================================================================
        // GATE 4: BANDEJA EMISION AOCR Y CONDICIONES (INSPECTOR)
        // =====================================================================

        [HttpGet]
        [Authorize(Roles = ROL_INSPECTOR)]
        public ActionResult PendientesEmisionAocr()
        {
            if (!EsRolInspectorSeleccionado())
                return new HttpStatusCodeResult(403, "La bandeja solo está disponible con el rol Inspector activo.");

            var contexto = AocrUserContextService.ToBandejaRoleContext(AocrUserContextService.FromHttpContext(HttpContext));
            var pendientes = new InspectorBandejaService().ObtenerPendientesDocumentosFinales(contexto);
            var modelo = new PendienteEmisionAocrViewModel
            {
                Inspecciones = pendientes.Select(fila => new PendienteEmisionAocrItemViewModel
                {
                    InspeccionId = fila.InspeccionId,
                    SolicitudId = fila.SolicitudId,
                    NumeroSolicitud = fila.NumeroSolicitud,
                    CompaniaRuc = fila.CompaniaRuc,
                    CompaniaNombre = fila.CompaniaNombre,
                    NumeroInspeccion = fila.NumeroInspeccion,
                    TipoTramite = fila.TipoTramite,
                    InspectorAsignado = fila.InspectorAsignado,
                    FechaAprobacionDirdac = fila.FechaAprobacionDirdac,
                    EstadoAocr = fila.EstadoAocr,
                    EstadoCondiciones = fila.EstadoCondiciones,
                    GenerarAocr = fila.GenerarAocr,
                    GenerarCondiciones = fila.GenerarCondiciones
                }).ToList()
            };

            return View(modelo);
        }

        [HttpGet]
        [Authorize(Roles = ROL_INSPECTOR)]
        public ActionResult RedactarEspecificaciones(int inspeccionId)
        {
            if (!EsRolInspectorSeleccionado())
                return new HttpStatusCodeResult(403, "La edición solo está disponible con el rol Inspector activo.");

            var contexto = AocrUserContextService.ToBandejaRoleContext(AocrUserContextService.FromHttpContext(HttpContext));
            var bandejaService = new InspectorBandejaService();
            if (!bandejaService.ObtenerInspeccionesAsignadas(contexto).Any(x => x.CodigoInspeccion == inspeccionId))
                return new HttpStatusCodeResult(403, "La inspección no está asignada al Inspector autenticado.");
            var pendiente = bandejaService.ObtenerPendientesDocumentosFinales(contexto)
                .SingleOrDefault(x => x.InspeccionId == inspeccionId);
            if (pendiente == null)
                return new HttpStatusCodeResult(409, "La inspección no está asignada al Inspector o ya no está habilitada para generar documentos finales.");

            var inspeccion = _inspeccionBL.ObtenerPorId(inspeccionId);
            if (inspeccion == null) return HttpNotFound();
            
            var documentoDao = new DocumentoDAO();
            var doc = documentoDao.ObtenerPorSolicitud(inspeccion.CodigoSolicitud).FirstOrDefault(d => d.TipoDocumento == "CONDICIONES_OPERACION_BORRADOR");
            
            string contenidoBase64 = "";
            if (doc != null && !string.IsNullOrWhiteSpace(doc.RutaGuardada))
            {
                try {
                    if (System.IO.File.Exists(doc.RutaGuardada)) {
                        var texto = System.IO.File.ReadAllText(doc.RutaGuardada, System.Text.Encoding.UTF8);
                        contenidoBase64 = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(texto));
                    }
                } catch { }
            }
            
            ViewBag.InspeccionId = inspeccionId;
            ViewBag.ContenidoBase64 = contenidoBase64;
            return View();
        }

        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR)]
        [ValidateAntiForgeryToken]
        public ActionResult GuardarEspecificaciones(int inspeccionId, string ContenidoBase64)
        {
            if (!EsRolInspectorSeleccionado())
                return new HttpStatusCodeResult(403, "La edición solo está disponible con el rol Inspector activo.");

            var contexto = AocrUserContextService.ToBandejaRoleContext(AocrUserContextService.FromHttpContext(HttpContext));
            var bandejaService = new InspectorBandejaService();
            if (!bandejaService.ObtenerInspeccionesAsignadas(contexto).Any(x => x.CodigoInspeccion == inspeccionId))
                return new HttpStatusCodeResult(403, "La inspección no está asignada al Inspector autenticado.");
            var pendiente = bandejaService.ObtenerPendientesDocumentosFinales(contexto)
                .SingleOrDefault(x => x.InspeccionId == inspeccionId);
            if (pendiente == null)
                return new HttpStatusCodeResult(409, "La inspección no está asignada al Inspector o ya no está habilitada para generar documentos finales.");

            var inspeccion = _inspeccionBL.ObtenerPorId(inspeccionId);
            if (inspeccion == null) return HttpNotFound();

            if (string.IsNullOrWhiteSpace(ContenidoBase64) || ContenidoBase64.Length > 1400000)
                return new HttpStatusCodeResult(400, "El contenido del borrador es obligatorio o excede el tamaño permitido.");

            string textoHtml;
            try
            {
                var bytes = Convert.FromBase64String(ContenidoBase64);
                textoHtml = System.Text.Encoding.UTF8.GetString(bytes);
            }
            catch (FormatException)
            {
                return new HttpStatusCodeResult(400, "El contenido recibido no tiene un formato Base64 válido.");
            }

            if (System.Text.RegularExpressions.Regex.IsMatch(textoHtml,
                @"<\s*script|javascript\s*:|\son[a-z]+\s*=", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                return new HttpStatusCodeResult(400, "El borrador contiene marcado no permitido.");

            var carpeta = CapaNegocio.Helpers.FileStorageHelper.GetPhysicalBasePath("~/App_Data/Borradores");
            if (!System.IO.Directory.Exists(carpeta)) System.IO.Directory.CreateDirectory(carpeta);
            
            var rutaArchivo = System.IO.Path.Combine(carpeta, "BorradorCondiciones_" + inspeccion.CodigoSolicitud + ".txt");
            System.IO.File.WriteAllText(rutaArchivo, textoHtml, System.Text.Encoding.UTF8);
            
            var documentoDao = new DocumentoDAO();
            var docExistente = documentoDao.ObtenerPorSolicitud(inspeccion.CodigoSolicitud)
                .FirstOrDefault(d => string.Equals(d.TipoDocumento, "CONDICIONES_OPERACION_BORRADOR", StringComparison.OrdinalIgnoreCase));
            
            if (docExistente != null)
            {
                docExistente.RutaGuardada = rutaArchivo;
                documentoDao.Actualizar(docExistente);
            }
            else
            {
                var nuevoDoc = new CapaModelo.Documento
                {
                    CodigoSolicitud = inspeccion.CodigoSolicitud,
                    TipoDocumento = "CONDICIONES_OPERACION_BORRADOR",
                    RutaGuardada = rutaArchivo,
                    NombreArchivo = "Borrador Condiciones",
                    Extension = ".txt",
                    Estado = "BORRADOR"
                };
                documentoDao.Crear(nuevoDoc);
            }
            
            TempData["NotificacionExito"] = "Borrador de especificaciones guardado correctamente.";
            return RedirectToAction("PendientesEmisionAocr");
        }

        // =====================================================================
        // AC-10: GENERACIÓN Y REVISIÓN DE CONDICIONES Y LIMITACIONES (INSPECTOR)
        // =====================================================================

        [HttpGet]
        [Authorize(Roles = ROL_INSPECTOR)]
        [Route("Inspector/CondicionesLimitaciones/{id?}")]
        [Route("Inspeccion/CondicionesLimitaciones/{id?}")]
        public ActionResult CondicionesLimitaciones(int id)
        {
            if (!EsRolInspectorSeleccionado())
                return new HttpStatusCodeResult(403, "Acceso denegado: Se requiere tener activo el rol Inspector.");

            try
            {
                var service = new CapaNegocio.Services.CondicionesLimitacionesService();
                var usuarioId = ObtenerCodigoUsuario();
                var rol = Session != null && Session["Rol"] != null ? Session["Rol"].ToString() : "INSPECTOR";

                var vm = service.ObtenerOConstruirViewModel(id, usuarioId, rol);
                return View("~/Views/Inspeccion/CondicionesLimitaciones.cshtml", vm);
            }
            catch (KeyNotFoundException ex)
            {
                return HttpNotFound(ex.Message);
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
                return RedirectToAction("PendientesEmisionAocr");
            }
        }

        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR)]
        [ValidateAntiForgeryToken]
        [Route("Inspector/GenerarBorradorCl")]
        [Route("Inspeccion/GenerarBorradorCl")]
        public ActionResult GenerarBorradorCl(CapaModelo.DTOs.CondicionesLimitacionesSaveRequest request)
        {
            if (!EsRolInspectorSeleccionado())
                return new HttpStatusCodeResult(403, "Acceso denegado: Se requiere rol Inspector.");

            if (request == null)
                return new HttpStatusCodeResult(400, "Solicitud inválida.");

            var service = new CapaNegocio.Services.CondicionesLimitacionesService();
            var usuarioId = ObtenerCodigoUsuario();
            var usuarioNombre = User != null && User.Identity != null ? User.Identity.Name : "Inspector";
            var rol = Session != null && Session["Rol"] != null ? Session["Rol"].ToString() : "INSPECTOR";

            var resultado = service.GuardarBorrador(request, usuarioId, usuarioNombre, rol);
            if (!resultado.Exitoso)
            {
                if (resultado.HttpStatusCode == 409)
                    return new HttpStatusCodeResult(409, resultado.Mensaje);
                if (resultado.HttpStatusCode == 403)
                    return new HttpStatusCodeResult(403, resultado.Mensaje);
                return new HttpStatusCodeResult(resultado.HttpStatusCode, resultado.Mensaje);
            }

            TempData["Success"] = resultado.Mensaje;
            return RedirectToAction("CondicionesLimitaciones", new { id = request.SolicitudId });
        }

        [HttpGet]
        [Authorize(Roles = ROL_INSPECTOR)]
        [Route("Inspector/VistaPreviaCl/{id}")]
        [Route("Inspeccion/VistaPreviaCl/{id}")]
        public ActionResult VistaPreviaCl(int id)
        {
            if (!EsRolInspectorSeleccionado())
                return new HttpStatusCodeResult(403, "Acceso denegado: Se requiere rol Inspector.");

            try
            {
                var service = new CapaNegocio.Services.CondicionesLimitacionesService();
                var usuarioId = ObtenerCodigoUsuario();
                var rol = Session != null && Session["Rol"] != null ? Session["Rol"].ToString() : "INSPECTOR";

                var pdfBytes = service.GenerarVistaPrevia(id, usuarioId, rol);
                Response.AppendHeader("Content-Disposition", $"inline; filename=VistaPrevia_CL_{id}.pdf");
                return File(pdfBytes, "application/pdf");
            }
            catch (Exception ex)
            {
                return new HttpStatusCodeResult(400, ex.Message);
            }
        }

        [HttpPost]
        [Authorize(Roles = ROL_INSPECTOR)]
        [ValidateAntiForgeryToken]
        [Route("Inspector/RemitirClCoordinador")]
        [Route("Inspeccion/RemitirClCoordinador")]
        public ActionResult RemitirClCoordinador(int id, string observacion)
        {
            if (!EsRolInspectorSeleccionado())
                return new HttpStatusCodeResult(403, "Acceso denegado: Se requiere rol Inspector.");

            var service = new CapaNegocio.Services.CondicionesLimitacionesService();
            var usuarioId = ObtenerCodigoUsuario();
            var usuarioNombre = User != null && User.Identity != null ? User.Identity.Name : "Inspector";
            var rol = Session != null && Session["Rol"] != null ? Session["Rol"].ToString() : "INSPECTOR";

            var resultado = service.RemitirACoordinador(id, usuarioId, usuarioNombre, rol, observacion);
            if (!resultado.Exitoso)
            {
                if (resultado.HttpStatusCode == 409) return new HttpStatusCodeResult(409, resultado.Mensaje);
                return new HttpStatusCodeResult(resultado.HttpStatusCode, resultado.Mensaje);
            }

            TempData["Success"] = resultado.Mensaje;
            return RedirectToAction("CondicionesLimitaciones", new { id });
        }

        [HttpGet]
        [Authorize(Roles = ROL_INSPECTOR)]
        [Route("Inspector/DocumentosFinales")]
        [Route("Inspeccion/DocumentosFinales")]
        public ActionResult DocumentosFinales()
        {
            if (!EsRolInspectorSeleccionado()) return new HttpStatusCodeResult(403, "Acceso exclusivo del Inspector activo.");
            var ctx = _usuarioContexto.ObtenerContextoActual();
            if (ctx == null || ctx.UsuarioId <= 0) return new HttpStatusCodeResult(401);
            var actor = new EntregaFinalActor
            {
                UsuarioId = ctx.UsuarioId,
                UsuarioNombre = ctx.Nombre,
                RolActivo = Session != null && Session["Rol"] != null ? Session["Rol"].ToString() : ROL_INSPECTOR,
                Ip = Request != null ? Request.UserHostAddress : null
            };
            return View("DocumentosFinales", new EntregaFinalService().ListarDocumentos(actor));
        }
    }
}
