using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Web;
using System.Web.Mvc;
using CapaDatos.Constants;
using CapaDatos.DAOs;
using CapaModelo;
using CapaNegocio.Helpers;
using CapaNegocio.Services;
using CapaPresentacion.Helpers;
using CapaPresentacion.Models;
using Rotativa;

namespace CapaPresentacion.Services
{
    public sealed class FirmaAocrContexto
    {
        public SolicitudAOCR Solicitud { get; set; }
        public Inspeccion Inspeccion { get; set; }
        public InspeccionInformeTecnico Informe { get; set; }
        public Certificado Certificado { get; set; }
        public AocrFirmaDocumento Firma { get; set; }
        public AocrFirmaDocumento FirmaReconocimiento { get; set; }
        public AocrFirmaDocumento FirmaCondiciones { get; set; }
        public AocrDocumentoGenerado DocumentoReconocimiento { get; set; }
        public AocrDocumentoGenerado DocumentoCondiciones { get; set; }
        public List<AeronaveSolicitud> Aeronaves { get; set; }
        public AocrDocumentoPdfViewModel Documento { get; set; }
        public List<string> CamposFaltantes { get; set; }
        public bool PdfExiste { get; set; }
        public long PdfBytes { get; set; }
        public bool PdfFirmadoExiste { get; set; }
        public long PdfFirmadoBytes { get; set; }
    }

    public sealed class FirmaAocrOperacionResultado
    {
        public bool Ok { get; set; }
        public int Code { get; set; }
        public string Message { get; set; }
        public int SolicitudId { get; set; }
        public string RutaPdf { get; set; }
        public string RutaPdfFirmado { get; set; }
        public string HashPdfFirmado { get; set; }
        public long Bytes { get; set; }
        public string EstadoAocr { get; set; }
        public string EstadoSolicitud { get; set; }
        public string UrlDescarga { get; set; }
        public string RedirectUrl { get; set; }
        public List<string> CamposFaltantes { get; set; }
        public bool PuedeGenerarPdf { get; set; }
        public bool PuedeFirmar { get; set; }
        public int CamposActualizados { get; set; }
    }

    public sealed class FirmaAocrValidationResult
    {
        public bool Ok { get; set; }
        public List<string> CamposFaltantes { get; set; }
        public bool PuedeGenerarPdf { get; set; }
        public bool PuedeFirmar { get; set; }
        public string Mensaje { get; set; }
    }

    public sealed class FirmaAocrValidationService
    {
        public FirmaAocrValidationResult ValidarDatosObligatorios(FirmaAocrContexto contexto)
        {
            var campos = contexto != null && contexto.CamposFaltantes != null
                ? contexto.CamposFaltantes
                : new List<string> { "contexto del documento AOCR" };
            var ok = campos.Count == 0;
            var informeAprobado = FirmaAocrWorkflowService.InformesAprobados(contexto);
            var puedeGenerar = ok && FirmaAocrWorkflowService.PuedePrepararDocumentos(contexto) && contexto != null && !contexto.PdfFirmadoExiste;
            var puedeFirmar = puedeGenerar && informeAprobado && contexto.PdfExiste;

            Trace.TraceInformation(
                "[FIRMA_AOCR_V2][VALIDATION] SolicitudId=" + (contexto != null && contexto.Solicitud != null ? contexto.Solicitud.CodigoSolicitud : 0) +
                "; CamposFaltantes=" + (campos.Count > 0 ? string.Join("|", campos) : "ninguno") +
                "; PuedeGenerarPdf=" + puedeGenerar +
                "; PuedeFirmar=" + puedeFirmar);
            Trace.TraceInformation(
                "[FIRMA_AOCR][VALIDAR_RESULT] SolicitudId=" + (contexto != null && contexto.Solicitud != null ? contexto.Solicitud.CodigoSolicitud : 0) +
                "; DatosCompletos=" + ok +
                "; Pendientes=" + (campos.Count > 0 ? string.Join("|", campos) : "ninguno") + ";");

            return new FirmaAocrValidationResult
            {
                Ok = ok,
                CamposFaltantes = campos,
                PuedeGenerarPdf = puedeGenerar,
                PuedeFirmar = puedeFirmar,
                Mensaje = ok ? "Datos AOCR completos." : "El AOCR tiene campos obligatorios incompletos."
            };
        }
    }

    public sealed class FirmaAocrAuthorizationService
    {
        private static readonly string[] RolesFirma = AocrRolesInstitucionales.RolesAcceso;

        public bool UsuarioPuedeEntrar(IPrincipal user)
        {
            return RolesFirma.Any(rol => user != null && user.IsInRole(rol));
        }

        public string ObtenerRolActual(IPrincipal user)
        {
            return RolesFirma.FirstOrDefault(rol => user != null && user.IsInRole(rol)) ?? string.Empty;
        }

        public bool UsuarioPuedeGenerar(IPrincipal user)
        {
            return user != null && user.IsInRole(AocrRolesInstitucionales.Inspector);
        }

        public bool UsuarioPuedeFirmar(IPrincipal user, string tipoDocumento)
        {
            var tipo = FirmaAocrWorkflowService.NormalizarTipoDocumento(tipoDocumento);
            if (string.Equals(tipo, "RECONOCIMIENTO", StringComparison.OrdinalIgnoreCase))
                return user != null && AocrRolesInstitucionales.DirdacAliases.Any(user.IsInRole);
            return user != null && AocrRolesInstitucionales.DcavAliases.Any(user.IsInRole);
        }
    }

    /// <summary>
    /// Aplica a la pantalla los permisos del rol seleccionado en sesion. El principal
    /// puede contener varios roles, por lo que no debe usarse por si solo para decidir
    /// que controles se muestran al usuario.
    /// </summary>
    public static class FirmaAocrActiveRoleViewPolicy
    {
        public static bool PuedeConsultarPdfCoordinador(SidebarPermissionSnapshot permisos, AocrDocumentoGenerado documento)
        {
            return permisos != null && permisos.EsCoordinadorRol
                && documento != null && !string.IsNullOrWhiteSpace(documento.RutaDocumento)
                && (string.Equals(documento.TipoDocumento, "RECONOCIMIENTO", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(documento.TipoDocumento, "CONDICIONES_LIMITACIONES", StringComparison.OrdinalIgnoreCase));
        }

        public static bool PuedeConsultarDocumentoDircav(SidebarPermissionSnapshot permisos, AocrDocumentoGenerado documento)
        {
            return permisos != null && permisos.EsDcavRol
                && documento != null && documento.Bloqueado;
        }

        public static bool PuedeConsultarPaqueteCoordinador(SidebarPermissionSnapshot permisos, AocrDocumentoGenerado documento)
        {
            return permisos != null && permisos.EsCoordinadorRol
                && documento != null && documento.Bloqueado
                && string.Equals(documento.Estado, AocrEstadosProceso.DocumentosFinalesCoordinador, StringComparison.OrdinalIgnoreCase);
        }

        public static void Aplicar(FirmaAocrInstitucionalViewModel model, SidebarPermissionSnapshot permisos)
        {
            if (model == null || permisos == null)
            {
                return;
            }

            model.RolActual = !string.IsNullOrWhiteSpace(permisos.RolDisplay)
                ? permisos.RolDisplay
                : permisos.RolActual;

            var documentos = model.Documentos ?? new List<FirmaAocrDocumentoItemViewModel>();
            if (permisos.EsInspectorRol)
            {
                model.EsInspector = true;
                foreach (var documento in documentos)
                {
                    documento.PuedeFirmar = false;
                }
                model.PuedeFirmar = false;
                return;
            }

            model.EsInspector = false;
            model.PuedeGuardarDatos = false;
            model.PuedeGenerar = false;
            model.PuedeRegenerar = false;
            model.PuedeEnviarParaFirma = false;

            foreach (var documento in documentos)
            {
                documento.PuedeGenerar = false;
            }

            if (permisos.EsDirdacRol)
            {
                documentos = documentos
                    .Where(d => string.Equals(
                        FirmaAocrWorkflowService.NormalizarTipoDocumento(d.TipoDocumento),
                        AocrCierrePorTipoTramiteService.Reconocimiento,
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();
                AplicarFirmaDocumento(documentos, model.InformeAprobado && model.DocumentoCompleto, AocrEstadosProceso.AocrPendienteDirdac);
                model.ResponsableFirma = "DIRDAC";
            }
            else if (permisos.EsDcavRol)
            {
                documentos = documentos
                    .Where(d => string.Equals(
                        FirmaAocrWorkflowService.NormalizarTipoDocumento(d.TipoDocumento),
                        AocrCierrePorTipoTramiteService.Condiciones,
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();
                AplicarFirmaDocumento(documentos, model.InformeAprobado && model.DocumentoCompleto, AocrEstadosProceso.PendienteFirmaCondicionesDcav);
                model.ResponsableFirma = "DCAV";
            }
            else
            {
                foreach (var documento in documentos)
                {
                    documento.PuedeFirmar = false;
                }

                if (permisos.EsCoordinadorRol)
                {
                    model.MotivoBloqueo = "Seguimiento habilitado para CoordinaciÃ³n. La generaciÃ³n de los documentos finales corresponde al Inspector asignado.";
                    model.ResponsableFirma = "Inspector asignado / DIRDAC / DCAV";
                }
            }

            model.Documentos = documentos;
            model.PuedeFirmar = documentos.Any(d => d.PuedeFirmar);
            if (!model.PuedeFirmar && model.InformeAprobado && model.DocumentoCompleto
                && (permisos.EsDirdacRol || permisos.EsDcavRol))
            {
                model.MotivoBloqueo = ConstruirMotivoPendiente(documentos, permisos.EsDirdacRol);
            }
        }

        private static void AplicarFirmaDocumento(IEnumerable<FirmaAocrDocumentoItemViewModel> documentos, bool requisitosCompletos, string estadoPendiente)
        {
            foreach (var documento in documentos)
            {
                documento.PuedeFirmar = requisitosCompletos && documento.PdfExiste
                    && !documento.Firmado
                    && documento.Bloqueado
                    && string.Equals(documento.EstadoWorkflow, estadoPendiente, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static string ConstruirMotivoPendiente(IList<FirmaAocrDocumentoItemViewModel> documentos, bool esDirdac)
        {
            var nombre = esDirdac ? "Documento AOCR" : "Documento Condiciones y Limitaciones";
            var documento = documentos.FirstOrDefault();
            if (documento == null || !documento.PdfExiste)
            {
                return "El " + nombre + " todavía no ha sido generado por el Inspector asignado.";
            }

            if (!documento.Bloqueado)
            {
                return "El " + nombre + " aún es un borrador. El Inspector debe finalizarlo y enviarlo para firma.";
            }

            if (documento.Firmado)
            {
                return "El " + nombre + " ya fue firmado.";
            }

            return "El " + nombre + " todavía no se encuentra en el estado habilitado para firma institucional.";
        }
    }

    public sealed class FirmaAocrWorkflowService
    {
        private readonly SolicitudAOCRDAO _solicitudDao = new SolicitudAOCRDAO();
        private readonly InspeccionDAO _inspeccionDao = new InspeccionDAO();
        private readonly InspeccionInformeDAO _informeDao = new InspeccionInformeDAO();
        private readonly CertificadoDAO _certificadoDao = new CertificadoDAO();
        private readonly AeronaveSolicitudDAO _aeronaveDao = new AeronaveSolicitudDAO();
        private readonly AocrFirmaDocumentoDAO _firmaDao = new AocrFirmaDocumentoDAO();
        private readonly AocrDocumentoGeneradoDAO _documentoGeneradoDao = new AocrDocumentoGeneradoDAO();
        private readonly FirmaAocrAuthorizationService _authorizationService;
        private readonly FirmaAocrStorageService _storageService;

        public FirmaAocrWorkflowService(FirmaAocrAuthorizationService authorizationService, FirmaAocrStorageService storageService)
        {
            _authorizationService = authorizationService;
            _storageService = storageService;
        }

        public FirmaAocrContexto CargarContexto(int solicitudId)
        {
            var solicitud = _solicitudDao.ObtenerPorId(solicitudId);
            if (solicitud == null)
            {
                return null;
            }

            var inspecciones = _inspeccionDao.ListarPorSolicitud(solicitudId) ?? new List<Inspeccion>();
            var inspeccion = inspecciones
                .OrderByDescending(i => i != null ? i.FechaProgramada : null)
                .ThenByDescending(i => i != null ? i.CodigoInspeccion : 0)
                .FirstOrDefault();
            var informe = inspeccion != null ? _informeDao.ObtenerUltimoPorInspeccion(inspeccion.CodigoInspeccion) : null;
            var certificado = _certificadoDao.ObtenerPorSolicitud(solicitudId);
            var firma = _firmaDao.ObtenerUltimoPorSolicitudTipo(solicitudId, "RECONOCIMIENTO");
            var firmaCondiciones = _firmaDao.ObtenerUltimoPorSolicitudTipo(solicitudId, "CONDICIONES_LIMITACIONES")
                ?? _firmaDao.ObtenerUltimoPorSolicitudTipo(solicitudId, "CONDICIONES");
            var documentoReconocimiento = _documentoGeneradoDao.ObtenerUltimoPorSolicitudTipo(solicitudId, "RECONOCIMIENTO");
            var documentoCondiciones = _documentoGeneradoDao.ObtenerUltimoPorSolicitudTipo(solicitudId, "CONDICIONES_LIMITACIONES")
                ?? _documentoGeneradoDao.ObtenerUltimoPorSolicitudTipo(solicitudId, "CONDICIONES");
            var aeronaves = _aeronaveDao.ObtenerPorSolicitud(solicitudId) ?? new List<AeronaveSolicitud>();
            var documento = ConstruirDocumentoPdfModel(solicitud, inspeccion, informe, certificado, aeronaves);
            var datos = _certificadoDao.ObtenerDatosDocumentales(solicitudId);
            var estacionesDatos = new SolicitudEstacionDAO().ListarPorSolicitud(solicitudId).Where(e=>e.Activo).ToList();
            AplicarDatosDocumentales(documento,datos,estacionesDatos);
            documento.NumeroAocr=PrimerValorNoVacio(_certificadoDao.ObtenerNumeroPersistido(solicitudId),documento.NumeroAocr);
            Trace.TraceInformation("[FIRMA_AOCR][INFORME_ESTADO] SolicitudId=" + solicitudId
                + "; InformeId=" + (informe != null ? informe.CodigoInforme : 0)
                + "; EstadoInforme=" + (informe != null ? informe.EstadoInforme : string.Empty)
                + "; InformeAprobado=" + InformeAprobadoDireccion(informe) + ";");
            Trace.TraceInformation("[FIRMA_AOCR][DATOS_LOAD] SolicitudId=" + solicitudId
                + "; EstadoExplotador='" + (documento != null ? documento.EstadoExplotador : string.Empty) + "'"
                + "; FechaVencimiento='" + (documento != null && documento.FechaVencimiento.HasValue ? documento.FechaVencimiento.Value.ToString("dd/MM/yyyy") : string.Empty) + "'"
                + "; FechaEmision='" + (documento != null && documento.FechaEmisionDocumento != default(DateTime) ? documento.FechaEmisionDocumento.ToString("dd/MM/yyyy") : string.Empty) + "'"
                + "; CodigoAocr='" + (documento != null ? documento.NumeroAocr : string.Empty) + "';");

            var rutaReconocimiento = documentoReconocimiento != null && !string.IsNullOrWhiteSpace(documentoReconocimiento.RutaDocumento)
                ? documentoReconocimiento.RutaDocumento
                : (certificado != null ? certificado.RutaDocumento : null);
            var pdfFisico = _storageService.ResolverRutaFisica(rutaReconocimiento);
            var firmadoFisico = firma != null ? _storageService.ResolverRutaFisica(firma.RutaDocumento) : null;
            var pdfExiste = !string.IsNullOrWhiteSpace(pdfFisico) && File.Exists(pdfFisico);
            var firmadoExiste = !string.IsNullOrWhiteSpace(firmadoFisico) && File.Exists(firmadoFisico);

            return new FirmaAocrContexto
            {
                Solicitud = solicitud,
                Inspeccion = inspeccion,
                Informe = informe,
                Certificado = certificado,
                Firma = firma,
                FirmaReconocimiento = firma,
                FirmaCondiciones = firmaCondiciones,
                DocumentoReconocimiento = documentoReconocimiento,
                DocumentoCondiciones = documentoCondiciones,
                Aeronaves = aeronaves,
                Documento = documento,
                CamposFaltantes = ObtenerCamposObligatoriosFaltantesAocrOficial(documento,
                    exigirEquiposPorEstacion: documentoCondiciones == null || !documentoCondiciones.Bloqueado),
                PdfExiste = pdfExiste,
                PdfBytes = pdfExiste ? new FileInfo(pdfFisico).Length : 0,
                PdfFirmadoExiste = firmadoExiste,
                PdfFirmadoBytes = firmadoExiste ? new FileInfo(firmadoFisico).Length : 0
            };
        }

        public FirmaAocrInstitucionalViewModel ConstruirViewModel(int solicitudId, IPrincipal user, UrlHelper url)
        {
            var contexto = CargarContexto(solicitudId);
            if (contexto == null)
            {
                return new FirmaAocrInstitucionalViewModel
                {
                    SolicitudId = solicitudId,
                    MotivoBloqueo = "La solicitud AOCR indicada no existe.",
                    CamposFaltantes = new List<string>(),
                    UrlVolverBandeja = url.Action("PendientesDireccion", "Inspeccion")
                };
            }

            var autorizado = _authorizationService.UsuarioPuedeEntrar(user);
            var camposFaltantes = contexto.CamposFaltantes ?? new List<string>();
            var documentoCompleto = !camposFaltantes.Any();
            string motivoInforme;
            var informeAprobado = InformesAprobados(contexto, out motivoInforme);
            var puedeFirmar = autorizado && contexto.PdfExiste && !contexto.PdfFirmadoExiste && documentoCompleto && informeAprobado;
            var puedeGenerarInspector = _authorizationService.UsuarioPuedeGenerar(user)
                && contexto.Inspeccion != null;
            var documentos = ConstruirDocumentosFirma(solicitudId, contexto, user, documentoCompleto, informeAprobado, url);
            var todosFirmados = documentos.Count > 0 && documentos.All(d => d.Firmado);
            var algunPdfGenerado = documentos.Any(d => d.PdfExiste);
            var algunaFirma = documentos.Any(d => d.Firmado);
            var motivo = ConstruirMotivoBloqueo(autorizado, algunPdfGenerado, todosFirmados, documentoCompleto, informeAprobado);
            if (autorizado && !informeAprobado && !todosFirmados)
                motivo = motivoInforme;
            if (puedeGenerarInspector && PuedePrepararDocumentos(contexto) && !informeAprobado)
                motivo = "Puede preparar AOCR y Condiciones y Limitaciones. Las firmas institucionales requieren la revisión de DCAV y la remisión correspondiente.";
            var solicitud = contexto.Solicitud;
            var certificado = contexto.Certificado;
            var firma = contexto.Firma;
            if (autorizado && documentoCompleto && informeAprobado && !contexto.PdfFirmadoExiste && !contexto.PdfExiste)
            {
                Trace.TraceInformation("[FIRMA_AOCR][GENERAR_PDF_ENABLED] SolicitudId=" + solicitudId + ";");
            }

            if (puedeFirmar)
            {
                Trace.TraceInformation("[FIRMA_AOCR][FIRMA_ENABLED] SolicitudId=" + solicitudId + ";");
            }

            return new FirmaAocrInstitucionalViewModel
            {
                SolicitudId = solicitudId,
                AocrId = certificado != null ? certificado.CodigoCertificado : 0,
                NumeroSolicitud = solicitud.NumeroSolicitud ?? solicitud.CodigoSolicitud.ToString(),
                Operadora = PrimerValorNoVacio(solicitud.RazonSocial, solicitud.NombreOperador, solicitud.NombreComercial),
                CodigoAocr = PrimerValorNoVacio(contexto.Documento.NumeroAocr, certificado != null ? certificado.NumeroCertificado : null),
                EstadoSolicitud = solicitud.Estado,
                EstadoAocr = todosFirmados ? "AOCR_LEGALIZADO" : (algunaFirma ? "FIRMA_PARCIAL" : (algunPdfGenerado ? "PDFS_PENDIENTES_FIRMA" : "PENDIENTE_GENERAR_PDF")),
                InformeTecnicoEstado = contexto.Informe != null ? contexto.Informe.EstadoInforme : "Sin informe",
                ResultadoTecnico = contexto.Informe != null ? contexto.Informe.Resultado : "Sin resultado",
                ResponsableFirma = "Direccion / DIRDAC",
                UsuarioActual = user != null && user.Identity != null ? user.Identity.Name : string.Empty,
                RolActual = _authorizationService.ObtenerRolActual(user),
                CargoFirmante = contexto.Documento.CargoFirmante,
                FechaGeneracion = certificado != null ? certificado.FechaEmision : null,
                FechaFirma = firma != null && firma.FechaFirma != DateTime.MinValue ? (DateTime?)firma.FechaFirma : null,
                NombreArchivoPdf = contexto.PdfExiste ? Path.GetFileName(_storageService.ResolverRutaFisica(certificado.RutaDocumento)) : null,
                NombreArchivoFirmado = contexto.PdfFirmadoExiste ? Path.GetFileName(_storageService.ResolverRutaFisica(firma.RutaDocumento)) : null,
                PdfExiste = algunPdfGenerado,
                PdfFirmadoExiste = todosFirmados,
                TamanioPdf = contexto.PdfBytes,
                TamanioPdfFirmado = contexto.PdfFirmadoBytes,
                HashPdfFirmado = firma != null ? firma.HashDocumento : null,
                RutaPdf = certificado != null ? certificado.RutaDocumento : null,
                RutaPdfFirmado = firma != null ? firma.RutaDocumento : null,
                PuedeGenerar = puedeGenerarInspector && documentoCompleto && PuedePrepararDocumentos(contexto) && !todosFirmados,
                PuedeRegenerar = puedeGenerarInspector && documentoCompleto && PuedePrepararDocumentos(contexto) && !todosFirmados,
                PuedeFirmar = documentos.Any(d => d.PuedeFirmar),
                InformeAprobado = informeAprobado,
                DocumentoCompleto = documentoCompleto,
                MotivoBloqueo = motivo,
                CamposFaltantes = camposFaltantes,
                EstadoExplotador = contexto.Documento != null ? contexto.Documento.EstadoExplotador : null,
                FechaVencimiento = contexto.Documento != null ? contexto.Documento.FechaVencimiento : null,
                NombreDirectorGeneral = contexto.Documento != null ? contexto.Documento.NombreDirectorGeneral : null,
                NombreDirectorCertificacion = contexto.Documento != null ? contexto.Documento.NombreDirectorCertificacion : null,
                FechaEmisionDocumento = contexto.Documento != null ? (DateTime?)contexto.Documento.FechaEmisionDocumento : null,
                AocOriginalNumero = contexto.Documento != null ? contexto.Documento.AocOriginalNumero : null,
                SolicitudesOriginales = _certificadoDao.ListarOriginales(solicitudId).Select(o=>new SelectListItem{Value=o.Item1.ToString(),Text=o.Item2,Selected=contexto.Documento.DatosDocumentales.SolicitudOriginalId==o.Item1}).ToList(),
                TipoSolicitud = solicitud.TipoSolicitud,
                DatosDocumentales = contexto.Documento.DatosDocumentales,
                PermisoOperacionCnac = contexto.Documento.DatosDocumentales.PermisoCnacNumero,
                EquiposVueloDisponibles = contexto.Documento.AeronavesCondiciones.Select(a => a.ModeloTipo).ToList(),
                CondicionBaseOperacion = contexto.Documento != null ? contexto.Documento.CondicionBaseOperacion : null,
                PuedeGuardarDatos = puedeGenerarInspector && !todosFirmados,
                UrlGuardarDatos = url.Action("GuardarDatos", "FirmaAocr", new { solicitudId }),
                UrlGenerar = url.Action("GenerarPdf", "FirmaAocr", new { solicitudId }),
                UrlVerPdf = url.Action("VerPdf", "FirmaAocr", new { solicitudId, firmado = false }),
                UrlDescargarPdf = url.Action("DescargarPdf", "FirmaAocr", new { solicitudId, firmado = false }),
                UrlVerPdfFirmado = url.Action("VerPdf", "FirmaAocr", new { solicitudId, firmado = true }),
                UrlDescargarFirmado = url.Action("DescargarFirmado", "FirmaAocr", new { solicitudId }),
                UrlFirmar = url.Action("Firmar", "FirmaAocr", new { solicitudId }),
                UrlVolverBandeja = url.Action("PendientesDireccion", "Inspeccion"),
                UrlCompletarDatos = url.Action("Index", "FirmaAocr", new { solicitudId }),
                Documentos = documentos,
                AmbosDocumentosFirmados = todosFirmados,
                EsInspector = puedeGenerarInspector,
                PuedeEnviarParaFirma = puedeGenerarInspector && documentoCompleto && documentos.Count > 0
                    && documentos.All(d => d.PdfExiste && !d.Firmado)
                    && documentos.All(d =>
                    {
                        var doc = string.Equals(d.TipoDocumento, "RECONOCIMIENTO", StringComparison.OrdinalIgnoreCase)
                            ? contexto.DocumentoReconocimiento
                            : contexto.DocumentoCondiciones;
                        return doc != null && doc.Completo && !doc.Bloqueado;
                    }),
                UrlEnviarParaFirma = url.Action("FinalizarDocumentosYEnviarParaFirma", "FirmaAocr", new { solicitudId })
            };
        }

        public void RegistrarDocumentoGenerado(FirmaAocrContexto contexto, string tipoDocumento, string rutaRelativa, long bytes, int usuarioId, string usuarioNombre)
        {
            if (contexto == null || contexto.Solicitud == null || string.IsNullOrWhiteSpace(rutaRelativa))
            {
                return;
            }

            var tipo = NormalizarTipoDocumento(tipoDocumento);
            var rutaFisica = _storageService.ResolverRutaFisica(rutaRelativa);
            var hashPdf = CalcularHashArchivo(rutaFisica);
            _documentoGeneradoDao.Registrar(new AocrDocumentoGenerado
            {
                CodigoSolicitud = contexto.Solicitud.CodigoSolicitud,
                CodigoInspeccion = contexto.Inspeccion != null ? (int?)contexto.Inspeccion.CodigoInspeccion : null,
                TipoDocumento = tipo,
                NumeroAocr = contexto.Documento != null ? contexto.Documento.NumeroAocr : null,
                NombreArchivo = !string.IsNullOrWhiteSpace(rutaFisica) ? Path.GetFileName(rutaFisica) : null,
                RutaDocumento = rutaRelativa,
                TamanioPdf = bytes,
                Estado = string.Equals(tipo, "RECONOCIMIENTO", StringComparison.OrdinalIgnoreCase)
                    ? AocrEstadosProceso.AocrListoParaFirma
                    : AocrEstadosProceso.CondicionesListasParaFirma,
                FechaGeneracion = DateTime.Now,
                CodigoUsuario = usuarioId > 0 ? (int?)usuarioId : null,
                UsuarioNombre = usuarioNombre,
                Completo = bytes > 0 && !string.IsNullOrWhiteSpace(hashPdf),
                HashPdf = hashPdf,
                Vigente = true,
                VersionConcurrencia = 1
            });

            if (string.Equals(tipo, "RECONOCIMIENTO", StringComparison.OrdinalIgnoreCase))
            {
                SincronizarCertificadoPdfOficial(contexto, rutaRelativa, usuarioId, usuarioNombre);
            }
        }

        public static string NormalizarTipoDocumento(string tipoDocumento)
        {
            var tipo = (tipoDocumento ?? string.Empty).Trim().ToUpperInvariant();
            if (tipo == "CONDICIONES" || tipo == "CONDICIONES_LIMITACIONES")
            {
                return "CONDICIONES_LIMITACIONES";
            }

            return "RECONOCIMIENTO";
        }

        private static string CalcularHashArchivo(string rutaFisica)
        {
            if (string.IsNullOrWhiteSpace(rutaFisica) || !File.Exists(rutaFisica))
            {
                return null;
            }

            using (var stream = File.OpenRead(rutaFisica))
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private List<FirmaAocrDocumentoItemViewModel> ConstruirDocumentosFirma(int solicitudId, FirmaAocrContexto contexto, IPrincipal user, bool documentoCompleto, bool informeAprobado, UrlHelper url)
        {
            var resultado = new List<FirmaAocrDocumentoItemViewModel>();
            var plan = new AocrCierrePorTipoTramiteService().Resolver(contexto != null ? contexto.Solicitud : null);
            if (plan.EsValido && plan.GenerarAocr)
                resultado.Add(ConstruirDocumentoFirmaItem(solicitudId, "RECONOCIMIENTO", "Documento AOCR", "Reconocimiento de Certificado de Explotador de Servicios Aereos", contexto, contexto.DocumentoReconocimiento, contexto.FirmaReconocimiento, user, documentoCompleto, informeAprobado, url));
            if (plan.EsValido && plan.GenerarCondiciones)
                resultado.Add(ConstruirDocumentoFirmaItem(solicitudId, "CONDICIONES_LIMITACIONES", "Documento Condiciones", "Condiciones y Limitaciones", contexto, contexto.DocumentoCondiciones, contexto.FirmaCondiciones, user, documentoCompleto, informeAprobado, url));
            return resultado;
        }

        private FirmaAocrDocumentoItemViewModel ConstruirDocumentoFirmaItem(int solicitudId, string tipoDocumento, string titulo, string descripcion, FirmaAocrContexto contexto, AocrDocumentoGenerado documento, AocrFirmaDocumento firma, IPrincipal user, bool documentoCompleto, bool informeAprobado, UrlHelper url)
        {
            var tipo = NormalizarTipoDocumento(tipoDocumento);
            var rutaPdf = documento != null ? documento.RutaDocumento : null;
            if (string.Equals(tipo, "RECONOCIMIENTO", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(rutaPdf) && contexto.Certificado != null)
            {
                rutaPdf = contexto.Certificado.RutaDocumento;
            }

            var rutaPdfFisica = _storageService.ResolverRutaFisica(rutaPdf);
            var pdfExiste = !string.IsNullOrWhiteSpace(rutaPdfFisica) && File.Exists(rutaPdfFisica);
            var rutaFirmadaFisica = firma != null ? _storageService.ResolverRutaFisica(firma.RutaDocumento) : null;
            var firmado = !string.IsNullOrWhiteSpace(rutaFirmadaFisica) && File.Exists(rutaFirmadaFisica);
            var puedeGenerar = _authorizationService.UsuarioPuedeGenerar(user) && documentoCompleto && PuedePrepararDocumentos(contexto) && !firmado
                && (documento == null || !documento.Bloqueado);
            var estadoPendiente = string.Equals(tipo, "RECONOCIMIENTO", StringComparison.OrdinalIgnoreCase)
                ? AocrEstadosProceso.AocrPendienteDirdac
                : AocrEstadosProceso.PendienteFirmaCondicionesDcav;
            var puedeFirmar = _authorizationService.UsuarioPuedeFirmar(user, tipo) && pdfExiste && !firmado
                && informeAprobado && documento != null && documento.Bloqueado && string.Equals(documento.Estado, estadoPendiente, StringComparison.OrdinalIgnoreCase);

            return new FirmaAocrDocumentoItemViewModel
            {
                TipoDocumento = tipo,
                Titulo = titulo,
                Descripcion = descripcion,
                Estado = firmado ? "Firmado" : (pdfExiste ? "Generado" : "Pendiente"),
                NombreArchivoPdf = pdfExiste ? Path.GetFileName(rutaPdfFisica) : null,
                NombreArchivoFirmado = firmado ? Path.GetFileName(rutaFirmadaFisica) : null,
                PdfExiste = pdfExiste,
                Firmado = firmado,
                Bloqueado = documento != null && documento.Bloqueado,
                EstadoWorkflow = documento != null ? documento.Estado : null,
                PuedeGenerar = puedeGenerar,
                PuedeFirmar = puedeFirmar,
                Paginas = 1,
                TamanioPdf = pdfExiste ? new FileInfo(rutaPdfFisica).Length : 0,
                TamanioPdfFirmado = firmado ? new FileInfo(rutaFirmadaFisica).Length : 0,
                HashPdfFirmado = firma != null ? firma.HashDocumento : null,
                FechaGeneracion = documento != null && documento.FechaGeneracion != DateTime.MinValue ? (DateTime?)documento.FechaGeneracion : (string.Equals(tipo, "RECONOCIMIENTO", StringComparison.OrdinalIgnoreCase) && contexto.Certificado != null ? contexto.Certificado.FechaEmision : null),
                FechaFirma = firma != null && firma.FechaFirma != DateTime.MinValue ? (DateTime?)firma.FechaFirma : null,
                UrlGenerar = url.Action("GenerarPdf", "FirmaAocr", new { solicitudId, tipoDocumento = tipo }),
                UrlVerPdf = pdfExiste ? url.Action("VerPdf", "FirmaAocr", new { solicitudId, tipoDocumento = tipo, firmado = false }) : null,
                UrlDescargarPdf = pdfExiste ? url.Action("DescargarPdf", "FirmaAocr", new { solicitudId, tipoDocumento = tipo, firmado = false }) : null,
                UrlVerPdfFirmado = firmado ? url.Action("VerPdf", "FirmaAocr", new { solicitudId, tipoDocumento = tipo, firmado = true }) : null,
                UrlDescargarFirmado = firmado ? url.Action("DescargarFirmado", "FirmaAocr", new { solicitudId, tipoDocumento = tipo }) : null,
                UrlFirmar = url.Action("Firmar", "FirmaAocr", new { solicitudId, tipoDocumento = tipo })
            };
        }

        public FirmaAocrOperacionResultado GuardarDatosObligatorios(
            int solicitudId,
            string estadoExplotador,
            DateTime? fechaVencimiento,
            string nombreDirectorGeneral,
            string nombreDirectorCertificacion,
            int usuarioId,
            string usuarioNombre)
        {
            var contexto = CargarContexto(solicitudId);
            if (contexto == null || contexto.Solicitud == null)
            {
                return new FirmaAocrOperacionResultado
                {
                    Ok = false,
                    Code = 404,
                    Message = "La solicitud AOCR indicada no existe.",
                    SolicitudId = solicitudId
                };
            }

            var camposActualizados = 0;
            if (!string.Equals(contexto.Solicitud.Pais ?? string.Empty, estadoExplotador ?? string.Empty, StringComparison.Ordinal))
            {
                contexto.Solicitud.Pais = (estadoExplotador ?? string.Empty).Trim();
                contexto.Solicitud.UpdatedBy = !string.IsNullOrWhiteSpace(usuarioNombre) ? usuarioNombre : "sistema";
                _solicitudDao.Actualizar(contexto.Solicitud);
                camposActualizados++;
            }

            var certificado = contexto.Certificado ?? _certificadoDao.ObtenerPorSolicitud(solicitudId);
            if (certificado == null || certificado.CodigoCertificado <= 0)
            {
                certificado = new Certificado
                {
                    CodigoSolicitud = solicitudId,
                    NumeroCertificado = contexto.Documento != null ? contexto.Documento.NumeroAocr : null,
                    Tipo = "AOCR",
                    Estado = "GENERADO",
                    FechaEmision = contexto.Documento != null && contexto.Documento.FechaEmisionDocumento != default(DateTime) ? (DateTime?)contexto.Documento.FechaEmisionDocumento : DateTime.Now,
                    FechaVencimiento = fechaVencimiento,
                    EmitidoPor = (nombreDirectorCertificacion ?? string.Empty).Trim(),
                    AprobadoPor = (nombreDirectorGeneral ?? string.Empty).Trim(),
                    CreatedAt = DateTime.Now,
                    CreatedBy = usuarioId,
                    UpdatedAt = DateTime.Now,
                    UpdatedBy = usuarioId
                };
                certificado.CodigoCertificado = _certificadoDao.Crear(certificado);
                camposActualizados++;
            }
            else if (certificado.FechaVencimiento != fechaVencimiento
                || !string.Equals(certificado.AprobadoPor ?? string.Empty, nombreDirectorGeneral ?? string.Empty, StringComparison.Ordinal)
                || !string.Equals(certificado.EmitidoPor ?? string.Empty, nombreDirectorCertificacion ?? string.Empty, StringComparison.Ordinal))
            {
                certificado.FechaVencimiento = fechaVencimiento;
                certificado.AprobadoPor = (nombreDirectorGeneral ?? string.Empty).Trim();
                certificado.EmitidoPor = (nombreDirectorCertificacion ?? string.Empty).Trim();
                certificado.FechaEmision = certificado.FechaEmision ?? DateTime.Now;
                certificado.UpdatedAt = DateTime.Now;
                certificado.UpdatedBy = usuarioId;
                _certificadoDao.Actualizar(certificado);
                camposActualizados++;
            }

            var contextoActualizado = CargarContexto(solicitudId);
            Trace.TraceInformation("[FIRMA_AOCR][VALIDAR_IN] SolicitudId=" + solicitudId + ";");
            var validacion = new FirmaAocrValidationService().ValidarDatosObligatorios(contextoActualizado);
            Trace.TraceInformation(
                "[FIRMA_AOCR_V2][GUARDAR_DATOS_OK] SolicitudId=" + solicitudId +
                "; CamposActualizados=" + camposActualizados);

            return new FirmaAocrOperacionResultado
            {
                Ok = validacion.Ok,
                Code = validacion.Ok ? 200 : 400,
                Message = validacion.Ok ? "Datos AOCR guardados correctamente." : "El AOCR tiene campos obligatorios incompletos.",
                SolicitudId = solicitudId,
                EstadoAocr = validacion.Ok ? (contextoActualizado != null && contextoActualizado.PdfExiste ? "AOCR_PDF_GENERADO" : "AOCR_PENDIENTE_GENERAR_PDF") : "AOCR_DATOS_INCOMPLETOS",
                CamposFaltantes = validacion.CamposFaltantes,
                PuedeGenerarPdf = validacion.PuedeGenerarPdf,
                PuedeFirmar = validacion.PuedeFirmar,
                CamposActualizados = camposActualizados
            };
        }

        public void SincronizarCertificadoPdfOficial(FirmaAocrContexto contexto, string rutaRelativa, int usuarioId, string usuarioNombre)
        {
            if (contexto == null || contexto.Solicitud == null)
            {
                return;
            }

            var certificado = contexto.Certificado ?? _certificadoDao.ObtenerPorSolicitud(contexto.Solicitud.CodigoSolicitud);
            if (certificado == null || certificado.CodigoCertificado <= 0)
            {
                certificado = new Certificado
                {
                    CodigoSolicitud = contexto.Solicitud.CodigoSolicitud,
                    NumeroCertificado = contexto.Documento != null ? contexto.Documento.NumeroAocr : null,
                    Tipo = "AOCR",
                    Estado = "GENERADO",
                    FechaEmision = DateTime.Now,
                    FechaVencimiento = contexto.Documento != null ? contexto.Documento.FechaVencimiento : null,
                    RutaDocumento = rutaRelativa,
                    EmitidoPor = usuarioNombre,
                    CreatedAt = DateTime.Now,
                    CreatedBy = usuarioId,
                    UpdatedAt = DateTime.Now,
                    UpdatedBy = usuarioId
                };
                certificado.CodigoCertificado = _certificadoDao.Crear(certificado);
                contexto.Certificado = certificado;
                return;
            }

            certificado.NumeroCertificado = PrimerValorNoVacio(certificado.NumeroCertificado, contexto.Documento != null ? contexto.Documento.NumeroAocr : null);
            certificado.Estado = "GENERADO";
            certificado.FechaEmision = certificado.FechaEmision ?? DateTime.Now;
            certificado.FechaVencimiento = contexto.Documento != null ? contexto.Documento.FechaVencimiento : certificado.FechaVencimiento;
            certificado.RutaDocumento = rutaRelativa;
            certificado.EmitidoPor = PrimerValorNoVacio(certificado.EmitidoPor, usuarioNombre);
            certificado.UpdatedAt = DateTime.Now;
            certificado.UpdatedBy = usuarioId;
            _certificadoDao.Actualizar(certificado);
            contexto.Certificado = certificado;
        }

        public static bool PuedePrepararDocumentos(FirmaAocrContexto contexto)
        {
            if (contexto?.Solicitud == null || contexto.Inspeccion == null) return false;
            string motivo;
            return new AocrFlujoValidacionService().PuedePrepararDocumentosFinales(contexto.Solicitud.CodigoSolicitud, out motivo);
        }

        public static bool InformesAprobados(FirmaAocrContexto contexto)
        {
            string motivo;
            return InformesAprobados(contexto, out motivo);
        }

        public static bool InformesAprobados(FirmaAocrContexto contexto, out string motivo)
        {
            motivo = "El expediente requiere un informe técnico aprobado por DCAV.";
            if (contexto?.Solicitud == null || contexto.Inspeccion == null) return false;
            return new AocrFlujoValidacionService().PuedePrepararDocumentosFinales(contexto.Solicitud.CodigoSolicitud, out motivo, true);
        }

        public static bool InformeAprobadoDireccion(InspeccionInformeTecnico informe)
        {
            if (informe == null)
            {
                return false;
            }

            var estado = InformeTecnicoEstadosInstitucionales.NormalizarToken(informe.EstadoInforme);
            switch (estado)
            {
                case "APROBADO_DIRECCION":
                case "APROBADO_DIRDAC":
                case "INFORME_APROBADO_DIRECCION":
                case "INFORME_TECNICO_APROBADO":
                case "INFORME_TECNICO_APROBADO_DIRECCION":
                case "INFORME_TECNICO_APROBADO_DIRDAC":
                case AocrEstadosProceso.InformeTecnicoAprobadoDcav:
                    return true;
                default:
                    return false;
            }
        }

        public static string PrimerValorNoVacio(params string[] valores)
        {
            foreach (var valor in valores)
            {
                if (!string.IsNullOrWhiteSpace(valor))
                {
                    return valor.Trim();
                }
            }

            return null;
        }

        private static string ConstruirMotivoBloqueo(bool autorizado, bool pdfExiste, bool firmado, bool completo, bool informeAprobado)
        {
            if (!autorizado)
            {
                return "Solo Direccion, DireccionJefaturaTecnica, DIRDAC o JefaturaTecnica pueden firmar el AOCR.";
            }

            if (firmado)
            {
                return "El AOCR ya fue firmado oficialmente.";
            }

            if (!informeAprobado)
            {
                return "El informe tecnico no esta aprobado por Direccion.";
            }

            if (!completo)
            {
                return "El AOCR tiene campos obligatorios incompletos.";
            }

            if (!pdfExiste)
            {
                return "Primero genere el PDF oficial AOCR.";
            }

            return null;
        }

        public static void AplicarDatosDocumentales(AocrDocumentoPdfViewModel documento,DatosDocumentalesAocr datos,List<SolicitudEstacionInspeccion> estacionesDatos)
        {
            foreach(var estacionDatos in estacionesDatos)
                if(!datos.Estaciones.Any(e=>e.EstacionId==estacionDatos.Id)) datos.Estaciones.Add(new OperacionEstacionDocumentalAocr{EstacionId=estacionDatos.Id,EstacionCodigo=estacionDatos.EstacionCodigo});
            DatosDocumentalesAocrReglas.Validar(datos,estacionesDatos,false);
            documento.Solicitud.Estaciones=estacionesDatos;
            documento.DatosDocumentales=datos;
            documento.EstadoOtorgante=datos.PaisBandera;
            documento.EstadoExplotador=PrimerValorNoVacio(datos.PaisBandera, documento.Solicitud.Pais);
            documento.NombreExplotador=PrimerValorNoVacio(datos.Explotador.Nombre,documento.NombreExplotador);
            documento.DireccionExplotador=datos.Explotador.Direccion;documento.TelefonoExplotador=datos.Explotador.Telefono;documento.CorreoExplotador=datos.Explotador.Correo;
            documento.PuntoContactoEcuador=datos.RepresentanteLegalEcuador.Nombre;documento.ContactoDireccion=datos.RepresentanteLegalEcuador.Direccion;documento.ContactoTelefono=datos.RepresentanteLegalEcuador.Telefono;documento.ContactoCorreo=datos.RepresentanteLegalEcuador.Correo;
            documento.PuntosContactoOperacionales=datos.GerenteOperaciones.Nombre;
            documento.RepresentanteTecnico=datos.RepresentanteTecnico.Nombre;
            documento.AeronavesCondiciones=ConstruirFilasAeronavesCondiciones(documento.Aeronaves);
            foreach(var fila in documento.AeronavesCondiciones) {
                fila.Uio=datos.Estaciones.FirstOrDefault(e=>e.EstacionCodigo=="UIO")?.Codigo;
                fila.Gye=datos.Estaciones.FirstOrDefault(e=>e.EstacionCodigo=="GYE")?.Codigo;
                fila.Mec=datos.Estaciones.FirstOrDefault(e=>e.EstacionCodigo=="MEC")?.Codigo;
                fila.Ltx=datos.Estaciones.FirstOrDefault(e=>e.EstacionCodigo=="LTX")?.Codigo;
            }

        }

        private static AocrDocumentoPdfViewModel ConstruirDocumentoPdfModel(SolicitudAOCR solicitud, Inspeccion inspeccion, InspeccionInformeTecnico informe, Certificado certificado, List<AeronaveSolicitud> aeronaves)
        {
            var operador = solicitud != null ? PrimerValorNoVacio(solicitud.RazonSocial, solicitud.NombreOperador, solicitud.NombreComercial) : null;
            var condicionBase = solicitud != null
                ? string.Join(" / ", new[] { solicitud.TipoOperacion, solicitud.AeropuertosEcuador, solicitud.AeropuertosEcuadorOtros }.Where(x => !string.IsNullOrWhiteSpace(x)))
                : null;

            return new AocrDocumentoPdfViewModel
            {
                Solicitud = solicitud,
                Inspeccion = inspeccion,
                Informe = informe,
                Certificado = certificado,
                Aeronaves = aeronaves ?? new List<AeronaveSolicitud>(),
                NumeroAocr = PrimerValorNoVacio(certificado != null ? certificado.NumeroCertificado : null, solicitud != null ? solicitud.NumeroSolicitud : null, solicitud != null ? "AOCR-" + solicitud.CodigoSolicitud : null),
                FirmanteFinal = certificado != null ? certificado.AprobadoPor : null,
                NombreDirectorGeneral = certificado != null ? certificado.AprobadoPor : null,
                NombreDirectorCertificacion = certificado != null ? certificado.EmitidoPor : null,
                CargoFirmante = solicitud != null && !string.IsNullOrWhiteSpace(solicitud.CargoDirector) ? solicitud.CargoDirector : "Direccion General de Aviacion Civil",
                FechaEmisionDocumento = certificado != null && certificado.FechaEmision.HasValue ? certificado.FechaEmision.Value : DateTime.Now,
                FechaExpedicion = certificado != null ? certificado.FechaEmision : null,
                FechaVencimiento = certificado != null ? certificado.FechaVencimiento : (solicitud != null ? solicitud.FechaFinOperacion : null),
                AocOriginalNumero = solicitud != null ? solicitud.NumeroAOC : null,
                EstadoOtorgante = "Estado del Operador",
                NombreExplotador = operador,
                EstadoExplotador = solicitud != null ? solicitud.Pais : null,
                RazonSocial = solicitud != null ? solicitud.RazonSocial : null,
                DireccionExplotador = solicitud != null ? solicitud.Direccion : null,
                TelefonoExplotador = solicitud != null ? solicitud.Telefono : null,
                CorreoExplotador = solicitud != null ? solicitud.Email : null,
                PuntoContactoEcuador = solicitud != null ? solicitud.RepresentanteLegal : null,
                ContactoDireccion = solicitud != null ? solicitud.Direccion : null,
                ContactoTelefono = solicitud != null ? solicitud.Telefono : null,
                ContactoCorreo = solicitud != null ? PrimerValorNoVacio(solicitud.CorreoRepresentanteTecnico, solicitud.Email) : null,
                PuntosContactoOperacionales = ConstruirPuntosContactoOperacionales(solicitud),
                BaseLegalReferencia = solicitud != null ? PrimerValorNoVacio(solicitud.AprobacionesEspecialesOtros, solicitud.AprobacionesEspeciales, solicitud.DescripcionOperacion) : null,
                ObservacionesReconocimiento = certificado != null ? certificado.Observaciones : (informe != null ? PrimerValorNoVacio(informe.Conclusiones, informe.Observaciones) : null),
                RepresentanteTecnico = solicitud != null ? PrimerValorNoVacio(solicitud.TecnicoResponsableNombre, solicitud.RepresentanteLegal) : null,
                CondicionBaseOperacion = condicionBase,
                RestriccionesCondiciones = certificado != null ? certificado.Observaciones : (informe != null ? informe.Recomendaciones : null),
                ElaboradoPor = certificado != null ? certificado.EmitidoPor : null,
                RevisadoPor = informe != null ? informe.UsuarioFirma2 : null,
                AeronavesCondiciones = ConstruirFilasAeronavesCondiciones(aeronaves)
            };
        }

        private static string ConstruirPuntosContactoOperacionales(SolicitudAOCR solicitud)
        {
            if (solicitud == null)
            {
                return null;
            }

            return string.Join(" / ", new[]
            {
                solicitud.DescripcionOperacion,
                solicitud.ResumenOperacionesEae,
                solicitud.Telefono,
                solicitud.Email
            }.Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        public static List<AocrCondicionAeronaveFilaViewModel> ConstruirFilasAeronavesCondiciones(IEnumerable<AeronaveSolicitud> aeronaves)
        {
            return TiposAeronaveCondicionesHelper.ObtenerTipos(
                    (aeronaves ?? Enumerable.Empty<AeronaveSolicitud>()).Where(a => a != null).Select(a => a.Modelo))
                .Select(tipo => new AocrCondicionAeronaveFilaViewModel { ModeloTipo = tipo })
                .ToList();
        }

        private static List<string> ObtenerCamposObligatoriosFaltantesAocrOficial(AocrDocumentoPdfViewModel model, bool exigirEquiposPorEstacion)
        {
            var faltantes = new List<string>();
            if (model == null)
            {
                faltantes.Add("contexto del documento AOCR");
                return faltantes;
            }

            AgregarCampoFaltante(faltantes, model.NumeroAocr, "AOCR #");
            AgregarCampoFaltante(faltantes, model.AocOriginalNumero, "AOC base");
            AgregarCampoFaltante(faltantes, model.EstadoOtorgante, "Estado otorgante");
            AgregarCampoFaltante(faltantes, model.NombreExplotador, "Nombre del explotador");
            AgregarCampoFaltante(faltantes, model.EstadoExplotador, "Estado del explotador");
            AgregarCampoFaltante(faltantes, model.PuntoContactoEcuador, "Punto de contacto Ecuador");
            AgregarCampoFaltante(faltantes, model.PuntosContactoOperacionales, "Puntos de contacto operacionales");
            AgregarCampoFaltante(faltantes, model.RepresentanteTecnico, "Representante tecnico");
            AgregarCampoFaltante(faltantes, model.CondicionBaseOperacion, "Aeropuertos autorizados / condicion base");
            AgregarCampoFaltante(faltantes, model.NombreDirectorGeneral, "Nombre del Director General de Aviacion Civil");
            AgregarCampoFaltante(faltantes, model.NombreDirectorCertificacion, "Nombre del Director de Certificacion Aeronautica y Vigilancia Continua");

            if (model.FechaEmisionDocumento == default(DateTime))
            {
                faltantes.Add("Fecha de emision");
            }

            if (!model.FechaVencimiento.HasValue)
            {
                faltantes.Add("Fecha de vencimiento");
            }

            if (model.AeronavesCondiciones == null || !model.AeronavesCondiciones.Any(fila => fila != null && !string.IsNullOrWhiteSpace(fila.ModeloTipo)))
            {
                faltantes.Add("Tabla de aeronaves autorizadas");
            }

            if (model.Solicitud != null)
                faltantes.AddRange(DatosDocumentalesAocrReglas.Validar(model.DatosDocumentales, model.Solicitud.Estaciones,
                    true, model.AeronavesCondiciones.Select(a => a.ModeloTipo), exigirEquiposPorEstacion));
            return faltantes.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static void AgregarCampoFaltante(List<string> faltantes, string valor, string nombreCampo)
        {
            if (string.IsNullOrWhiteSpace(valor))
            {
                faltantes.Add(nombreCampo);
            }
        }
    }

    public sealed class FirmaAocrPdfService
    {
        public byte[] GenerarPdfOficial(ControllerContext controllerContext, AocrDocumentoPdfViewModel model)
        {
            return GenerarPdfReconocimiento(controllerContext, model);
        }

        public byte[] GenerarPdfReconocimiento(ControllerContext controllerContext, AocrDocumentoPdfViewModel model)
        {
            var pdf = new ViewAsPdf("~/Views/CoordinacionJefatura/AocrReconocimientoPdf.cshtml", (object)model)
            {
                PageSize = Rotativa.Options.Size.A4,
                PageOrientation = Rotativa.Options.Orientation.Portrait,
                PageMargins = new Rotativa.Options.Margins(0, 0, 0, 0),
                CustomSwitches = PdfBrandingHelper.StandardRotativaSwitchesInlineBranding
            };

            return pdf.BuildFile(controllerContext);
        }

        public byte[] GenerarPdfCondiciones(ControllerContext controllerContext, AocrDocumentoPdfViewModel model)
        {
            var pdf = new ViewAsPdf("~/Views/CoordinacionJefatura/AocrCondicionesLimitacionesPdf.cshtml", (object)model)
            {
                PageSize = Rotativa.Options.Size.A4,
                PageOrientation = Rotativa.Options.Orientation.Portrait,
                PageMargins = new Rotativa.Options.Margins(0, 0, 0, 0),
                CustomSwitches = PdfBrandingHelper.StandardRotativaSwitchesInlineBranding
            };

            return pdf.BuildFile(controllerContext);
        }
    }

    public sealed class FirmaAocrDigitalService
    {
        private readonly FirmaDigitalService _firmaDigitalService = new FirmaDigitalService();

        public InformacionCertificadoDigital LeerCertificado(byte[] certificadoBytes, string password)
        {
            return _firmaDigitalService.LeerCertificado(certificadoBytes, password);
        }

        public ResultadoFirmaDigital Firmar(byte[] pdfBytes, byte[] certificadoBytes, string password, string nombreFirmante, string contenidoQr)
        {
            return _firmaDigitalService.FirmarPdf(
                pdfBytes,
                certificadoBytes,
                password,
                nombreFirmante,
                "Firma institucional AOCR",
                "Sistema AOCR DGAC",
                "AOCR_FIRMANTE",
                contenidoQr,
                ObtenerPosicionInstitucionalFija());
        }

        public PosicionFirmaVisualPdf ObtenerPosicionInstitucionalFija()
        {
            return new PosicionFirmaVisualPdf
            {
                NumeroPagina = 1,
                PosicionXRatio = 0.0f,
                PosicionYRatio = 0.0f,
                AnchoRatio = 1.0f,
                AltoRatio = 1.0f
            };
        }
    }

    public sealed class FirmaAocrStorageService
    {
        private readonly HttpServerUtilityBase _server;

        public FirmaAocrStorageService(HttpServerUtilityBase server)
        {
            _server = server;
        }

        public string GuardarPdfOficial(int solicitudId, byte[] contenido)
        {
            return Guardar("Oficiales", solicitudId, "aocr_oficial", contenido);
        }

        public string GuardarPdfDocumento(int solicitudId, string tipoDocumento, byte[] contenido)
        {
            var tipo = FirmaAocrWorkflowService.NormalizarTipoDocumento(tipoDocumento);
            if (string.Equals(tipo, "CONDICIONES_LIMITACIONES", StringComparison.OrdinalIgnoreCase))
            {
                return Guardar("Condiciones", solicitudId, "aocr_condiciones", contenido);
            }

            return Guardar("Oficiales", solicitudId, "aocr_reconocimiento", contenido);
        }

        public string GuardarPdfFirmado(int solicitudId, byte[] contenido)
        {
            return Guardar("Firmados", solicitudId, "aocr_firmado", contenido);
        }

        public string GuardarPdfFirmado(int solicitudId, string tipoDocumento, byte[] contenido)
        {
            var tipo = FirmaAocrWorkflowService.NormalizarTipoDocumento(tipoDocumento);
            if (string.Equals(tipo, "CONDICIONES_LIMITACIONES", StringComparison.OrdinalIgnoreCase))
            {
                return Guardar("Firmados/Condiciones", solicitudId, "aocr_condiciones_firmado", contenido);
            }

            return Guardar("Firmados/Reconocimiento", solicitudId, "aocr_reconocimiento_firmado", contenido);
        }

        public string ResolverRutaFisica(string ruta)
        {
            if (string.IsNullOrWhiteSpace(ruta))
            {
                return null;
            }

            return FileStorageHelper.ResolvePhysicalPath(ruta);
        }

        public bool Existe(string ruta)
        {
            var fisica = ResolverRutaFisica(ruta);
            return !string.IsNullOrWhiteSpace(fisica) && File.Exists(fisica);
        }

        private string Guardar(string tipoCarpeta, int solicitudId, string prefijo, byte[] contenido)
        {
            var carpetaRelativa = "~/App_Data/Uploads/AOCR/" + tipoCarpeta + "/" + solicitudId;
            var carpetaAbsoluta = FileStorageHelper.GetPhysicalBasePath(carpetaRelativa);
            if (!Directory.Exists(carpetaAbsoluta))
            {
                Directory.CreateDirectory(carpetaAbsoluta);
            }

            var nombre = prefijo + "_" + DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + solicitudId + ".pdf";
            var rutaAbsoluta = Path.Combine(carpetaAbsoluta, nombre);
            File.WriteAllBytes(rutaAbsoluta, contenido ?? new byte[0]);
            return carpetaRelativa + "/" + nombre;
        }
    }

    public sealed class FirmaAocrFinalizacionService
    {
        private readonly AocrFinalizacionService _finalizacionService = new AocrFinalizacionService();

        public AocrFinalizacionResultado LiberarDocumentoFinal(int solicitudId, int usuarioId, Func<string, bool> rutaExiste)
        {
            var resultado = _finalizacionService.IntentarFinalizarEmision(solicitudId, usuarioId, rutaExiste);
            Trace.TraceInformation("[FIRMA_AOCR_NUEVA][FINAL_OK] SolicitudId=" + solicitudId + "; EstadoNuevo=" + (resultado != null ? resultado.EstadoNuevo : string.Empty) + "; DocumentoFinalDisponible=" + (resultado != null && resultado.Finalizado));
            Trace.TraceInformation("[FIRMA_AOCR_V2][FINAL_OK] SolicitudId=" + solicitudId + "; EstadoSolicitudNuevo=" + (resultado != null ? resultado.EstadoNuevo : string.Empty) + "; DocumentoFinalDisponible=" + (resultado != null && resultado.Finalizado));
            return resultado;
        }
    }

    public sealed class FirmaAocrHistorialService
    {
        private readonly HistorialEstadoDAO _historialDao = new HistorialEstadoDAO();

        public void Registrar(int solicitudId, string estadoAnterior, string estadoNuevo, int usuarioId, string observacion)
        {
            try
            {
                _historialDao.RegistrarCambio(solicitudId, estadoAnterior, estadoNuevo, usuarioId, observacion);
                Trace.TraceInformation("[FIRMA_AOCR_NUEVA][HISTORIAL_OK] SolicitudId=" + solicitudId + "; EstadoAnterior=" + (estadoAnterior ?? string.Empty) + "; EstadoNuevo=" + (estadoNuevo ?? string.Empty));
            }
            catch (Exception ex)
            {
                Trace.TraceError("[FIRMA_AOCR_NUEVA][ERROR] Historial SolicitudId=" + solicitudId + "; Motivo=" + ex.Message + "; Exception=" + ex);
            }
        }
    }

    public sealed class FirmaAocrNotificationService
    {
        public void NotificarLiberacion(int solicitudId, string rutaFirmada)
        {
            Trace.TraceInformation("[FIRMA_AOCR_NUEVA][NOTIFICACION_OK] SolicitudId=" + solicitudId + "; RutaFirmada=" + (rutaFirmada ?? string.Empty));
        }
    }
}
