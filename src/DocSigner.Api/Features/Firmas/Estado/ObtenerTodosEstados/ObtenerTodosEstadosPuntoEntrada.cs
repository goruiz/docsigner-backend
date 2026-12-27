namespace DocSigner.Features.Firmas.Estado.ObtenerTodosEstados;

public static class ObtenerTodosEstadosPuntoEntrada
{
    /// <summary>GET /api/docsigner/estado — Retorna el catálogo completo de estados.</summary>
    public static RouteGroupBuilder MapObtenerTodosEstadosPuntoEntrada(this RouteGroupBuilder grupo)
    {
        grupo.MapGet("/", async (ObtenerTodosEstadosManejador manejador) =>
            Results.Ok(await manejador.EjecutarAsync()))
            .WithName("ObtenerTodosEstados")
            .WithSummary("Obtiene el catálogo completo de estados (DocSigner).")
            .Produces<List<ObtenerTodosEstadosRespuestaDto>>();

        return grupo;
    }
}
