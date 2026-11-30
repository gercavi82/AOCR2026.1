using System;
using System.Collections.Generic;
using System.Configuration;
using Npgsql;

namespace CapaDatos.DAOs
{
    public sealed class SoporteFinancieroRegistro
    {
        public long Id { get; set; }
        public string Tipo { get; set; }
        public string Ruta { get; set; }
        public string Nombre { get; set; }
    }

    public sealed class SoporteFinancieroDAO
    {
        public List<SoporteFinancieroRegistro> Listar(int ordenId)
        {
            using (var cn = new NpgsqlConnection(ConfigurationManager.ConnectionStrings["AOCRConnection"].ConnectionString))
            {
                cn.Open();
                using (var existe = new NpgsqlCommand("SELECT to_regclass('public.aocr_or_soporte_financiero') IS NOT NULL", cn))
                    if (!(bool)existe.ExecuteScalar()) return new List<SoporteFinancieroRegistro>();
                using (var cmd = new NpgsqlCommand(@"SELECT DISTINCT ON (tipo) id, tipo, ruta, nombre_original
                    FROM public.aocr_or_soporte_financiero WHERE orden_id=@orden ORDER BY tipo,id DESC", cn))
                {
                    cmd.Parameters.AddWithValue("orden", ordenId);
                    var lista = new List<SoporteFinancieroRegistro>();
                    using (var r = cmd.ExecuteReader())
                        while (r.Read()) lista.Add(new SoporteFinancieroRegistro
                        { Id = r.GetInt64(0), Tipo = r.GetString(1), Ruta = r.GetString(2), Nombre = r.GetString(3) });
                    return lista;
                }
            }
        }

        public void RegistrarPar(int ordenId, string rutaFactura, string nombreFactura, string hashFactura,
            string rutaDe, string nombreDe, string hashDe, int usuarioId)
        {
            using (var cn = new NpgsqlConnection(ConfigurationManager.ConnectionStrings["AOCRConnection"].ConnectionString))
            {
                cn.Open();
                using (var tx = cn.BeginTransaction())
                {
                    using (var cmd = new NpgsqlCommand(@"INSERT INTO public.aocr_or_soporte_financiero
                        (orden_id,tipo,ruta,nombre_original,hash_sha256,usuario_id) VALUES
                        (@orden,'FACTURA',@factura,@nombreFactura,@hashFactura,@usuario),
                        (@orden,'COMPROBANTE_DE',@de,@nombreDe,@hashDe,@usuario)", cn, tx))
                    {
                        cmd.Parameters.AddWithValue("orden", ordenId);
                        cmd.Parameters.AddWithValue("factura", rutaFactura);
                        cmd.Parameters.AddWithValue("nombreFactura", nombreFactura);
                        cmd.Parameters.AddWithValue("hashFactura", hashFactura);
                        cmd.Parameters.AddWithValue("de", rutaDe);
                        cmd.Parameters.AddWithValue("nombreDe", nombreDe);
                        cmd.Parameters.AddWithValue("hashDe", hashDe);
                        cmd.Parameters.AddWithValue("usuario", usuarioId);
                        cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
            }
        }
    }
}
