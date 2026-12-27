using DocSigner.Features.Firmas.Solicitud.BuscarUltimoEstadoSolicitud;

namespace DocSigner.Features.Firmas.Solicitud.BuscarUltimoEstadoGuidSolicitud;

public static class BuscarUltimoEstadoGuidSolicitudPuntoEntrada
{
    /// <summary>GET /api/docsigner/solicitud/ultimo-estado/{guid} - Última solicitud firmada o rechazada de un IdDependiente.</summary>
    public static RouteGroupBuilder MapBuscarUltimoEstadoGuidSolicitudPuntoEntrada(this RouteGroupBuilder grupo)
    {
        grupo.MapGet("/ultimo-estado/{guid:guid}", async (Guid guid, BuscarUltimoEstadoGuidSolicitudManejador manejador, CancellationToken cancellationToken) =>
                Results.Ok(await manejador.EjecutarAsync(guid, cancellationToken)))
            .AllowAnonymous()
            .WithName("BuscarUltimoEstadoGuidSolicitud")
            .WithSummary("Busca la última solicitud firmada o rechazada por guid dependiente.")
            .Produces<BuscarUltimoEstadoSolicitudRespuestaDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        return grupo;
    }
}
