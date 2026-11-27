using System;
using System.Collections.Generic;
using System.Linq;
using CapaDatos.Constants;
using CapaModelo;
using CapaModelo.Common;
using CapaNegocio.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CapaDatos.Services;
using System.Threading.Tasks;

namespace AOCR.Tests.Unit
{
    [TestClass]
    public class DocumentoSubsanacionTests
    {
        private sealed class ColaDevolucionPrueba : IEmailQueueService
        {
            public readonly List<EmailQueueItem> Items = new List<EmailQueueItem>();
            public Task<int> EncolarAsync(EmailQueueItem item) { Items.Add(item); return Task.FromResult(Items.Count); }
            public Task<int> EncolarConAdjuntosAsync(EmailQueueItem item, IEnumerable<EmailAttachmentItem> adjuntos) { return EncolarAsync(item); }
            public Task<bool> ExisteNotificacionAsync(string tipo, string clave, int? solicitud = null)
                { return Task.FromResult(Items.Any(x => x.TipoNotificacion == tipo && x.EventKey == clave && x.SolicitudId == solicitud)); }
            public Task<EmailQueueItem> ObtenerSiguienteAsync() { return Task.FromResult<EmailQueueItem>(null); }
            public Task ActualizarEstadoAsync(int id, string estado, string error = null) { return Task.CompletedTask; }
            public Task MarcarEnviadoAsync(int id, string messageId) { return Task.CompletedTask; }
            public Task<IEnumerable<EmailQueueItem>> ObtenerPendientesAsync(int limite = 10) { return Task.FromResult<IEnumerable<EmailQueueItem>>(Items); }
            public Task ReprogramarReintentoAsync(int id, TimeSpan delay) { return Task.CompletedTask; }
            public Task<int> ReactivarEnviandoAbandonadosAsync(TimeSpan antiguedad) { return Task.FromResult(0); }
        }

        [TestMethod]
        public void DevolucionRt_EncolaMotivoYAccesoSinDuplicarElMismoEvento()
        {
            var cola = new ColaDevolucionPrueba();
            var servicio = new DocumentoSubsanacionService(new RevisionDocumentalService(new FakeUsuarioAS400DAO(), new FakeEmpresaAS400DAO()), cola);
            var solicitud = new SolicitudAOCR { CodigoSolicitud = 2, NumeroSolicitud = "DGAC-GOP-2026-AOCR003",
                NombreOperador = "COPA", CorreoRepresentanteTecnico = "rt@example.test", Email = "rt@example.test" };
            var documentos = new[] { new DocumentoDevueltoNotificacionItem { CodigoDocumento = 18, Etiqueta = "AOC", Observacion = "Falta firma" } };
            var primero = servicio.EncolarCorreoDocumentosDevueltosInspector(solicitud, documentos, "Inspector", "https://example.test/Subsanar/2", null);
            Assert.IsTrue(primero.Exitoso);
            Assert.AreEqual(1, Convert.ToInt32(primero.Datos));
            Assert.AreEqual("rt@example.test", cola.Items.Single().Para);
            StringAssert.Contains(cola.Items.Single().Cuerpo, "Falta firma");
            StringAssert.Contains(cola.Items.Single().Cuerpo, "https://example.test/Subsanar/2");
            servicio.EncolarCorreoDocumentosDevueltosInspector(solicitud, documentos, "Inspector", "https://example.test/Subsanar/2", null);
            Assert.AreEqual(1, cola.Items.Count);
            solicitud.CorreoRepresentanteTecnico = solicitud.Email = null;
            Assert.IsFalse(servicio.EncolarCorreoDocumentosDevueltosInspector(solicitud, documentos, "Inspector", "https://example.test", null).Exitoso);
        }

    public class FakeUsuarioAS400DAO : CapaDatos.Interfaces.IUsuarioAS400DAO
    {
        public string ObtenerCodigoCiudadPorCodigoUsuario(string codigoUsuario) => "UIO";
        public CapaDatos.Models.UsuarioInternoAs400Info ObtenerDatosUsuarioInterno(string codigoUsuario) => new CapaDatos.Models.UsuarioInternoAs400Info();
        public string ObtenerNumeroRucPorCodigoUsuario(string codigoUsuario) => "1790000000001";
        public string ObtenerCedulaPorCodigoUsuario(string codigoUsuario) => "1700000000";
        public bool UpsertUsuarioCompleto(CapaDatos.Models.UsuarioAs400Record record, out string error) { error = null; return true; }
    }

    public class FakeEmpresaAS400DAO : CapaDatos.Interfaces.IEmpresaAS400DAO
    {
        public bool TestConnection() => true;
        public System.Collections.Generic.List<CapaDatos.DAOs.Empresa> ObtenerEmpresas() => new System.Collections.Generic.List<CapaDatos.DAOs.Empresa>();
        public CapaDatos.DAOs.Empresa ObtenerEmpresaPorCodigo(string codigoOaci) => new CapaDatos.DAOs.Empresa { CodigoOaci = codigoOaci };
    }
        private readonly DocumentoSubsanacionService _service = new DocumentoSubsanacionService(new FakeUsuarioAS400DAO(), new FakeEmpresaAS400DAO());

        [TestMethod]
        public void PuedeRtSubsanarDocumento_SoloDevueltoPorInspector_RetornaTrue()
        {
            var revisiones = new Dictionary<int, Tuple<string, string>>
            {
                { 101, Tuple.Create("DEVUELTO", "Falta firma") },
                { 102, Tuple.Create("ACEPTADO", string.Empty) }
            };

            var devuelto = new Documento { CodigoDocumento = 101, Estado = "RECHAZADO" };
            var aceptado = new Documento { CodigoDocumento = 102, Estado = "APROBADO" };

            Assert.IsTrue(_service.PuedeRtSubsanarDocumento(devuelto, revisiones, EstadoSolicitud.Observada, true));
            Assert.IsFalse(_service.PuedeRtSubsanarDocumento(aceptado, revisiones, EstadoSolicitud.Observada, true));
        }

        [TestMethod]
        public void ClasificarDocumentosParaRt_SeparatesDevueltosAndBloqueados()
        {
            var revisiones = new Dictionary<int, Tuple<string, string>>
            {
                { 1, Tuple.Create("ACEPTADO", string.Empty) },
                { 2, Tuple.Create("ACEPTADO", string.Empty) },
                { 3, Tuple.Create("ACEPTADO", string.Empty) },
                { 4, Tuple.Create("ACEPTADO", string.Empty) },
                { 5, Tuple.Create("ACEPTADO", string.Empty) },
                { 6, Tuple.Create("DEVUELTO", "Observación 1") },
                { 7, Tuple.Create("DEVUELTO", "Observación 2") }
            };

            var documentos = revisiones.Keys.Select(id => new Documento
            {
                CodigoDocumento = id,
                TipoDocumento = "DOC_" + id,
                Estado = id <= 5 ? "APROBADO" : "RECHAZADO"
            }).ToList();

            var clasificacion = _service.ClasificarDocumentosParaRt(documentos, revisiones, EstadoSolicitud.Observada);

            Assert.AreEqual(2, clasificacion.DocumentosDevueltos.Count);
            Assert.AreEqual(5, clasificacion.DocumentosBloqueados.Count);
        }

        [TestMethod]
        public void ValidarCargaSubsanacionRt_DocumentoAceptado_RetornaErrorInstitucional()
        {
            var revisiones = new Dictionary<int, Tuple<string, string>>
            {
                { 50, Tuple.Create("ACEPTADO", string.Empty) }
            };

            var documento = new Documento { CodigoDocumento = 50, Estado = "APROBADO" };
            var validacion = _service.ValidarCargaSubsanacionRt(documento, revisiones, EstadoSolicitud.Observada, true);

            Assert.IsFalse(validacion.EsValido);
            StringAssert.Contains(validacion.Mensaje, "no fue devuelto por el Inspector");
        }

        [TestMethod]
        public void ConstruirEventKeyDocumentosDevueltos_EsDeterministico()
        {
            var key1 = _service.ConstruirEventKeyDocumentosDevueltos(12, new[] { 102, 101 });
            var key2 = _service.ConstruirEventKeyDocumentosDevueltos(12, new[] { 101, 102 });

            Assert.AreEqual("DOCUMENTOS_DEVUELTOS_INSPECTOR_12_101_102", key1);
            Assert.AreEqual(key1, key2);
        }

        [TestMethod]
        public void EstadoDocumentoInstitucional_NormalizaLegacyAInstitucional()
        {
            Assert.AreEqual(EstadoDocumentoInstitucional.Aceptado, EstadoDocumentoInstitucional.Normalizar("APROBADO"));
            Assert.AreEqual(EstadoDocumentoInstitucional.DevueltoInspector, EstadoDocumentoInstitucional.Normalizar("DEVUELTO"));
            Assert.AreEqual(EstadoDocumentoInstitucional.VersionAnterior, EstadoDocumentoInstitucional.Normalizar("VERSION_ANTERIOR"));
        }

        [TestMethod]
        public void CierreConRechazos_HabilitaSubsanacionRtSoloDeDocumentosDevueltos()
        {
            var revision = new RevisionDocumentalService(new FakeUsuarioAS400DAO(), new FakeEmpresaAS400DAO());
            var cierre = revision.CrearDecisionCierreFinal(true, "AOC incorrecto; solicitud sin firma.");
            Assert.AreEqual(EstadoSolicitud.Observada, cierre.EstadoDestino);
            Assert.IsTrue(cierre.RequiereNotificarObservaciones);
            var decisiones = new Dictionary<int, Tuple<string, string>>
            {
                { 45, Tuple.Create("DEVUELTO", "AOC incorrecto") },
                { 46, Tuple.Create("ACEPTADO", "") }
            };
            Assert.IsTrue(_service.PuedeRtSubsanarDocumento(new Documento
                { CodigoDocumento = 45, Estado = EstadoDocumentoInstitucional.DevueltoInspector },
                decisiones, cierre.EstadoDestino, true));
            Assert.IsFalse(_service.PuedeRtSubsanarDocumento(new Documento
                { CodigoDocumento = 46, Estado = EstadoDocumentoInstitucional.Aceptado },
                decisiones, cierre.EstadoDestino, true));
        }
    }
}
