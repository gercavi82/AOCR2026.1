using System;
using System.Collections.Generic;
using System.Linq;
using CapaDatos.DAOs;
using CapaDatos.Entidades;
using CapaModelo;

namespace CapaNegocio.Services
{
    public class NotificacionDestinatarioPolicyService
    {
        public const string GrupoOperadorSolicitante = "OPERADOR_SOLICITANTE";
        public const string GrupoRepresentanteTecnico = "REPRESENTANTE_TECNICO";
        public const string GrupoInspectorAsignado = "INSPECTOR_ASIGNADO";
        public const string GrupoCoordinacionInspeccion = "COORDINACION_INSPECCION";
        public const string GrupoCoordinacionLegal = "COORDINACION_LEGAL";
        public const string GrupoDireccionFinal = "DIRECCION_FINAL";
        public const string GrupoDcav = "DCAV";
        public const string GrupoDireccionJefaturaRevisionInforme = "DIRECCION_JEFATURA_REVISION_INFORME";
        public const string GrupoFinanciero = "FINANCIERO";

        private readonly ILoggingService _logger;

        public NotificacionDestinatarioPolicyService()
        {
            _logger = LoggingServiceFactory.Create();
        }

        public List<NotificacionDestinatario> ResolverDestinatarios(
            SolicitudAOCR solicitud,
            Inspeccion inspeccion,
            params string[] grupos)
        {
            var destinatarios = new Dictionary<string, NotificacionDestinatario>(StringComparer.OrdinalIgnoreCase);

            if (solicitud == null || grupos == null || grupos.Length == 0)
            {
                return destinatarios.Values.ToList();
            }

            foreach (var grupo in grupos.Where(g => !string.IsNullOrWhiteSpace(g)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                switch ((grupo ?? string.Empty).Trim().ToUpperInvariant())
                {
                    case GrupoOperadorSolicitante:
                        AgregarCorreo(destinatarios, solicitud.Email, solicitud.NombreOperador ?? solicitud.RazonSocial);
                        break;

                    case GrupoRepresentanteTecnico:
                        // La fuente autoritativa es el usuario propietario activo de la solicitud.
                        // Los correos persistidos en la solicitud pueden pertenecer a quien la
                        // creó o administró previamente y no deben desplazar al RT autenticable.
                        if (!AgregarUsuarioActivo(destinatarios, solicitud.CodigoUsuario))
                        {
                            AgregarCorreo(
                                destinatarios,
                                !string.IsNullOrWhiteSpace(solicitud.CorreoRepresentanteTecnico)
                                    ? solicitud.CorreoRepresentanteTecnico
                                    : solicitud.Email,
                                solicitud.RepresentanteLegal);
                        }
                        break;

                    case GrupoInspectorAsignado:
                        AgregarUsuario(destinatarios, solicitud.CodigoTecnico);
                        AgregarInspectorRt(destinatarios, solicitud.TecnicoResponsableCedula);
                        AgregarInspectorRt(destinatarios, solicitud.InspectorApoyoCedula);
                        if (inspeccion != null)
                        {
                            AgregarUsuario(destinatarios, inspeccion.CodigoInspector);
                        }
                        break;

                    case GrupoCoordinacionInspeccion:
                        AgregarUsuariosPorRol(destinatarios,
                            "CoordinadorInspecciones",
                            "Coordinador",
                            "Coordinacion",
                            "JefaturaTecnica",
                            "Administrador");
                        AgregarCorreosInstitucionales(destinatarios, CorreoInstitucionalService.CoordinadorAocr);
                        break;

                    case GrupoCoordinacionLegal:
                        AgregarUsuariosPorRol(destinatarios,
                            "CoordinacionLegal",
                            "CoordinadorLegal",
                            "Administrador");
                        break;

                    case GrupoDcav:
                        AgregarUsuariosPorRol(destinatarios, "DIRCAV", "DCAV", "DirectorCertificacionesDcav");
                        break;

                    case GrupoDireccionFinal:
                        AgregarUsuariosPorRol(destinatarios,
                            "Direccion",
                            "DirectorGeneral",
                            "JefaturaTecnica",
                            "Administrador");
                        break;

                    case GrupoDireccionJefaturaRevisionInforme:
                        AgregarUsuariosPorRol(destinatarios,
                            "DIRDAC",
                            "Direccion",
                            "DirectorGeneral",
                            "Director",
                            "JefaturaTecnica",
                            "Jefe");
                        break;

                    case GrupoFinanciero:
                        AgregarUsuariosPorRol(destinatarios,
                            "Financiero",
                            "CoordinadorFinanciero",
                            "DirectorFinanciero",
                            "Administrador");
                        break;
                }
            }

            return destinatarios.Values.ToList();
        }

        public List<NotificacionDestinatario> ResolverDestinatarios(
            OrdenRecaudacion orden,
            params string[] grupos)
        {
            var destinatarios = new Dictionary<string, NotificacionDestinatario>(StringComparer.OrdinalIgnoreCase);

            if (orden == null || grupos == null || grupos.Length == 0)
            {
                return destinatarios.Values.ToList();
            }

            foreach (var grupo in grupos.Where(g => !string.IsNullOrWhiteSpace(g)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                switch ((grupo ?? string.Empty).Trim().ToUpperInvariant())
                {
                    case GrupoOperadorSolicitante:
                        AgregarCorreo(destinatarios, orden.Correo, orden.NombreContribuyente ?? orden.Compania);
                        break;

                    case GrupoRepresentanteTecnico:
                        if (orden.CodigoSolicitud.GetValueOrDefault() > 0)
                        {
                            var solicitudRt = new SolicitudAOCRDAO().ObtenerPorId(orden.CodigoSolicitud.Value);
                            if (solicitudRt != null) AgregarUsuarioActivo(destinatarios, solicitudRt.CodigoUsuario);
                        }
                        break;

                    case GrupoFinanciero:
                        AgregarUsuariosPorRol(destinatarios,
                            "Financiero",
                            "CoordinadorFinanciero",
                            "DirectorFinanciero",
                            "Administrador");
                        break;
                }
            }

            return destinatarios.Values.ToList();
        }

        private void AgregarUsuariosPorRol(IDictionary<string, NotificacionDestinatario> destinatarios, params string[] roles)
        {
            if (roles == null)
            {
                return;
            }

            foreach (var rol in roles.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var usuarios = UsuarioDAO.ListarPorRol(rol) ?? new List<Usuario>();
                    foreach (var usuario in usuarios)
                    {
                        AgregarCorreo(destinatarios, usuario != null ? usuario.Email : null, ConstruirNombreUsuario(usuario));
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning("NotificacionDestinatarioPolicyService.AgregarUsuariosPorRol(" + rol + "): " + ex.Message);
                }
            }
        }

        private void AgregarUsuario(IDictionary<string, NotificacionDestinatario> destinatarios, int? idUsuario)
        {
            if (!idUsuario.HasValue || idUsuario.Value <= 0)
            {
                return;
            }

            try
            {
                var usuario = UsuarioDAO.ObtenerPorId(idUsuario.Value);
                if (usuario != null)
                {
                    AgregarCorreo(destinatarios, usuario.Email, ConstruirNombreUsuario(usuario));
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("NotificacionDestinatarioPolicyService.AgregarUsuario: " + ex.Message);
            }
        }

        private bool AgregarUsuarioActivo(IDictionary<string, NotificacionDestinatario> destinatarios, int? idUsuario)
        {
            if (!idUsuario.HasValue || idUsuario.Value <= 0)
            {
                return false;
            }

            try
            {
                var usuario = UsuarioDAO.ObtenerPorId(idUsuario.Value);
                if (usuario == null || !usuario.Activo || string.IsNullOrWhiteSpace(usuario.Email))
                {
                    return false;
                }

                AgregarCorreo(destinatarios, usuario.Email, ConstruirNombreUsuario(usuario));
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("NotificacionDestinatarioPolicyService.AgregarUsuarioActivo: " + ex.Message);
                return false;
            }
        }

        private void AgregarInspectorRt(IDictionary<string, NotificacionDestinatario> destinatarios, string codigoUsuario)
        {
            if (string.IsNullOrWhiteSpace(codigoUsuario))
            {
                return;
            }

            try
            {
                var registro = new UsuarioInternoRTDAO().ResolverDestinatarioAsignacionPorCodigoUsuario(codigoUsuario);
                if (registro != null)
                {
                    AgregarCorreo(destinatarios, registro.CorreoInstitucional, registro.NombreVisual);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("NotificacionDestinatarioPolicyService.AgregarInspectorRt: " + ex.Message);
            }
        }

        private void AgregarCorreosInstitucionales(IDictionary<string, NotificacionDestinatario> destinatarios, string codigoArea)
        {
            if (string.IsNullOrWhiteSpace(codigoArea))
            {
                return;
            }

            try
            {
                var destinatariosInstitucionales = new CorreoInstitucionalService().ObtenerDestinatariosPorArea(codigoArea);
                if (destinatariosInstitucionales == null)
                {
                    return;
                }

                foreach (var correo in destinatariosInstitucionales.ObtenerTodosLosCorreos())
                {
                    AgregarCorreo(destinatarios, correo, destinatariosInstitucionales.NombreArea);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("NotificacionDestinatarioPolicyService.AgregarCorreosInstitucionales(" + codigoArea + "): " + ex.Message);
            }
        }

        private static void AgregarCorreo(IDictionary<string, NotificacionDestinatario> destinatarios, string email, string nombre)
        {
            var correo = (email ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(correo))
            {
                return;
            }

            if (!destinatarios.ContainsKey(correo))
            {
                destinatarios[correo] = new NotificacionDestinatario
                {
                    Email = correo,
                    Nombre = string.IsNullOrWhiteSpace(nombre) ? "Usuario AOCR" : nombre.Trim()
                };
            }
        }

        private static string ConstruirNombreUsuario(Usuario usuario)
        {
            if (usuario == null)
            {
                return "Usuario AOCR";
            }

            var nombre = (usuario.NombreCompleto ?? string.Empty).Trim();
            var apellido = (usuario.ApellidoUsuario ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(nombre)
                && !string.Equals((usuario.NombreUsuario ?? string.Empty).Trim(),
                    (usuario.CodigoUsuario ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase))
                nombre = (usuario.NombreUsuario ?? string.Empty).Trim();

            if (!string.IsNullOrWhiteSpace(apellido)
                && !string.Equals(nombre, apellido, StringComparison.OrdinalIgnoreCase)
                && !nombre.EndsWith(" " + apellido, StringComparison.OrdinalIgnoreCase))
                nombre = (nombre + " " + apellido).Trim();

            return string.IsNullOrWhiteSpace(nombre) ? "Usuario AOCR" : nombre;
        }
    }

    public class NotificacionDestinatario
    {
        public string Email { get; set; }
        public string Nombre { get; set; }
    }
}
