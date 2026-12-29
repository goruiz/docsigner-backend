using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using DocSigner.Features.Firmas.Notificaciones.Correo;

namespace DocSigner.Tests.Infra;

/// <summary>Guarda los correos en memoria: ninguna prueba sale a un servidor SMTP real.</summary>
public sealed class CorreoFalso : IServicioCorreo
{
    public ConcurrentQueue<MensajeCorreo> Enviados { get; } = new();

    /// <summary>Con <c>true</c>, todo envío falla como si el servidor no respondiera.</summary>
    public bool Falla { get; set; }

    public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken cancellationToken = default)
    {
        if (Falla) throw new InvalidOperationException("Sin servidor de correo.");
        Enviados.Enqueue(mensaje);
        return Task.CompletedTask;
    }

    /// <summary>Espera el correo número <paramref name="cantidad"/> (algunos se envían en segundo plano).</summary>
    public async Task<MensajeCorreo> EsperarAsync(int cantidad = 1)
    {
        for (var i = 0; i < 200 && Enviados.Count < cantidad; i++)
            await Task.Delay(25);
        return Enviados.ElementAt(cantidad - 1);
    }

    public static string ClaveTemporal(MensajeCorreo mensaje) =>
        WebUtility.HtmlDecode(Regex.Match(mensaje.CuerpoHtml, "Clave temporal: <strong[^>]*>([^<]+)<").Groups[1].Value);

    public static string TokenRestablecimiento(MensajeCorreo mensaje) =>
        Regex.Match(mensaje.CuerpoHtml, "restablecer-contrasena#([^\"]+)\"").Groups[1].Value;
}
