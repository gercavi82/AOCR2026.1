using System.Collections.Generic;
using System.Reflection;
using System.Web;
using CapaPresentacion.Controllers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AOCR.Tests.Unit
{
    [TestClass]
    public class LvNavegacionTests
    {
        [DataTestMethod]
        [DataRow("/aocr/Detalle/AOCR003?estacionId=2", "2")]
        [DataRow("/aocr/Detalle/AOCR003?estacionId=2&estacionId=2", "2")]
        [DataRow("/aocr/Detalle/AOCR003?estacionId=2#lv", "3")]
        public void FinalizarLv_ConservaUnaSolaEstacion(string url, string estacion)
        {
            var metodo = typeof(InspeccionController).GetMethod("CombinarParametrosNavegacion", BindingFlags.NonPublic | BindingFlags.Static);
            var destino = (string)metodo.Invoke(null, new object[] { url,
                new Dictionary<string, string> { { "estacionId", estacion }, { "lvAutoFlow", "sign" } } });
            var consulta = HttpUtility.ParseQueryString(destino.Split('?')[1].Split('#')[0]);
            Assert.AreEqual(estacion, consulta["estacionId"]);
            Assert.AreEqual(1, consulta.GetValues("estacionId").Length);
            Assert.AreEqual("sign", consulta["lvAutoFlow"]);
            if (url.Contains("#lv")) Assert.IsTrue(destino.EndsWith("#lv"));
        }
    }
}
