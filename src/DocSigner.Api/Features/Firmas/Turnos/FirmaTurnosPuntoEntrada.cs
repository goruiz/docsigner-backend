using System.Security.Claims;
using DocSigner.Core.Excepciones;
using DocSigner.Features.Autenticacion;

namespace DocSigner.Features.Firmas.Turnos;

/// <summary>
/// Firma masiva (<c>/api/docsigner/firma-turnos</c>). Cualquier usuario con sesión crea y consulta los envíos propios;
/// el administrador consulta además los de todos.
/// </summary>
public static class FirmaTurnosPuntoEntrada
{
    public static IEndpointRouteBuilder MapFirmaTurnos(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/api/docsigner/firma-turnos").WithTags("DocSigner - Firma masiva").RequireAuthorization();

        grupo.MapPost("/", async (CrearFirmaTurnosDto datos, ClaimsPrincipal sesion, CrearFirmaTurnosManejador manejador, CancellationToken ct) =>
            {
                // El certificado de la empresa firma en su nombre: solo lo usa un administrador.
                if (!sesion.EsAdministrador() && !string.IsNullOrWhiteSpace(datos.CertificadoAcronimo))
                    throw new ReglaNegocioException("Solo un administrador puede agregar la firma de la empresa.");

                var creada = await manejador.EjecutarAsync(datos, ct);
                return Results.Created($"/api/docsigner/firma-turnos/{creada.Id}", creada);
            })
            .WithName("CrearFirmaTurnos")
            .WithSummary("Envía documentos a varios firmantes que firman en orden.");

        grupo.MapGet("/", async (int? usuarioId, int? pagina, int? tamanoPagina, ClaimsPrincipal sesion,
                ConsultarFirmaTurnosManejador manejador, CancellationToken ct) =>
            {
                var propio = sesion.ObtenerUsuarioEntidadId();
                if (usuarioId is not null && usuarioId != propio && !sesion.EsAdministrador())
                    return Results.Forbid();

                return Results.Ok(await manejador.EnviosAsync(usuarioId ?? propio, pagina ?? 1, tamanoPagina ?? 10, ct));
            })
            .WithName("ConsultarFirmaTurnos")
            .WithSummary("Envíos de un usuario (por defecto, el de la sesión).");

        grupo.MapGet("/usuarios", async (int? pagina, int? tamanoPagina, ConsultarFirmaTurnosManejador manejador, CancellationToken ct) =>
                Results.Ok(await manejador.UsuariosAsync(pagina ?? 1, tamanoPagina ?? 10, ct)))
            .RequireAuthorization(Sesion.PoliticaAdministrador)
            .WithName("ConsultarUsuariosFirmaTurnos")
            .WithSummary("Usuarios del portal con el resumen de sus envíos.");

        grupo.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal sesion, ConsultarFirmaTurnosManejador manejador, CancellationToken ct) =>
                Results.Ok(await manejador.DetalleAsync(Consultante(sesion), id, ct)))
            .WithName("ObtenerFirmaTurnos")
            .WithSummary("Un envío con el avance de cada firmante.");

        grupo.MapGet("/{id:guid}/documentos", async (Guid id, ClaimsPrincipal sesion, ConsultarFirmaTurnosManejador manejador, CancellationToken ct) =>
                Results.Ok(await manejador.DocumentosAsync(Consultante(sesion), id, ct)))
            .WithName("DocumentosFirmaTurnos")
            .WithSummary("PDF finales (base64) de un envío completado.");

        grupo.MapPost("/{id:guid}/reenviar", async (Guid id, ClaimsPrincipal sesion, ConsultarFirmaTurnosManejador consulta,
                AvanzarTurnoManejador avanzar, CancellationToken ct) =>
            {
                await consulta.ComprobarAccesoAsync(Consultante(sesion), id, ct);
                await avanzar.EjecutarAsync(id, reenviar: true, ct);
                return Results.NoContent();
            })
            .WithName("ReenviarFirmaTurnos")
            .WithSummary("Reenvía el enlace al firmante en turno o, si ya firmaron todos, reintenta el cierre (sello y documento final).");

        return app;
    }

    private static Consultante Consultante(ClaimsPrincipal sesion) => new(sesion.ObtenerUsuarioEntidadId(), sesion.EsAdministrador());
}
