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
