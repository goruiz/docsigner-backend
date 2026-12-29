using System.Net;
using DocSigner.Features.Firmas.Notificaciones.Correo;
using DocSigner.Features.Gestion.Dominio;
using Microsoft.Extensions.Options;

namespace DocSigner.Features.Autenticacion;

/// <summary>Correos de acceso al portal: clave temporal de un usuario nuevo y enlace de recuperación.</summary>
public class CorreosDeAcceso(IServicioCorreo servicioCorreo, IOptions<PortalOpciones> portal)
{
    public Task EnviarClaveTemporalAsync(UsuarioEntidad usuario, string claveTemporal, CancellationToken cancellationToken = default)
    {
        var enlace = portal.Value.Enlace("login");
        var cuerpo =
            "<p>Se creó su cuenta en DocSigner.</p>" +
            $"<p>Usuario: <strong>{Html(usuario.Email)}</strong><br>" +
            $"Clave temporal: <strong style=\"font-family:monospace;font-size:16px\">{Html(claveTemporal)}</strong></p>" +
            "<p>Al ingresar por primera vez el sistema le pedirá cambiarla.</p>" +
            (enlace is null ? "" : $"<p><a href=\"{Html(enlace)}\">Ingresar a DocSigner</a></p>");

        return servicioCorreo.EnviarAsync(
            new MensajeCorreo(usuario.Email, "Su acceso a DocSigner", Plantilla(usuario, cuerpo)), cancellationToken);
    }

    /// <summary>El token viaja en el fragmento (<c>#</c>) para que no quede en los registros del servidor web.</summary>
    public Task EnviarEnlaceRestablecimientoAsync(UsuarioEntidad usuario, string token, TimeSpan vigencia, CancellationToken cancellationToken = default)
    {
        var enlace = portal.Value.Enlace($"restablecer-contrasena#{token}")
            ?? throw new InvalidOperationException("Falta Portal:UrlBase: no se puede armar el enlace de recuperación.");
        var cuerpo =
            "<p>Recibimos una solicitud para restablecer su contraseña de DocSigner.</p>" +
            $"<p><a href=\"{Html(enlace)}\">Crear una contraseña nueva</a></p>" +
            $"<p>El enlace vence en {vigencia.TotalMinutes:0} minutos y sirve una sola vez.</p>" +
            "<p>Si usted no lo solicitó, ignore este correo: su contraseña no cambia.</p>";

        return servicioCorreo.EnviarAsync(
            new MensajeCorreo(usuario.Email, "Restablecer su contraseña de DocSigner", Plantilla(usuario, cuerpo)), cancellationToken);
    }

    private static string Plantilla(UsuarioEntidad usuario, string cuerpo) =>
        $"<div style=\"font-family:Arial,sans-serif;font-size:14px;color:#1f2933\"><p>Hola {Html(usuario.Nombres)}:</p>{cuerpo}</div>";

    private static string Html(string texto) => WebUtility.HtmlEncode(texto);
}
