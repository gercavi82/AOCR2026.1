using CapaDatos.Constants;
using CapaDatos.Models;
using CapaNegocio.Helpers;
using CapaNegocio.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AOCR.Tests.Unit
{
    [TestClass]
    public class SituacionTramiteDashboardTests
    {
        [DataTestMethod]
        [DataRow("Pendiente", false, false, false, null, 1, "RT")]
        [DataRow("En Revision", false, false, false, null, 2, "COORDINADOR")]
        [DataRow("En Inspeccion", true, false, false, null, 3, "INSPECTOR")]
        [DataRow("En Inspeccion", true, true, false, "ACEPTADA_POR_DCAV", 4, "INSPECTOR")]
        [DataRow("Observada", true, true, true, "ACEPTADA_POR_DCAV", 3, "RT")]
        [DataRow("Subsanada", true, false, false, null, 3, "INSPECTOR")]
        [DataRow("PENDIENTE_COORDINADOR", true, false, false, "PENDIENTE_REVISION_COORDINADOR", 3, "COORDINADOR")]
        [DataRow("PENDIENTE_DIRCAV", true, false, false, "PENDIENTE_ACEPTACION_DCAV", 3, "DCAV")]
        [DataRow("En Inspeccion", true, false, false, "ACEPTADA_POR_DCAV", 3, "DCAV")]
        [DataRow("AOCR En Elaboracion", true, true, false, null, 5, "INSPECTOR")]
        [DataRow("PENDIENTE_REVISION_FINAL_COORDINADOR", true, true, false, null, 5, "COORDINADOR")]
        [DataRow("PENDIENTE_REVISION_FINAL_DIRCAV", true, true, false, null, 5, "DCAV")]
        [DataRow("PENDIENTE_FIRMA_AOCR_DIRDAC", true, true, false, null, 5, "DIRDAC")]
        [DataRow("DEVUELTO_INSPECTOR_FINAL", true, true, false, null, 5, "INSPECTOR")]
        [DataRow("AOCR Validado", true, true, false, null, 5, "DIRDAC")]
        [DataRow("LISTO_PARA_ENTREGA", true, true, false, null, 5, "COORDINADOR")]
        [DataRow("Finalizado", true, true, false, null, 5, "FINALIZADO")]
        public void SituacionYResponsable_RespetanLaEtapaYLaDevolucion(string estado, bool inspector,
            bool habilitada, bool devueltos, string revision, int etapa, string responsable)
        {
            var resultado = SituacionTramiteDashboardHelper.Resolver(estado, inspector, habilitada, devueltos, revision, null);
            Assert.AreEqual(etapa, resultado.Etapa);
            Assert.AreEqual(responsable, resultado.Responsable);
            Assert.IsFalse(string.IsNullOrWhiteSpace(resultado.Situacion));
        }

        [TestMethod]
        public void Designacion_ElTableroIdentificaLaTareaDeDcavYElRetornoAlInspector()
        {
            var pendiente = SituacionTramiteDashboardHelper.Resolver(AocrEstadosProceso.PendienteDircav,
                true, false, false, EstadoRevisionDocumentalCoordinador.PendienteDcav, null);
            Assert.AreEqual("DCAV", pendiente.Responsable);
            Assert.AreEqual("ENVIADO A DCAV", pendiente.Situacion);

            var firmada = SituacionTramiteDashboardHelper.Resolver(AocrEstadosProceso.DesignacionFirmadaDircav,
                true, true, false, EstadoRevisionDocumentalCoordinador.AceptadaDcav, null);
            Assert.AreEqual("INSPECTOR", firmada.Responsable);
            Assert.AreEqual("Inspecciones", firmada.Situacion);
        }

        [DataTestMethod]
        [DataRow(null, null, false, "INSPECTOR", "Inspección insatisfactoria")]
        [DataRow("GENERADA", "SIN_INSPECCION", false, "INSPECTOR", "Inspección insatisfactoria")]
        [DataRow("FIRMADA_INSPECTOR", "SIN_INSPECCION", false, "COORDINADOR", "No conformidad pendiente de revisión")]
        [DataRow("FIRMADA_INSPECTOR", "CON_INSPECCION", false, "COORDINADOR", "No conformidad pendiente de revisión")]
        [DataRow("PENDIENTE_FIRMA_DCAV", "CON_INSPECCION", false, "DCAV", "No conformidad pendiente de firma")]
        [DataRow("FIRMADA_DCAV", "SIN_INSPECCION", false, "RT", "Pendiente de subsanación")]
        [DataRow("FIRMADA_DCAV", "CON_INSPECCION", false, "RT", "Pendiente de solicitar nueva inspección")]
        [DataRow("FIRMADA_COORDINADOR", "SIN_INSPECCION", false, "RT", "Pendiente de subsanación")]
        [DataRow("SUBSANACION_DEVUELTA", "SIN_INSPECCION", false, "RT", "Pendiente de subsanación")]
        [DataRow("FIRMADA_COORDINADOR", "CON_INSPECCION", false, "RT", "Pendiente de solicitar nueva inspección")]
        [DataRow("FIRMADA_COORDINADOR", "CON_INSPECCION", true, "INSPECTOR", "Inspecciones")]
        [DataRow("SUBSANADA_RT", "SIN_INSPECCION", false, "INSPECTOR", "Inspecciones")]
        public void HallazgoFirmado_DistingueFirmaInspectorRevisionCoordinacionYSubsanacionRt(string estadoNc, string ruta, bool nuevaInspeccion,
            string responsable, string situacionEsperada)
        {
            var situacion = SituacionTramiteDashboardHelper.ResolverSituacionHallazgos(new[]
            {
                new CapaModelo.HallazgoInspeccionFirmado
                {
                    EstadoNoConformidad = estadoNc, RutaNoConformidad = ruta, TieneNuevaInspeccion = nuevaInspeccion
                }
            });
            var resultado = SituacionTramiteDashboardHelper.Resolver("En Inspeccion", true, true, false, null, null,
                AocrEstadosProceso.InformeTecnicoFirmadoInspector, situacion);
            Assert.AreEqual(responsable, resultado.Responsable);
            StringAssert.StartsWith(resultado.Situacion, situacionEsperada);
        }

        [TestMethod]
        public void HallazgoFirmado_SinNoConformidadQuedaPendienteDeCoordinacion()
        {
            var hallazgo = new CapaModelo.HallazgoInspeccionFirmado { CodigoInforme = 7, PuedeRemitirInformeFirmado = true };
            var situacionHallazgo = SituacionTramiteDashboardHelper.ResolverSituacionHallazgos(new[] { hallazgo });
            var situacion = SituacionTramiteDashboardHelper.Resolver("En Inspeccion", true, true, false, null, null,
                AocrEstadosProceso.DesignacionFirmadaDircav, situacionHallazgo);

            Assert.AreEqual("COORDINADOR", situacion.Responsable);
            Assert.AreEqual("Informe insatisfactorio pendiente de remisión a DCAV", situacion.Situacion);
            Assert.AreSame(hallazgo, situacion.HallazgoPendienteCoordinacion);
        }

        [TestMethod]
        public void HallazgoFirmado_PriorizaNoConformidadFirmadaCuandoTambienHayUnInformePorRemitir()
        {
            var informe = new CapaModelo.HallazgoInspeccionFirmado { CodigoInforme = 7, PuedeRemitirInformeFirmado = true };
            var noConformidad = new CapaModelo.HallazgoInspeccionFirmado
                { CodigoInforme = 8, CodigoNoConformidad = 3, EstadoNoConformidad = "FIRMADA_INSPECTOR" };

            var situacion = SituacionTramiteDashboardHelper.ResolverSituacionHallazgos(new[] { informe, noConformidad });

            Assert.AreSame(noConformidad, situacion.HallazgoPendienteCoordinacion);
        }

        [DataTestMethod]
        [DataRow("FIRMADA_INSPECTOR", false)]
        [DataRow("PENDIENTE_FIRMA_DCAV", false)]
        [DataRow("FIRMADA_DCAV", true)]
        [DataRow("FIRMADA_COORDINADOR", true)]
        public void NoConformidad_ElRtSoloRecibeLaDecisionFirmada(string estado, bool liberada)
        {
            Assert.AreEqual(liberada, CapaModelo.NoConformidad.EstaLiberadaAlRt(estado));
        }

        [TestMethod]
        public void EnvioRegistradoEnFlujoCentral_ActualizaSituacionAunqueLaSolicitudSigaEnInspeccion()
        {
            foreach (var envio in new[] { AocrEstadosProceso.DocumentosFinalesCoordinador, AocrEstadosProceso.PendienteRevisionFinalCoordinador })
            {
                var resultado = SituacionTramiteDashboardHelper.Resolver("En Inspeccion", true, true, false, null, null, envio);
                Assert.AreEqual(5, resultado.Etapa);
                Assert.IsTrue(resultado.PendienteRevisionFinalCoordinacion);
                Assert.AreEqual("COORDINADOR", resultado.Responsable);
                Assert.AreEqual("Pendiente de revisión final por Coordinación", resultado.Situacion);
            }
        }

        [DataTestMethod]
        [DataRow("En Inspeccion", AocrEstadosProceso.InformeTecnicoFirmadoInspector, 4, "INSPECTOR")]
        [DataRow("DESIGNACION_FIRMADA_DIRCAV", AocrEstadosProceso.DocumentosFinalesPorGenerar, 5, "INSPECTOR")]
        [DataRow("En Inspeccion", AocrEstadosProceso.DocumentosFinalesEnFirma, 5, "DCAV")]
        [DataRow("En Inspeccion", AocrEstadosProceso.DocumentosFinalesDevueltos, 5, "INSPECTOR")]
        [DataRow("Finalizado", AocrEstadosProceso.DocumentosFinalesCoordinador, 5, "FINALIZADO")]
        public void SituacionCentral_NoMantieneEnCoordinacionUnExpedienteQueNoLeCorresponde(string estadoSolicitud, string estadoActivo, int etapa, string responsable)
        {
            var resultado = SituacionTramiteDashboardHelper.Resolver(estadoSolicitud, true, true, false, null, null, estadoActivo);
            Assert.AreEqual(etapa, resultado.Etapa);
            Assert.AreEqual(responsable, resultado.Responsable);
            Assert.IsFalse(resultado.PendienteRevisionFinalCoordinacion);
            if (estadoActivo == AocrEstadosProceso.DocumentosFinalesPorGenerar)
                Assert.AreEqual("Preparación y envío de documentos finales", resultado.Situacion);
        }

        [TestMethod]
        public void Financiero_ExigeFacturaYDe_RespaldoRtNoLosSustituye()
        {
            Assert.IsFalse(FinancieroAprobacionPagoOrchestrator.SoportesFinancierosCompletos(null));
            Assert.IsFalse(FinancieroAprobacionPagoOrchestrator.SoportesFinancierosCompletos(new[] { "COMPROBANTE_PAGO" }));
            Assert.IsFalse(FinancieroAprobacionPagoOrchestrator.SoportesFinancierosCompletos(new[] { "FACTURA", "COMPROBANTE_PAGO" }));
            Assert.IsFalse(FinancieroAprobacionPagoOrchestrator.SoportesFinancierosCompletos(new[] { "COMPROBANTE_DE" }));
            Assert.IsTrue(FinancieroAprobacionPagoOrchestrator.SoportesFinancierosCompletos(new[] { "FACTURA", "COMPROBANTE_DE" }));
        }
    }
}
