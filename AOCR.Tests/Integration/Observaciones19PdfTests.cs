using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using System.Web.Razor;
using System.Web.Razor.Generator;
using CapaModelo;
using CapaNegocio.Services;
using CapaPresentacion.Models;
using CapaPresentacion.Services;
using Microsoft.CSharp;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AOCR.Tests.Integration
{
    public sealed class Datos19Server { public string MapPath(string value) { return Path.Combine(Ac09InformeTecnicoTests.Root(),"CapaPresentacion",value.TrimStart('~','/').Replace('/',Path.DirectorySeparatorChar)); } }
    public sealed class Datos19Url { public string Content(string value) { return new Uri(new Datos19Server().MapPath(value)).AbsoluteUri; } }
    public abstract class Datos19Page
    {
        public AocrDocumentoPdfViewModel Model { get; set; }
        public string Layout { get; set; }
        public Datos19Server Server = new Datos19Server();
        public Datos19Url Url = new Datos19Url();
        public StringBuilder Output = new StringBuilder();
        public Dictionary<string,Action> Sections = new Dictionary<string,Action>();
        public void WriteLiteral(object value) { Output.Append(value); }
        public void Write(object value) { Output.Append(HttpUtility.HtmlEncode(value)); }
        public void DefineSection(string name,Action action) { Sections[name]=action; }
        public void WriteAttribute(string name,Tuple<string,int> prefix,Tuple<string,int> suffix,params Tuple<Tuple<string,int>,Tuple<object,int>,bool>[] values)
        {Output.Append(prefix.Item1);foreach(var value in values){Output.Append(value.Item1.Item1);Write(value.Item2.Item1);}Output.Append(suffix.Item1);}
        public abstract void Execute();
    }

    [TestClass]
    public class Observaciones19PdfTests
    {
        private sealed class TextoVisibleFirma : iTextSharp.text.pdf.parser.ITextExtractionStrategy
        {
            public readonly List<Tuple<iTextSharp.text.Rectangle, string>> Fragmentos = new List<Tuple<iTextSharp.text.Rectangle, string>>();
            public void BeginTextBlock() { }
            public void EndTextBlock() { }
            public void RenderImage(iTextSharp.text.pdf.parser.ImageRenderInfo info) { }
            public string GetResultantText() { return string.Empty; }
            public void RenderText(iTextSharp.text.pdf.parser.TextRenderInfo info)
            {
                if (string.IsNullOrWhiteSpace(info.GetText())) return;
                var superior = info.GetAscentLine();
                var inferior = info.GetDescentLine();
                var rect = new iTextSharp.text.Rectangle(inferior.GetStartPoint()[0], inferior.GetStartPoint()[1],
                    superior.GetEndPoint()[0], superior.GetEndPoint()[1]);
                if (rect.Height > 2f) Fragmentos.Add(Tuple.Create(rect, info.GetText()));
            }
        }

        private static void ValidarEspacioFirmaYCrearVistaPrevia(string pdf, string vista, int tipo)
        {
            var bytes = File.ReadAllBytes(pdf);
            using (var reader = new iTextSharp.text.pdf.PdfReader(bytes))
            {
                Assert.AreEqual(1, reader.NumberOfPages);
                var ancla = PdfTextAnchorLocator.BuscarAnclaPorRol(reader, "AOCR_FIRMANTE");
                Assert.IsNotNull(ancla, "Debe existir un espacio reservado para el sello.");
                var texto = new TextoVisibleFirma();
                new iTextSharp.text.pdf.parser.PdfReaderContentParser(reader).ProcessContent(ancla.Pagina, texto);
                var firma = ancla.RectanguloFirma;
                foreach (var fragmento in texto.Fragmentos)
                {
                    var r = fragmento.Item1;
                    Assert.IsFalse(r.Left < firma.Right && r.Right > firma.Left && r.Bottom < firma.Top && r.Top > firma.Bottom,
                        "La firma se superpone al texto: " + fragmento.Item2);
                }
            }
            if (tipo != 1) return;
            var estampar = typeof(FirmaDigitalService).GetMethod("EstamparBloqueFirmaVisual",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var muestra = (byte[])estampar.Invoke(null, new object[] { bytes, "VISTA PREVIA SIN VALIDEZ",
                "TITULAR DEL CERTIFICADO DE PRUEBA", "AOCR_FIRMANTE", new DateTime(2026, 11, 17, 15, 0, 0),
                null, "VISTA PREVIA", "PRUEBA", "CERTIFICADO DE PRUEBA" });
            var destino = Path.Combine(Ac09InformeTecnicoTests.Root(), "output/pdf/firma-vista-previa");
            Directory.CreateDirectory(destino);
            File.WriteAllBytes(Path.Combine(destino, vista + "_firma_vista_previa.pdf"), muestra);
        }

        [DataTestMethod]
        [DataRow("DGAC-GOP-2026-AOCR003", "DGAC-129-QTR-003")]
        [DataRow("AOCR003", "DGAC-129-QTR-003")]
        [DataRow("AOCR-12", "DGAC-129-QTR-012")]
        [DataRow("DGAC-GOP-2026-AOCR1001", "DGAC-129-QTR-1001")]
        public void NumeroAocr_ConservaConsecutivoDelTramiteOriginal(string tramite,string esperado)
        {
            Assert.AreEqual(esperado,CapaDatos.DAOs.CertificadoDAO.ConstruirNumeroDesdeTramiteOriginal(" qtr ",tramite));
        }

        [TestMethod]
        public void OperacionesMultiples_ConservanFormatoAnteriorYValidanCadaCodigo()
        {
            var datos = Datos();
            datos.Estaciones[0].Codigos = new[] { "ET", "R", "R" };
            Assert.AreEqual(0, DatosDocumentalesAocrReglas.Validar(datos, Estaciones(), true).Count);
            Assert.AreEqual("R, ET", datos.Estaciones[0].Codigo);
            var json = Newtonsoft.Json.JsonConvert.SerializeObject(datos);
            var recuperado = Newtonsoft.Json.JsonConvert.DeserializeObject<DatosDocumentalesAocr>(json);
            CollectionAssert.AreEqual(new[] { "R", "ET" }, recuperado.Estaciones[0].Codigos);
            datos.Estaciones[0].Codigo = "R, INVALIDO";
            Assert.IsTrue(DatosDocumentalesAocrReglas.Validar(datos, Estaciones(), true).Count > 0);
            var anterior = Newtonsoft.Json.JsonConvert.DeserializeObject<OperacionEstacionDocumentalAocr>("{\"Codigo\":\"NR\"}");
            CollectionAssert.AreEqual(new[] { "NR" }, anterior.Codigos);
        }

        [TestMethod]
        public void Lv_CabeceraUsaBaseRtYModelosSinModificarDocumentosFirmados()
        {
            var lista = new ListaVerificacionOperacionalEae();
            var datos = Datos();
            var aeronaves = new[] { new AeronaveSolicitud { Modelo = "B777", Matricula = "NO-INCLUIR" } };
            ListaVerificacionService.CompletarDatosCabecera(lista, new SolicitudAOCR(), datos, aeronaves);
            StringAssert.Contains(lista.DireccionEstadoExplotador, "Base EXPLOTADOR");
            StringAssert.Contains(lista.DireccionEstadoReconocimiento, "RTEAE");
            Assert.AreEqual("B777", lista.TiposAeronaves);
            lista.FirmadoTecnico = true;
            datos.Explotador.Direccion = "BASE CAMBIADA";
            ListaVerificacionService.CompletarDatosCabecera(lista, new SolicitudAOCR(), datos, aeronaves);
            Assert.IsFalse(lista.DireccionEstadoExplotador.Contains("BASE CAMBIADA"));
            Assert.AreNotEqual(new ListaVerificacionOperacionalEae { CodigoInspeccion = 2, EstacionId = 36 }.NumeroInspeccionEstacion,
                new ListaVerificacionOperacionalEae { CodigoInspeccion = 2, EstacionId = 37 }.NumeroInspeccionEstacion);
        }

        [TestMethod]
        public void NumeroAocr_RechazaReferenciaSinConsecutivoOriginal()
        {
            foreach(var tramite in new[]{"", "OT-002", "AOCR000", "AOCR003/OT002", "2026"})
                Assert.ThrowsException<InvalidOperationException>(()=>CapaDatos.DAOs.CertificadoDAO.ConstruirNumeroDesdeTramiteOriginal("QTR",tramite));
        }
        private static ContactoDocumentalAocr Contacto(string nombre) {return new ContactoDocumentalAocr{Nombre=nombre,Direccion="Base "+nombre,Telefono="123456",Correo=nombre.ToLowerInvariant()+"@example.test"};}
        public static DatosDocumentalesAocr Datos()
        {
            return new DatosDocumentalesAocr{PermisoCnacNumero="DGAC-PRUEBA-026",PermisoCnacEmision=new DateTime(2026,1,2),PermisoCnacVencimiento=new DateTime(2028,3,4),AocVigenteHasta=new DateTime(2029,5,6),PaisBandera="QATAR",
                Explotador=Contacto("EXPLOTADOR"),GerenteOperaciones=Contacto("GERENTE"),RepresentanteTecnico=Contacto("RTEAE"),RepresentanteLegalEcuador=Contacto("LEGALECUADOR"),
                Estaciones=new List<OperacionEstacionDocumentalAocr>{new OperacionEstacionDocumentalAocr{EstacionId=36,Codigo="R, NR",EquiposVuelo=new[]{"B767","A320"}},new OperacionEstacionDocumentalAocr{EstacionId=37,Codigo="ET",EquiposVuelo=new[]{"B767","A320"}}}};
        }
        private static List<SolicitudEstacionInspeccion> Estaciones() {return new List<SolicitudEstacionInspeccion>{new SolicitudEstacionInspeccion{Id=36,EstacionCodigo="UIO",Activo=true},new SolicitudEstacionInspeccion{Id=37,EstacionCodigo="GYE",Activo=true}};}

        [TestMethod]
        public void EquiposPorEstacion_ConservaSeleccionYRechazaVaciosYTiposAjenos()
        {
            var datos = Datos();
            datos.Estaciones[0].EquiposVuelo = new[] { "B767" };
            datos.Estaciones[1].EquiposVuelo = new[] { "A320" };
            Assert.AreEqual(0, DatosDocumentalesAocrReglas.Validar(datos, Estaciones(), true, new[] { "B767", "A320" }).Count);
            var copia = Newtonsoft.Json.JsonConvert.DeserializeObject<DatosDocumentalesAocr>(Newtonsoft.Json.JsonConvert.SerializeObject(datos));
            Assert.IsTrue(copia.Estaciones[0].AutorizaEquipo("B767"));
            Assert.IsFalse(copia.Estaciones[1].AutorizaEquipo("B767"));
            copia.Estaciones[0].EquiposVuelo = new[] { "", " " };
            Assert.IsTrue(DatosDocumentalesAocrReglas.Validar(copia, Estaciones(), true).Any(e => e.Contains("Equipo de vuelo de estación UIO")));
            Assert.AreEqual(0, copia.Estaciones[0].EquiposVuelo.Length);
            copia.Estaciones[1].EquiposVuelo = new[] { "TIPO_AJENO" };
            Assert.IsTrue(DatosDocumentalesAocrReglas.Validar(copia, Estaciones(), false, new[] { "B767", "A320" }).Any(e => e.Contains("ajeno al trámite en GYE")));
        }

        [TestMethod]
        public void EquiposPorEstacion_CargarElExpedienteNoSeleccionaElEquipoPorElInspector()
        {
            var estaciones = Estaciones();
            var datos = Datos();
            datos.Estaciones[0].EquiposVuelo = new[] { "B737-800" };
            datos.Estaciones[1].EquiposVuelo = null;
            var modelo = new AocrDocumentoPdfViewModel
            {
                Solicitud = new SolicitudAOCR(),
                Aeronaves = new List<AeronaveSolicitud> { new AeronaveSolicitud { Modelo = "737-802" } }
            };

            FirmaAocrWorkflowService.AplicarDatosDocumentales(modelo, datos, estaciones);

            var tipos = modelo.AeronavesCondiciones.Select(fila => fila.ModeloTipo).ToList();
            CollectionAssert.AreEqual(new[] { "B737-800" }, tipos);
            CollectionAssert.AreEqual(new[] { "B737-800" }, datos.Estaciones[0].EquiposVuelo);
            Assert.IsNull(datos.Estaciones[1].EquiposVuelo);
            var errores = DatosDocumentalesAocrReglas.Validar(datos, estaciones, true, tipos);
            CollectionAssert.AreEqual(new[] { "Equipo de vuelo de estación GYE" }, errores);
            Assert.AreEqual(0, DatosDocumentalesAocrReglas.Validar(datos, estaciones, true, tipos, exigirEquiposPorEstacion: false).Count);
        }

        [TestMethod]
        public void FormularioMvc_EnlazaContactosFechasYEstacionesIndependientes()
        {
            var valores=new System.Collections.Specialized.NameValueCollection {
                {"SolicitudId","901"},{"DatosDocumentales.PermisoCnacNumero","CNAC-026"},{"DatosDocumentales.PermisoCnacEmision","2026-01-02"},
                {"DatosDocumentales.GerenteOperaciones.Nombre","GERENTE"},{"DatosDocumentales.RepresentanteTecnico.Nombre","RT EAE"},{"DatosDocumentales.RepresentanteLegalEcuador.Nombre","LEGAL"},
                {"DatosDocumentales.Estaciones[0].EstacionId","36"},{"DatosDocumentales.Estaciones[0].Codigos","R"},{"DatosDocumentales.Estaciones[0].Codigos","ET"},{"DatosDocumentales.Estaciones[1].EstacionId","37"},{"DatosDocumentales.Estaciones[1].Codigo","ET"}
                ,{"DatosDocumentales.Estaciones[0].EquiposVuelo","B767"},{"DatosDocumentales.Estaciones[1].EquiposVuelo","A320"}
            };
            var contexto=new System.Web.Mvc.ModelBindingContext {ModelMetadata=System.Web.Mvc.ModelMetadataProviders.Current.GetMetadataForType(null,typeof(GuardarDatosFirmaAocrRequest)),ValueProvider=new System.Web.Mvc.NameValueCollectionValueProvider(valores,System.Globalization.CultureInfo.InvariantCulture)};
            var request=(GuardarDatosFirmaAocrRequest)new System.Web.Mvc.DefaultModelBinder().BindModel(new System.Web.Mvc.ControllerContext(),contexto);
            Assert.IsTrue(contexto.ModelState.IsValid);Assert.AreEqual(new DateTime(2026,1,2),request.DatosDocumentales.PermisoCnacEmision);
            Assert.AreEqual("GERENTE",request.DatosDocumentales.GerenteOperaciones.Nombre);Assert.AreEqual("RT EAE",request.DatosDocumentales.RepresentanteTecnico.Nombre);Assert.AreEqual("LEGAL",request.DatosDocumentales.RepresentanteLegalEcuador.Nombre);
            CollectionAssert.AreEqual(new[] { "R", "ET" }, request.DatosDocumentales.Estaciones[0].Codigos);
            Assert.AreEqual("ET",request.DatosDocumentales.Estaciones.Single(e=>e.EstacionId==37).Codigo);
            CollectionAssert.AreEqual(new[] { "B767" }, request.DatosDocumentales.Estaciones[0].EquiposVuelo);
            CollectionAssert.AreEqual(new[] { "A320" }, request.DatosDocumentales.Estaciones[1].EquiposVuelo);
            Assert.AreEqual("AOCR-2026-0007",GeneracionAOCRService.GenerarNumeroAOCR(7,new DateTime(2026,1,1)),"El helper de numeración anterior mantiene su contrato; no se usa para asignar el nuevo AOCR.");
        }

        [TestMethod]
        public void Validaciones_RechazanDatosCruzadosCodigosDesconocidosYFechasInvertidas()
        {
            var datos=Datos();Assert.AreEqual(0,DatosDocumentalesAocrReglas.Validar(datos,Estaciones(),true).Count);
            datos.Estaciones[1].Codigo="AUTORIZADO";Assert.IsTrue(DatosDocumentalesAocrReglas.Validar(datos,Estaciones(),true).Any(e=>e.Contains("Código")));
            datos.Estaciones[1].Codigo=null;Assert.IsTrue(DatosDocumentalesAocrReglas.Validar(datos,Estaciones(),true).Any(e=>e.Contains("GYE")));
            datos.Estaciones[1].EstacionId=999;Assert.IsTrue(DatosDocumentalesAocrReglas.Validar(datos,Estaciones(),true).Contains("Estación ajena al trámite"));
            datos=Datos();datos.PermisoCnacVencimiento=datos.PermisoCnacEmision.Value.AddDays(-1);Assert.IsTrue(DatosDocumentalesAocrReglas.Validar(datos,Estaciones(),true).Any(e=>e.Contains("vencimiento DGAC")));
            datos=Datos();datos.RepresentanteTecnico.Correo="no-correo";Assert.IsTrue(DatosDocumentalesAocrReglas.Validar(datos,Estaciones(),true).Any(e=>e.Contains("correo inválido")));
        }

        [DataTestMethod]
        [DataRow(1)] [DataRow(2)] [DataRow(3)]
        public void PlantillasReales_RenderizanAmbosDocumentosConDatosIndependientes(int tipo)
        {
            var root=Ac09InformeTecnicoTests.Root();var datos=Datos();
            datos.Estaciones[0].EquiposVuelo = new[] { "B737-800" };
            datos.Estaciones[1].EquiposVuelo = new[] { "A320" };
            var model=new AocrDocumentoPdfViewModel{NumeroAocr="DGAC-129-TST-001",AocOriginalNumero="AOC-BASE-PRUEBA",FechaEmisionDocumento=new DateTime(2026,10,26),FechaExpedicion=new DateTime(2026,10,26),FechaVencimiento=new DateTime(2031,7,8),
                Solicitud=new SolicitudAOCR{CodigoSolicitud=901,TipoSolicitud=tipo,Pais="QATAR",RazonSocial="EXPLOTADOR DE PRUEBA",TecnicoResponsableNombre="INSPECTOR_NO_ES_RT",Direccion="DIRECCION_ECUADOR_NO_ES_BASE"},
                RazonSocial="EXPLOTADOR DE PRUEBA",EstadoExplotador="QATAR",NombreDirectorGeneral="DIRECTOR GENERAL DE PRUEBA",NombreDirectorCertificacion="DIRECTOR DCAV DE PRUEBA",
                Aeronaves=new List<AeronaveSolicitud>{new AeronaveSolicitud{Modelo="737-812",Matricula="HC-NOIMPRIMIR"},new AeronaveSolicitud{Modelo="737-822",Matricula="HC-TAMPOCO"},new AeronaveSolicitud{Modelo="A320",Matricula="HC-NUNCA"},new AeronaveSolicitud{Modelo="A350"}}};
            FirmaAocrWorkflowService.AplicarDatosDocumentales(model,datos,Estaciones());
            Assert.AreEqual("RTEAE",model.RepresentanteTecnico);Assert.AreEqual("LEGALECUADOR",model.PuntoContactoEcuador);
            Assert.AreEqual("Base EXPLOTADOR",model.DireccionExplotador);Assert.AreEqual(3,model.AeronavesCondiciones.Count);
            foreach(var vista in new[]{"AocrReconocimientoPdf","AocrCondicionesLimitacionesPdf"}) {
                var source=File.ReadAllText(Path.Combine(root,"CapaPresentacion/Views/CoordinacionJefatura/"+vista+".cshtml"));
                source=Regex.Replace(source,@"^@inherits [^\r\n]+","@inherits AOCR.Tests.Integration.Datos19Page");
                var host=new RazorEngineHost(new CSharpRazorCodeLanguage()){DefaultClassName="DatosRender",DefaultNamespace="Datos19Generated",GeneratedClassContext=new GeneratedClassContext("Execute","Write","WriteLiteral","WriteTo","WriteLiteralTo","HelperResult","DefineSection")};
                var generado=new RazorTemplateEngine(host).GenerateCode(new StringReader(source));Assert.IsTrue(generado.Success,string.Join("; ",generado.ParserErrors));
                using(var provider=new CSharpCodeProvider()) {
                    var p=new CompilerParameters{GenerateInMemory=true};p.ReferencedAssemblies.AddRange(new[]{"System.dll","System.Core.dll","System.Web.dll",typeof(System.Web.Mvc.Controller).Assembly.Location,typeof(Datos19Page).Assembly.Location,typeof(AocrDocumentoPdfViewModel).Assembly.Location,typeof(SolicitudAOCR).Assembly.Location,typeof(DatosDocumentalesAocrReglas).Assembly.Location});
                    var compilado=provider.CompileAssemblyFromDom(p,generado.GeneratedCode);Assert.IsFalse(compilado.Errors.HasErrors,string.Join("; ",compilado.Errors.Cast<CompilerError>()));
                    var pagina=(Datos19Page)Activator.CreateInstance(compilado.CompiledAssembly.GetType("Datos19Generated.DatosRender"));pagina.Model=model;pagina.Execute();var body=pagina.Output.ToString();pagina.Output.Clear();pagina.Sections["PdfHead"]();
                    Assert.IsFalse(body.Contains("INSPECTOR_NO_ES_RT"));Assert.IsFalse(body.Contains("DIRECCION_ECUADOR_NO_ES_BASE"));Assert.IsFalse(body.Contains("HC-NOIMPRIMIR"));Assert.IsFalse(body.Contains(">Autorizado<"));
                    Assert.AreEqual(1,Regex.Matches(HttpUtility.HtmlDecode(body),Regex.Escape("[X]")).Count,"Se marca exactamente un tipo de trámite.");
                    StringAssert.Contains(body,"RTEAE");
                    if(vista=="AocrReconocimientoPdf") {StringAssert.Contains(body,"DGAC-PRUEBA-026");StringAssert.Contains(body,"02/01/2026");StringAssert.Contains(body,"04/03/2028");Assert.IsTrue(Regex.Matches(body,"06/05/2029").Count>=2);StringAssert.Contains(body,"LEGALECUADOR");StringAssert.Contains(body,"GERENTE");StringAssert.Contains(body,"PERMISO OPERACION DGAC");Assert.IsFalse(body.Contains("CNAC"));}
                    else {
                        Assert.AreEqual(1, Regex.Matches(body, "<td>B737-800</td>").Count);
                        Assert.IsFalse(body.Contains("737-822") || body.Contains("737-812") || body.Contains("A350"));
                        Assert.IsTrue(Regex.IsMatch(body,@"<td>B737-800</td>\s*<td class=""center"">R, NR</td>\s*<td class=""center"">---</td>"));
                        Assert.IsTrue(Regex.IsMatch(body,@"<td>A320</td>\s*<td class=""center"">---</td>\s*<td class=""center"">ET</td>"));
                    }
                    var layout=File.ReadAllText(Path.Combine(root,"CapaPresentacion/Views/Shared/_PdfLayoutDGACAocr.cshtml"));layout=Regex.Replace(layout,@"\A@\{.*?\}","",RegexOptions.Singleline).Replace("@RenderSection(\"PdfHead\", required: false)",pagina.Output.ToString()).Replace("@RenderBody()",body);
                    var output=Path.Combine(root,"output/pdf/observaciones-19");Directory.CreateDirectory(output);var nombre=vista+"_"+tipo;var html=Path.Combine(output,nombre+".html");var pdf=Path.Combine(output,nombre+".pdf");File.WriteAllText(html,layout,Encoding.UTF8);
                    using(var proc=Process.Start(new ProcessStartInfo(Path.Combine(root,"CapaPresentacion/Rotativa/wkhtmltopdf.exe"),"--encoding utf-8 --enable-local-file-access --disable-smart-shrinking --page-size A4 --margin-top 0 --margin-bottom 0 --margin-left 0 --margin-right 0 \""+html+"\" \""+pdf+"\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true})) {var error=proc.StandardError.ReadToEnd();Assert.IsTrue(proc.WaitForExit(30000));Assert.AreEqual(0,proc.ExitCode,error);}
                    if(vista=="AocrReconocimientoPdf") StringAssert.Contains(body,"Otorgado en base al AOC No.");
                    Assert.IsFalse(body.Contains("<div class=\"footerline\">"));
                    Assert.IsFalse(body.Contains("<div class=\"topline\">"));
                    StringAssert.Contains(body, "08/07/2031");
                    Assert.IsTrue(new FileInfo(pdf).Length>1000);
                    ValidarEspacioFirmaYCrearVistaPrevia(pdf, vista, tipo);
                }
            }
        }
    }
}
