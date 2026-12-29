using System.Security.Claims;
using DocSigner.Features.Autenticacion;

namespace DocSigner.Features.Firmas.Turnos;

/// <summary>Firma por turnos (<c>/api/docsigner/firma-turnos</c>, solo administradores).</summary>
public static class FirmaTurnosPuntoEntrada
{
    public static RouteGroupBuilder MapFirmaTurnosPuntoEntrada(this RouteGroupBuilder grupo)
    {
        grupo.MapPost("/", async (CrearFirmaTurnosDto datos, CrearFirmaTurnosManejador manejador, CancellationToken ct) =>
            {
                var creada = await manejador.EjecutarAsync(datos, ct);
                return Results.Created($"/api/docsigner/firma-turnos/{creada.Id}", creada);
            })
            .WithName("CrearFirmaTurnos")
            .WithSummary("Envía documentos a varios firmantes que firman en orden.");

        grupo.MapGet("/", async (int? pagina, int? tamanoPagina, ClaimsPrincipal sesion, ConsultarFirmaTurnosManejador manejador, CancellationToken ct) =>
                Results.Ok(await manejador.EjecutarAsync(sesion.ObtenerUsuarioEntidadId(), pagina ?? 1, tamanoPagina ?? 10, ct)))
            .WithName("ConsultarFirmaTurnos")
            .WithSummary("Envíos por turnos del usuario de la sesión, con el avance de cada firmante.");

        grupo.MapPost("/{id:guid}/reenviar", async (Guid id, ClaimsPrincipal sesion, ConsultarFirmaTurnosManejador consulta,
                AvanzarTurnoManejador avanzar, CancellationToken ct) =>
            {
                await consulta.ComprobarPropiaAsync(sesion.ObtenerUsuarioEntidadId(), id, ct);
                await avanzar.EjecutarAsync(id, reenviar: true, ct);
                return Results.NoContent();
            })
            .WithName("ReenviarFirmaTurnos")
            .WithSummary("Reenvía el enlace al firmante en turno o, si ya firmaron todos, reintenta el cierre (sello y documento final).");

        return grupo;
    }
}
