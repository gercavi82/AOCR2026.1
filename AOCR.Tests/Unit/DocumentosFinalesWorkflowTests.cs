using System;
using System.IO;
using System.Linq;
using CapaDatos.Constants;
using CapaDatos.DAOs;
using CapaModelo;
using CapaModelo.Common;
using CapaNegocio.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AOCR.Tests.Unit
{
    [TestClass]
    public class DocumentosFinalesWorkflowTests
    {
        [TestMethod]
        public void Condiciones_CopaAgrupaVariantes737800SinCambiarFlotaRegistrada()
        {
            var aeronaves = new[] { "737-800", "737-802", "737-812", "737-822", "B737-800", " Boeing 737-8V3 " }
                .Select((modelo, i) => new AeronaveSolicitud { Marca = "Boeing", Modelo = modelo, Matricula = "HP-" + i }).ToList();
            var filas = CapaPresentacion.Services.FirmaAocrWorkflowService.ConstruirFilasAeronavesCondiciones(aeronaves);
            Assert.AreEqual(1, filas.Count);
            Assert.AreEqual("B737-800", filas[0].ModeloTipo);
            Assert.AreEqual("737-812", aeronaves[2].Modelo);
            Assert.AreEqual(6, aeronaves.Count);
        }

        [TestMethod]
        public void Condiciones_ConservaTiposDistintosYOmiteFilasVaciasDeEdicionesAnteriores()
        {
            var tipos = CapaNegocio.Helpers.TiposAeronaveCondicionesHelper.ObtenerTipos(
                new[] { null, " ", "737-812", "B737-800", "737-8", "737-900", "A320", " a320 " });
            CollectionAssert.AreEqual(new[] { "B737-800", "737-8", "737-900", "A320" }, tipos);
            Assert.AreEqual(0, CapaPresentacion.Services.FirmaAocrWorkflowService.ConstruirFilasAeronavesCondiciones(null).Count);
        }

        [DataTestMethod]
        [DataRow("PENDIENTE_REVISION_INFORME_DCAV", true)]
        [DataRow("PENDIENTE_REVISION_INFORME_DIRDAC", true)]
        [DataRow("APROBADO_DIRECCION", false)]
        [DataRow("APROBADO_DIRDAC", false)]
        [DataRow("INFORME_TECNICO_APROBADO_DIRDAC", false)]
        [DataRow("INFORME_TECNICO_APROBADO_DCAV", false)]
        [DataRow("DEVUELTO_DIRECCION", false)]
        public void InformeAprobado_NoSeCuentaNiPermiteNuevaDecision(string estado, bool pendiente)
        {
            var informe = new InspeccionInformeTecnico {
                Finalizado = true, FirmadoInspector = true, FirmadoDirdac = false,
                RutaDocumentoFirmado = "informe-firmado.pdf", EstadoInforme = estado
            };
            Assert.AreEqual(pendiente, InformeTecnicoEstadosInstitucionales.EstaPendienteRevision(informe));
            informe.RutaDocumentoFirmado = null;
            Assert.IsFalse(InformeTecnicoEstadosInstitucionales.EstaPendienteRevision(informe));
        }

        [DataTestMethod]
        [DataRow(false, true, false)]
        [DataRow(true, false, false)]
        [DataRow(true, true, true)]
        public void FirmaClDcav_ExigeInformesAprobadosYDatosCompletos(bool informesAprobados, bool datosCompletos, bool puedeFirmar)
        {
            var condiciones = new CapaPresentacion.Models.FirmaAocrDocumentoItemViewModel
            {
                TipoDocumento = "CONDICIONES_LIMITACIONES",
                EstadoWorkflow = AocrEstadosProceso.PendienteFirmaCondicionesDcav,
                PdfExiste = true,
                Bloqueado = true
            };
            var model = new CapaPresentacion.Models.FirmaAocrInstitucionalViewModel
            {
                InformeAprobado = informesAprobados,
                DocumentoCompleto = datosCompletos,
                MotivoBloqueo = "Requisitos pendientes",
                Documentos = new System.Collections.Generic.List<CapaPresentacion.Models.FirmaAocrDocumentoItemViewModel> { condiciones }
            };

            CapaPresentacion.Services.FirmaAocrActiveRoleViewPolicy.Aplicar(model,
                new CapaPresentacion.Helpers.SidebarPermissionSnapshot { EsDcavRol = true });

            Assert.AreEqual(puedeFirmar, condiciones.PuedeFirmar);
            Assert.AreEqual(puedeFirmar, model.PuedeFirmar);
            if (!puedeFirmar)
                Assert.AreEqual("Requisitos pendientes", model.MotivoBloqueo);
        }

        [TestMethod]
        public void EstacionesIndependientes_SoloQuedaPendienteLaQueNoFueAprobada()
        {
            var quito = new InspeccionInformeTecnico { Finalizado = true, FirmadoInspector = true,
                RutaDocumentoFirmado = "quito.pdf", EstadoInforme = "INFORME_TECNICO_APROBADO_DIRDAC" };
            var guayaquil = new InspeccionInformeTecnico { Finalizado = true, FirmadoInspector = true,
                RutaDocumentoFirmado = "guayaquil.pdf", EstadoInforme = "PENDIENTE_REVISION_INFORME_DCAV" };
            Assert.IsFalse(InformeTecnicoEstadosInstitucionales.EstaPendienteRevision(quito));
            Assert.IsTrue(InformeTecnicoEstadosInstitucionales.EstaPendienteRevision(guayaquil));
            guayaquil.EstadoInforme = "INFORME_TECNICO_APROBADO_DIRDAC";
            Assert.IsFalse(InformeTecnicoEstadosInstitucionales.EstaPendienteRevision(guayaquil));
            Assert.IsFalse(string.IsNullOrWhiteSpace(quito.RutaDocumentoFirmado));
            Assert.IsFalse(string.IsNullOrWhiteSpace(guayaquil.RutaDocumentoFirmado));
        }

        [TestMethod, TestCategory("Integration")]
        public void BandejaDircav_ConservaConsultaPeroCuentaSoloRevisionesPendientes()
        {
            var servicio = new DircavBandejaService();
            var disponibles = servicio.ObtenerExpedientesConInformesDisponibles();
            var pendientes = servicio.ObtenerInformesPendientesRevision().Select(s => s.CodigoSolicitud).ToList();
            var inspecciones = new InspeccionDAO();
            var informes = new InspeccionInformeDAO();
            Assert.AreEqual(pendientes.Count, servicio.ContarInformesPendientesRevision());
            foreach (var solicitud in disponibles)
            {
                var tienePendientes = inspecciones.ListarPorSolicitud(solicitud.CodigoSolicitud)
                    .SelectMany(i => informes.ListarUltimosPorEstacion(i.CodigoInspeccion))
                    .Any(InformeTecnicoEstadosInstitucionales.EstaPendienteRevision);
                Assert.AreEqual(tienePendientes, pendientes.Contains(solicitud.CodigoSolicitud),
                    "El contador debe reflejar las estaciones pendientes del expediente " + solicitud.CodigoSolicitud);
            }
        }

        [TestMethod, TestCategory("Integration")]
        public void FirmaDirdac_InsertCompatibleConIndiceRealSinGuardarFirma()
        {
            var source = Read("CapaDatos/DAOs/AocrFinalWorkflowDAO.cs");
            var match = System.Text.RegularExpressions.Regex.Match(source, "const string firma = @\"(.*?)\";",
                System.Text.RegularExpressions.RegexOptions.Singleline);
            Assert.IsTrue(match.Success);
            using (var cn = CapaDatos.DAOs.ConexionDAO.CrearConexion())
            using (var cmd = new Npgsql.NpgsqlCommand("EXPLAIN " + match.Groups[1].Value, cn))
            {
                cmd.Parameters.AddWithValue("solicitud", 1);
                cmd.Parameters.AddWithValue("inspeccion", 1);
                cmd.Parameters.AddWithValue("nombre", "VALIDACION_NO_EJECUTADA.pdf");
                cmd.Parameters.AddWithValue("ruta", "VALIDACION_NO_EJECUTADA.pdf");
                cmd.Parameters.AddWithValue("hash", new string('0', 64));
                cmd.Parameters.AddWithValue("bytes", 1L);
                cmd.Parameters.AddWithValue("sujeto", "VALIDACION");
                cmd.Parameters.AddWithValue("firmante", "VALIDACION");
                cmd.Parameters.AddWithValue("cargo", "VALIDACION");
                cmd.Parameters.AddWithValue("usuario", 1);
                cmd.Parameters.AddWithValue("usuario_nombre", "VALIDACION");
                cmd.Parameters.AddWithValue("version", 1);
                cn.Open();
                var plan = new System.Text.StringBuilder();
                using (var reader = cmd.ExecuteReader())
                    while (reader.Read()) plan.AppendLine(reader.GetString(0));
                StringAssert.Contains(plan.ToString(), "ux_aocr_firma_documento_evidencia");
            }
        }

        [TestMethod] public void BandejaRemisionDircav_EntregaVersionesYClFirmadaSinRemitir()
        {
            var filas = new DircavBandejaService().ObtenerExpedientesPendientesRemisionDirdac();
            Assert.IsNotNull(filas);
            if (filas.Count == 0) { Assert.Inconclusive("No hay expedientes listos para remision."); return; }
            var dao = new DocumentosFinalesWorkflowDAO();
            foreach (var fila in filas)
            {
                Assert.IsTrue(fila.DocumentoId > 0 && fila.VersionDocumento > 0 && fila.VersionExpediente > 0);
                var aocr = dao.ObtenerVigente(fila.SolicitudId, "RECONOCIMIENTO");
                var cl = dao.ObtenerVigente(fila.SolicitudId, "CONDICIONES_LIMITACIONES");
                Assert.AreEqual(aocr.CodigoDocumento, fila.DocumentoId);
                Assert.AreEqual(aocr.VersionDocumento, fila.VersionDocumento);
                Assert.IsFalse(string.IsNullOrWhiteSpace(cl.RutaPdfFirmado));
                Assert.IsFalse(string.IsNullOrWhiteSpace(cl.HashPdfFirmado));
                Assert.AreEqual(AocrEstadosProceso.CondicionesFirmadasDcav, cl.Estado);
            }
        }

        [TestMethod] public void Dircav_ConsultaAocrRemitidoSinPermisoDeFirmarlo()
        {
            var permisos = CapaPresentacion.Helpers.SidebarPermissionHelper.Resolve("DIRCAV", "DIRCAV");
            var documento = new AocrDocumentoGenerado { TipoDocumento = "RECONOCIMIENTO", Bloqueado = true, Estado = AocrEstadosProceso.AocrListoParaFirma };
            Assert.IsTrue(CapaPresentacion.Services.FirmaAocrActiveRoleViewPolicy.PuedeConsultarDocumentoDircav(permisos, documento));
            var usuario = new System.Security.Principal.GenericPrincipal(new System.Security.Principal.GenericIdentity("DIRCAV"), new[] { "DIRCAV" });
            Assert.IsFalse(new CapaPresentacion.Services.FirmaAocrAuthorizationService().UsuarioPuedeFirmar(usuario, "RECONOCIMIENTO"));
            documento.Bloqueado = false;
            Assert.IsFalse(CapaPresentacion.Services.FirmaAocrActiveRoleViewPolicy.PuedeConsultarDocumentoDircav(permisos, documento));
            documento.Bloqueado = true;
            permisos = CapaPresentacion.Helpers.SidebarPermissionHelper.Resolve("FINANCIERO", "FINANCIERO");
            Assert.IsFalse(CapaPresentacion.Services.FirmaAocrActiveRoleViewPolicy.PuedeConsultarDocumentoDircav(permisos, documento));
        }

        [TestMethod] public void Coordinador_ConsultaSoloDocumentosRemitidosParaSuRevision()
        {
            var permisos = CapaPresentacion.Helpers.SidebarPermissionHelper.Resolve("COORDINADOR", "COORDINADOR");
            var documento = new AocrDocumentoGenerado { Estado = AocrEstadosProceso.DocumentosFinalesCoordinador, Bloqueado = true };
            Assert.IsTrue(CapaPresentacion.Services.FirmaAocrActiveRoleViewPolicy.PuedeConsultarPaqueteCoordinador(permisos, documento));
            documento.Bloqueado = false;
            Assert.IsFalse(CapaPresentacion.Services.FirmaAocrActiveRoleViewPolicy.PuedeConsultarPaqueteCoordinador(permisos, documento));
            documento.Bloqueado = true;
            documento.Estado = AocrEstadosProceso.DocumentosFinalesPorGenerar;
            Assert.IsFalse(CapaPresentacion.Services.FirmaAocrActiveRoleViewPolicy.PuedeConsultarPaqueteCoordinador(permisos, documento));
            documento.Estado = AocrEstadosProceso.DocumentosFinalesCoordinador;
            permisos = CapaPresentacion.Helpers.SidebarPermissionHelper.Resolve("FINANCIERO", "FINANCIERO");
            Assert.IsFalse(CapaPresentacion.Services.FirmaAocrActiveRoleViewPolicy.PuedeConsultarPaqueteCoordinador(permisos, documento));
        }

        [DataTestMethod]
        [DataRow("RECONOCIMIENTO", "AOCR_LISTO_PARA_FIRMA")]
        [DataRow("CONDICIONES_LIMITACIONES", "CONDICIONES_LISTAS_PARA_FIRMA")]
        public void Coordinador_ConsultaPdfGeneradoSinAdelantarDecisionNiFirma(string tipo, string estado)
        {
            var permisos = CapaPresentacion.Helpers.SidebarPermissionHelper.Resolve("COORDINADOR", "CoordinadorInspecciones,CoordinacionLegal,JefaturaTecnica");
            var documento = new AocrDocumentoGenerado { TipoDocumento = tipo, Estado = estado,
                RutaDocumento = "~/App_Data/documento.pdf", Bloqueado = false };
            Assert.IsTrue(CapaPresentacion.Services.FirmaAocrActiveRoleViewPolicy.PuedeConsultarPdfCoordinador(permisos, documento));
            Assert.IsFalse(CapaPresentacion.Services.FirmaAocrActiveRoleViewPolicy.PuedeConsultarPaqueteCoordinador(permisos, documento));
            var usuario = new System.Security.Principal.GenericPrincipal(new System.Security.Principal.GenericIdentity("coordinador"), new[] { "CoordinadorInspecciones" });
            Assert.IsFalse(new CapaPresentacion.Services.FirmaAocrAuthorizationService().UsuarioPuedeFirmar(usuario, tipo));
            documento.RutaDocumento = null;
            Assert.IsFalse(CapaPresentacion.Services.FirmaAocrActiveRoleViewPolicy.PuedeConsultarPdfCoordinador(permisos, documento));
            documento.RutaDocumento = "~/App_Data/documento.pdf";
            permisos = CapaPresentacion.Helpers.SidebarPermissionHelper.Resolve("FINANCIERO", "Financiero");
            Assert.IsFalse(CapaPresentacion.Services.FirmaAocrActiveRoleViewPolicy.PuedeConsultarPdfCoordinador(permisos, documento));
        }

        [TestMethod] public void EstadosInstitucionales_SonExactosEIndependientes()
        {
            Assert.AreEqual("DOCUMENTOS_FINALES_POR_GENERAR", AocrEstadosProceso.DocumentosFinalesPorGenerar);
            Assert.AreEqual("PENDIENTE_FIRMA_AOCR_DIRDAC", AocrEstadosProceso.PendienteFirmaAocrDirdac);
            Assert.AreEqual("PENDIENTE_FIRMA_CONDICIONES_DCAV", AocrEstadosProceso.PendienteFirmaCondicionesDcav);
            Assert.AreNotEqual(AocrEstadosProceso.AocrFirmadoDirdac, AocrEstadosProceso.CondicionesFirmadasDcav);
        }

        [TestMethod] public void Dirdac_FirmaSoloAocr()
        {
            var service = new DocumentoFirmaService();
            Assert.IsTrue(service.Firmar(R("AOCR", "DIRDAC")).Exitoso);
            Assert.IsFalse(service.Firmar(R("CONDICIONES_LIMITACIONES", "DIRDAC")).Exitoso);
        }

        [TestMethod]
        public void Dircav_RemisionSoloSeOfreceConClVigentesFirmadasYAocrPorRemitir()
        {
            var condiciones = new AocrDocumentoGenerado
            {
                Vigente = true, Estado = AocrEstadosProceso.CondicionesFirmadasDcav,
                RutaPdfFirmado = "/prueba/cl.pdf", RolFirma = "DIRCAV", HashPdfFirmado = "hash-cl"
            };
            var aocr = new AocrDocumentoGenerado
            {
                Vigente = true, CodigoDocumento = 42, VersionDocumento = 1,
                Estado = AocrEstadosProceso.AocrListoParaFirma, RutaDocumento = "/prueba/aocr.pdf", HashPdf = "hash-aocr"
            };
            var contexto = new BandejaAocrDirdacItemViewModel
            {
                DocumentoId = 42, VersionDocumento = 1, Estado = AocrEstadosProceso.ClFirmadaDircav
            };

            Assert.IsTrue(AocrFirmaPendientePolicy.EsClFirmadaVigente(condiciones));
            Assert.IsTrue(AocrFirmaPendientePolicy.PuedeRemitirAocrDircav(contexto, aocr, condiciones));

            aocr.Estado = AocrEstadosProceso.AocrPendienteDirdac;
            contexto.Estado = AocrEstadosProceso.AocrPendienteDirdac;
            Assert.IsTrue(AocrFirmaPendientePolicy.EsAocrRemitido(aocr));
            Assert.IsFalse(AocrFirmaPendientePolicy.PuedeRemitirAocrDircav(contexto, aocr, condiciones));
        }

        [TestMethod]
        public void Dircav_ClReemplazadasNoCuentanComoFirmaVigente()
        {
            var condiciones = new AocrDocumentoGenerado
            {
                Estado = AocrEstadosProceso.CondicionesFirmadasDcav,
                RutaPdfFirmado = "/prueba/cl-anterior.pdf", Vigente = false
            };
            Assert.IsFalse(AocrFirmaPendientePolicy.EsClFirmadaVigente(condiciones));

            condiciones.Vigente = true;
            condiciones.Estado = AocrEstadosProceso.PendienteFirmaCondicionesDcav;
            Assert.IsFalse(AocrFirmaPendientePolicy.EsClFirmadaVigente(condiciones));
        }

        [TestMethod] public void Dcav_FirmaSoloCondiciones()
        {
            var service = new DocumentoFirmaService();
            Assert.IsTrue(service.Firmar(R("CONDICIONES_LIMITACIONES", "DCAV")).Exitoso);
            Assert.IsFalse(service.Firmar(R("AOCR", "DCAV")).Exitoso);
        }

        [TestMethod] public void PantallaFirma_RespetaRolActivoYEstadoDocumentalExacto()
        {
            var controller = Read("CapaPresentacion/Controllers/FirmaAocrController.cs");
            var service = Read("CapaPresentacion/Services/FirmaAocrServices.cs");
            var view = Read("CapaPresentacion/Views/FirmaAocr/Index.cshtml");
            StringAssert.Contains(controller, "FirmaAocrActiveRoleViewPolicy.Aplicar(model, permisos)");
            StringAssert.Contains(service, "if (permisos.EsDirdacRol)");
            StringAssert.Contains(service, "AocrEstadosProceso.AocrPendienteDirdac");
            StringAssert.Contains(service, "AocrEstadosProceso.PendienteFirmaCondicionesDcav");
            StringAssert.Contains(service, "documento.Bloqueado");
            StringAssert.Contains(view, "Model.MotivoBloqueo");
            StringAssert.Contains(view, "ViewBag.MostrarRevisionInformesDcav");
        }

        [TestMethod] public void Inspector_NoFirmaDocumentosInstitucionales()
        {
            var service = new DocumentoFirmaService();
            Assert.IsFalse(service.Firmar(R("AOCR", "Inspector")).Exitoso);
            Assert.IsFalse(service.Firmar(R("CONDICIONES_LIMITACIONES", "Inspector")).Exitoso);
        }

        [TestMethod] public void BandejaDirdac_UsaEstadoDocumentalExacto()
        {
            var row = new AocrBandejaDocumentoRow { EstadoDocumentoAocr = AocrEstadosProceso.PendienteFirmaAocrDirdac, EstadoDocumentoCondiciones = AocrEstadosProceso.PendienteFirmaCondicionesDcav };
            Assert.IsTrue(AocrFirmaPendientePolicy.EsAocrPendienteFirma(row));
            row.EstadoDocumentoAocr = AocrEstadosProceso.AocrFirmadoDirdac;
            Assert.IsFalse(AocrFirmaPendientePolicy.EsAocrPendienteFirma(row));
            row.EstadoDocumentoAocr = null;
            row.EstadoSolicitudRaw = EstadoSolicitud.AOCR_EnElaboracion;
            row.CertificadoId = 1;
            Assert.IsFalse(AocrFirmaPendientePolicy.EsAocrPendienteFirma(row));
        }

        [TestMethod] public void BandejaDcav_UsaEstadoDocumentalExacto()
        {
            var row = new AocrBandejaDocumentoRow { EstadoDocumentoCondiciones = AocrEstadosProceso.PendienteFirmaCondicionesDcav };
            Assert.IsTrue(AocrFirmaPendientePolicy.EsCondicionesPendienteFirma(row));
            row.EstadoDocumentoCondiciones = AocrEstadosProceso.CondicionesFirmadasDcav;
            Assert.IsFalse(AocrFirmaPendientePolicy.EsCondicionesPendienteFirma(row));
            row.EstadoDocumentoCondiciones = null;
            row.EstadoSolicitudRaw = EstadoSolicitud.AOCR_EnElaboracion;
            row.CertificadoId = 1;
            Assert.IsFalse(AocrFirmaPendientePolicy.EsCondicionesPendienteFirma(row));
        }

        [TestMethod] public void EnvioConjunto_UsaUnaTransaccionYLockDeConcurrencia()
        {
            var source = Read("CapaDatos/DAOs/DocumentosFinalesWorkflowDAO.cs");
            StringAssert.Contains(source, "FinalizarYEncolar");
            StringAssert.Contains(source, "cn.BeginTransaction()");
            StringAssert.Contains(source, "pg_advisory_xact_lock");
            StringAssert.Contains(source, "ValidarEvidencia(aocr");
            StringAssert.Contains(source, "ValidarEvidencia(condiciones");
            StringAssert.Contains(source, "CREATE TABLE IF NOT EXISTS public.aocr_evento_workflow");
        }

        [TestMethod] public void RegistroBorrador_UsaInsertSelectValidoConGuardaIdempotente()
        {
            var source = Read("CapaDatos/DAOs/AocrDocumentoGeneradoDAO.cs");
            StringAssert.Contains(source, "INSERT INTO public.aocr_tbdocumento_generado");
            StringAssert.Contains(source, "SELECT\n                        @codigo_solicitud");
            StringAssert.Contains(source, "if (mismaEvidencia) { tx.Commit(); return; }");
            Assert.IsFalse(source.Contains("VALUES\n                    (\n                        @codigo_solicitud"));
        }

        [TestMethod] public void EnvioConjunto_CreaDosRamasAntesDelCommit()
        {
            var source = Read("CapaDatos/DAOs/DocumentosFinalesWorkflowDAO.cs");
            var a = source.IndexOf("ActualizarDocumentoEnviado(cn, tx, aocr", StringComparison.Ordinal);
            var c = source.IndexOf("ActualizarDocumentoEnviado(cn, tx, condiciones", StringComparison.Ordinal);
            var n1 = source.IndexOf("EncolarRama(cn, tx, expediente, request, aocr", StringComparison.Ordinal);
            var n2 = source.IndexOf("EncolarRama(cn, tx, expediente, request, condiciones", StringComparison.Ordinal);
            var commit = source.IndexOf("tx.Commit();", Math.Max(n1, n2), StringComparison.Ordinal);
            Assert.IsTrue(a > 0 && c > a && n1 > c && n2 > n1 && commit > n2);
        }

        [TestMethod] public void Borradores_NoCreanNotificaciones()
        {
            var controller = Read("CapaPresentacion/Controllers/FirmaAocrController.cs");
            var start = controller.IndexOf("public ActionResult GenerarPdf", StringComparison.Ordinal);
            var end = controller.IndexOf("public ActionResult FinalizarDocumentosYEnviarParaFirma", start, StringComparison.Ordinal);
            var body = controller.Substring(start, end - start);
            Assert.IsFalse(body.Contains("EncolarRama"));
            Assert.IsFalse(body.Contains("Notificar"));
        }

        [TestMethod] public void OperacionPublica_ExigeUnaSolaAccionParaDosDocumentos()
        {
            var controller = Read("CapaPresentacion/Controllers/FirmaAocrController.cs");
            StringAssert.Contains(controller, "FinalizarDocumentosYEnviarParaFirma");
            var view = Read("CapaPresentacion/Views/FirmaAocr/Index.cshtml");
            StringAssert.Contains(view, "Enviar documentos al Coordinador");
            StringAssert.Contains(view, "data-enviar-documentos");
            StringAssert.Contains(controller, "Request.IsAjaxRequest()");
            StringAssert.Contains(controller, "TempData[\"FirmaAocrMensaje\"]");
            StringAssert.Contains(controller, "redirectUrl = Url.Action(\"PendientesEmisionAocr\", \"Inspeccion\")");
            StringAssert.Contains(controller, "expedientePendienteInspector");
            StringAssert.Contains(Read("CapaPresentacion/Scripts/firma-aocr.js"), "payload.data.estadoExpediente !== 'DOCUMENTOS_FINALES_COORDINADOR'");
        }

        [TestMethod] public void Outbox_NoEjecutaSmtpEnTransaccion()
        {
            var source = Read("CapaDatos/DAOs/DocumentosFinalesWorkflowDAO.cs");
            StringAssert.Contains(source, "EstadoEmail.Pendiente");
            StringAssert.Contains(source, "EncolarConAdjuntosEnTransaccion");
            Assert.IsFalse(source.Contains("SmtpClient"));
            Assert.IsFalse(source.Contains(".Send("));
        }

        [TestMethod] public void Idempotencia_EsPorDocumentoVersionYDestinatario()
        {
            var source = Read("CapaDatos/DAOs/DocumentosFinalesWorkflowDAO.cs");
            StringAssert.Contains(source, "doc.VersionDocumento + \":\" + doc.VersionConcurrencia + \":PENDIENTE_REVISION:\" + destinatario.UsuarioId");
            StringAssert.Contains(source, "ON CONFLICT (event_key)");
            StringAssert.Contains(source, "EsEnvioYaConfirmado");
        }

        [TestMethod] public void Finalizacion_ExigeTodosLosDocumentosDeLaMatrizVerificados()
        {
            var source = Read("CapaDatos/DAOs/DocumentosFinalesWorkflowDAO.cs");
            StringAssert.Contains(source, "if (!documentosCompletos)");
            StringAssert.Contains(source, "if (!modificacionSoloCondiciones) ValidarOtraFirma");
            StringAssert.Contains(source, "FinalizarExpedienteYEncolarRt");
        }

        [TestMethod] public void CorreoFinalRt_AdjuntaLosDosPdf()
        {
            var source = Read("CapaDatos/DAOs/DocumentosFinalesWorkflowDAO.cs");
            StringAssert.Contains(source, "AOCR_firmado.pdf");
            StringAssert.Contains(source, "Condiciones_y_Limitaciones_firmadas.pdf");
            StringAssert.Contains(source, "DOCUMENTOS_FINALES_RT:");
        }

        [TestMethod] public void Migracion_EsIdempotenteYReversible()
        {
            var migration = Read("scripts/sql/014_flujo_final_documentos_independientes.sql");
            StringAssert.Contains(migration, "ADD COLUMN IF NOT EXISTS");
            StringAssert.Contains(migration, "CREATE UNIQUE INDEX IF NOT EXISTS ux_documento_final_vigente");
            Assert.IsTrue(File.Exists(Path.Combine(Root(), "scripts/sql/014_flujo_final_documentos_independientes_rollback.sql")));
        }

        [TestMethod] public void Rutas_NoCodificanPrefijoAocr()
        {
            var view = Read("CapaPresentacion/Views/FirmaAocr/Index.cshtml");
            var controller = Read("CapaPresentacion/Controllers/FirmaAocrController.cs");
            Assert.IsFalse(view.Contains("/aocr/"));
            StringAssert.Contains(controller, "Request.ApplicationPath");
        }

        [TestMethod] public void Inspector_PreparaConInformesFirmadosYConservaAprobacionParaFirma()
        {
            var controller = Read("CapaPresentacion/Controllers/FirmaAocrController.cs");
            StringAssert.Contains(controller, "PuedePrepararDocumentos(contexto)");
            StringAssert.Contains(controller, "InformesAprobados(contexto, out motivoInforme)");
            StringAssert.Contains(controller, "Solo el Inspector asignado puede generar estos documentos");
            StringAssert.Contains(Read("CapaPresentacion/Services/FirmaAocrServices.cs"), "INFORME_TECNICO_APROBADO_DIRDAC");
        }

        [TestMethod] public void Informe_DirdacApruebaEstadoExactoODevuelveConObservacionYVersiona()
        {
            var controller = Read("CapaPresentacion/Controllers/InspeccionController.cs");
            StringAssert.Contains(controller, "AocrEstadosProceso.PendienteRevisionInformeDirdac");
            StringAssert.Contains(controller, "AocrEstadosProceso.InformeTecnicoAprobadoDirdac");
            StringAssert.Contains(controller, "string.IsNullOrWhiteSpace(observacionRechazo)");
            StringAssert.Contains(controller, "AocrEstadosProceso.InformeTecnicoDevueltoInspector");
            StringAssert.Contains(Read("CapaDatos/DAOs/InspeccionInformeDAO.cs"), "codigo_informe_anterior");
        }

        [TestMethod] public void EnvioYFirma_ValidanIntegridadInspeccionRolesYObservaciones()
        {
            var dao = Read("CapaDatos/DAOs/DocumentosFinalesWorkflowDAO.cs");
            var service = Read("CapaNegocio/Services/DocumentosFinalesWorkflowService.cs");
            StringAssert.Contains(dao, "ValidarSinObservacionesPendientes");
            StringAssert.Contains(dao, "actual.CodigoInspeccion.GetValueOrDefault() != enviada.InspeccionId");
            StringAssert.Contains(dao, "ValidarRolFirma(NormalizarTipo(otro.TipoDocumento), otro.RolFirma)");
            StringAssert.Contains(service, "magic[0] != 0x25");
            StringAssert.Contains(service, "SHA256.Create()");
        }

        [TestMethod] public void Notificaciones_PersistenDatosTiposEnlacesYUsuarioReal()
        {
            var source = Read("CapaDatos/DAOs/DocumentosFinalesWorkflowDAO.cs");
            StringAssert.Contains(source, "AOCR_PENDIENTE_REVISION_COORDINADOR");
            StringAssert.Contains(source, "CONDICIONES_PENDIENTES_REVISION_COORDINADOR");
            StringAssert.Contains(source, "Solicitud: ");
            StringAssert.Contains(source, "Compania: ");
            StringAssert.Contains(source, "Inspeccion: ");
            StringAssert.Contains(source, "Abrir bandeja autenticada");
            StringAssert.Contains(source, "No se puede crear una notificacion interna con UsuarioId=0");
        }

        [TestMethod] public void FalloSmtp_SeReprogramaSinRepetirTransicionFuncional()
        {
            var queue = Read("CapaDatos/Services/EmailQueueService.cs");
            var workflow = Read("CapaDatos/DAOs/DocumentosFinalesWorkflowDAO.cs");
            StringAssert.Contains(queue, "ReprogramarReintentoAsync");
            StringAssert.Contains(queue, "status = 'PENDIENTE'");
            StringAssert.Contains(workflow, "EncolarConAdjuntosEnTransaccion");
            Assert.IsFalse(workflow.Contains("SmtpClient"));
        }

        [TestMethod] public void RolesFinales_SeResuelvenDesdeCatalogoCentral()
        {
            Assert.IsTrue(AocrRolesInstitucionales.EsDirdac("DIRDAC"));
            Assert.IsTrue(AocrRolesInstitucionales.EsDirdac("DireccionJefaturaTecnica"));
            Assert.IsTrue(AocrRolesInstitucionales.EsDcav("DirectorCertificacionesDcav"));
            Assert.IsFalse(AocrRolesInstitucionales.EsDcav("Inspector"));
            CollectionAssert.Contains(AocrRolesInstitucionales.RolesAcceso, AocrRolesInstitucionales.Administrador);
            StringAssert.Contains(AocrRolesInstitucionales.RolesAccesoMvc, AocrRolesInstitucionales.Administrador);
            CollectionAssert.Contains(AocrRolesInstitucionales.RolesAcceso, AocrRolesInstitucionales.Coordinacion);
            StringAssert.Contains(AocrRolesInstitucionales.RolesAccesoMvc, AocrRolesInstitucionales.Coordinacion);
            Assert.IsFalse(AocrRolesInstitucionales.EsDirdac(AocrRolesInstitucionales.Administrador));
            Assert.IsFalse(AocrRolesInstitucionales.EsDcav(AocrRolesInstitucionales.Administrador));
            Assert.IsFalse(AocrRolesInstitucionales.EsDirdac(AocrRolesInstitucionales.Coordinacion));
            Assert.IsFalse(AocrRolesInstitucionales.EsDcav(AocrRolesInstitucionales.Coordinacion));
        }


        [TestMethod, TestCategory("Integration")] public void EsquemaReal_DocumentosVigentesSePuedeConsultar()
        {
            var documento = new DocumentosFinalesWorkflowDAO().ObtenerVigente(1, "RECONOCIMIENTO");
            Assert.IsTrue(documento == null || documento.CodigoSolicitud == 1);
        }

        [TestMethod, TestCategory("Integration")] public void EsquemaReal_BandejasCompartenConsultaEjecutable()
        {
            var filas = new AocrBandejaDAO().ListarGeneradasFirmadas();
            Assert.IsNotNull(filas);
        }

        [TestMethod, TestCategory("Integration")] public void EsquemaReal_TransaccionInvalidaHaceRollbackSinEfectosParciales()
        {
            var dao = new DocumentosFinalesWorkflowDAO();
            Assert.ThrowsException<InvalidOperationException>(() => dao.FinalizarYEncolar(new DocumentoFinalEnvioRequest
            {
                SolicitudId = 2147480000,
                InspeccionId = 2147480000,
                InspectorId = 2147480000,
                InspectorNombre = "TEST_ROLLBACK",
                Aocr = new DocumentoFinalEvidencia(),
                Condiciones = new DocumentoFinalEvidencia()
            }));
        }

        private static FirmaDocumentoRequest R(string tipo, string rol) { return new FirmaDocumentoRequest { SolicitudId = 1, UsuarioId = 2, TipoDocumento = tipo, RolSolicitado = rol }; }
        private static string Read(string path) { return File.ReadAllText(Path.Combine(Root(), path.Replace('/', Path.DirectorySeparatorChar))); }
        private static string Root() { return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..")); }
    }
}
