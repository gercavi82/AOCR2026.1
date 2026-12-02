using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using CapaModelo;

namespace CapaNegocio.Helpers
{
    public static class TiposAeronaveCondicionesHelper
    {
        public static List<string> ObtenerTipos(IEnumerable<string> modelos,
            IEnumerable<OperacionEstacionDocumentalAocr> estaciones = null)
        {
            var autorizaciones = (estaciones ?? Enumerable.Empty<OperacionEstacionDocumentalAocr>())
                .Where(estacion => estacion != null && estacion.EquiposVuelo != null).ToList();
            return (modelos ?? Enumerable.Empty<string>())
                .Select(NormalizarModelo)
                .Where(modelo => !string.IsNullOrWhiteSpace(modelo))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(modelo => autorizaciones.Count == 0 || autorizaciones.Any(estacion => estacion.AutorizaEquipo(modelo)))
                .ToList();
        }

        private static string NormalizarModelo(string modelo)
        {
            var texto = Regex.Replace(WebUtility.HtmlDecode(modelo ?? string.Empty), @"\s+", " ").Trim();
            // En CL, las variantes 737-8xx se presentan como el tipo B737-800.
            // No agrupar 737-8 (MAX), 737-900 ni otros tipos de aeronave.
            return Regex.IsMatch(texto, @"^(?:BOEING\s*)?B?\s*737\s*-\s*8[0-9A-Z]{2}$", RegexOptions.IgnoreCase)
                ? "B737-800"
                : texto;
        }
    }
}
