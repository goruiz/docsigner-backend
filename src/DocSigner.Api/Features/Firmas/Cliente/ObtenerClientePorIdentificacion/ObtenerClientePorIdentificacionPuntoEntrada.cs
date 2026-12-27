namespace DocSigner.Features.Firmas.Cliente.ObtenerClientePorIdentificacion;

public static class ObtenerClientePorIdentificacionPuntoEntrada
{
    /// <summary>GET /api/docsigner/cliente/{identificacion} - Retorna un cliente por su identificacion.</summary>
    public static RouteGroupBuilder MapObtenerClientePorIdentificacionPuntoEntrada(this RouteGroupBuilder grupo)
    {
        grupo.MapGet("/{identificacion}", async (string identificacion, ObtenerClientePorIdentificacionManejador manejador) =>
            Results.Ok(await manejador.EjecutarAsync(identificacion)))
            .AllowAnonymous()
            .WithName("ObtenerClientePorIdentificacion")
            .WithSummary("Obtiene un cliente del catalogo DocSigner por su identificacion.")
            .Produces<ObtenerClientePorIdentificacionRespuestaDto>()
            .Produces(StatusCodes.Status404NotFound);

        return grupo;
    }
}
