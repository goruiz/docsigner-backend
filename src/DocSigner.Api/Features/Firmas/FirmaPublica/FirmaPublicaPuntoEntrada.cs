using System.Security.Cryptography;
using DocSigner.Core.Excepciones;
using DocSigner.Features.Firmas.Turnos;
using Microsoft.AspNetCore.Mvc;

namespace DocSigner.Features.Firmas.FirmaPublica;

/// <summary>
/// Endpoints anónimos de la página pública de firma (<c>/api/docsigner/firma-publica/{id}</c>). El firmante se identifica
/// únicamente por el Guid de su enlace. Complementan (sin sustituir) los endpoints de solicitud, que exponen más datos.
/// </summary>
public static class FirmaPublicaPuntoEntrada
{
    /// <summary>Política de límite de intentos de la firma con .p12 (por dirección IP).</summary>
    public const string LimiteFirmaP12 = "firma-p12";

    private const long TamanoMaximoCertificado = 50 * 1024;
    private const long TamanoMaximoPeticion = 64 * 1024;

    public static RouteGroupBuilder MapFirmaPublicaPuntoEntrada(this RouteGroupBuilder grupo)
    {
        grupo.MapGet("/{id:guid}", async (Guid id, ConsultarFirmaPublicaManejador manejador, FirmaPublicaTurnoManejador turnos, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(await turnos.EsTurnoAsync(id, ct)
                    ? await turnos.ConsultarAsync(id, ct)
                    : await manejador.EjecutarAsync(id, ct));
            })
            .AllowAnonymous()
            .WithName("ConsultarFirmaPublica")
            .WithSummary("Estado y datos mínimos (enmascarados) de la solicitud para la página pública de firma.")
            .Produces<FirmaPublicaDto>()
            .Produces(StatusCodes.Status404NotFound);

        grupo.MapGet("/{id:guid}/documentos/{documentoId:guid}", async (Guid id, Guid documentoId, bool? descargar, DescargarDocumentoFirmaPublicaManejador manejador,
                FirmaPublicaTurnoManejador turnos, HttpContext http, CancellationToken ct) =>
            {
                var (contenido, nombre) = await turnos.EsTurnoAsync(id, ct)
                    ? await turnos.DocumentoAsync(id, documentoId, ct)
                    : await manejador.EjecutarAsync(id, documentoId, ct);
                http.Response.Headers.CacheControl = "no-store";
                // Sin nombre de archivo el navegador lo muestra en línea (visor embebido); con descargar=true se fuerza la descarga.
                return descargar == true
                    ? Results.File(contenido, "application/pdf", nombre)
                    : Results.File(contenido, "application/pdf");
            })
            .AllowAnonymous()
            .WithName("DescargarDocumentoFirmaPublica")
            .WithSummary("PDF de un documento de la solicitud (en línea, o como descarga con ?descargar=true).")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .Produces(StatusCodes.Status404NotFound);

        grupo.MapPost("/{id:guid}/firmar", async (Guid id, FirmarFirmaPublicaSolicitudDto cuerpo, FirmarFirmaPublicaManejador manejador, FirmaPublicaTurnoManejador turnos, CancellationToken ct) =>
                Results.Ok(await turnos.EsTurnoAsync(id, ct)
                    ? await turnos.FirmarAsync(id, cuerpo, ct)
                    : await manejador.EjecutarAsync(id, cuerpo, ct)))
            .AllowAnonymous()
            .WithName("FirmarFirmaPublica")
            .WithSummary("Firma la solicitud del enlace. 400 si no es firmable o falta aceptación/OTP, 404 si no existe, 503 si hay una firma en curso.")
            .Produces<FirmaPublicaResultadoDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status503ServiceUnavailable);

        grupo.MapPost("/{id:guid}/firmar-p12", async (Guid id, IFormFile certificado, [FromForm] string? clave, [FromForm] bool aceptaTerminos,
                FirmarFirmaPublicaP12Manejador manejador, CancellationToken ct) =>
            {
                if (certificado.Length is 0 or > TamanoMaximoCertificado)
                    throw new ValidacionAppException("El archivo está vacío o es demasiado grande para ser un certificado .p12.");

                var contenido = new byte[certificado.Length];
                try
                {
                    await using (var origen = certificado.OpenReadStream())
                        await origen.ReadExactlyAsync(contenido, ct);
                    return Results.Ok(await manejador.EjecutarAsync(id, contenido, clave ?? string.Empty, aceptaTerminos, ct));
                }
                finally
                {
                    // El certificado del firmante no se guarda: se borra de memoria al terminar.
                    CryptographicOperations.ZeroMemory(contenido);
                }
            })
            .AllowAnonymous()
            // No hay cookies de por medio (el enlace es la credencial), así que no aplica el token antifalsificación.
            .DisableAntiforgery()
            // Por debajo del umbral en memoria de ASP.NET (64 KB): el archivo no llega a escribirse en disco.
            .WithMetadata(new RequestSizeLimitAttribute(TamanoMaximoPeticion))
            .RequireRateLimiting(LimiteFirmaP12)
            .WithName("FirmarFirmaPublicaP12")
            .WithSummary("Firma la solicitud del enlace con el certificado .p12 del firmante (multipart: certificado, clave, aceptaTerminos). El archivo y la clave no se guardan.")
            .Produces<FirmaPublicaResultadoDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status429TooManyRequests)
            .Produces(StatusCodes.Status503ServiceUnavailable);

        grupo.MapPost("/{id:guid}/rechazar", async (Guid id, RechazarFirmaPublicaSolicitudDto cuerpo, RechazarFirmaPublicaManejador manejador, FirmaPublicaTurnoManejador turnos, CancellationToken ct) =>
                Results.Ok(await turnos.EsTurnoAsync(id, ct)
                    ? await turnos.RechazarAsync(id, cuerpo, ct)
                    : await manejador.EjecutarAsync(id, cuerpo, ct)))
            .AllowAnonymous()
            .WithName("RechazarFirmaPublica")
            .WithSummary("Rechaza la solicitud del enlace indicando el motivo (máx. 300 caracteres).")
            .Produces<FirmaPublicaResultadoDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

        return grupo;
    }
}
