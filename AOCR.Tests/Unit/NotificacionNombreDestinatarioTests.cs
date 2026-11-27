using System.Reflection;
using CapaModelo;
using CapaNegocio.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AOCR.Tests.Unit
{
    [TestClass]
    public class NotificacionNombreDestinatarioTests
    {
        [DataTestMethod]
        [DataRow("SANDRA", "VERA", "SANDRA VERA")]
        [DataRow("SANDRA VERA", "VERA", "SANDRA VERA")]
        [DataRow("Sandra Vera", "VERA", "Sandra Vera")]
        [DataRow(null, null, "Usuario AOCR")]
        public void Saludo_UsaNombreSinLoginNiApellidoDuplicado(string nombre, string apellido, string esperado)
        {
            var usuario = new Usuario
            {
                CodigoUsuario = "SVERA", NombreUsuario = "SVERA",
                NombreCompleto = nombre, ApellidoUsuario = apellido
            };
            var metodo = typeof(NotificacionDestinatarioPolicyService).GetMethod(
                "ConstruirNombreUsuario", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.AreEqual(esperado, metodo.Invoke(null, new object[] { usuario }));
        }
    }
}
