namespace DocSigner.Features.Firmas.Tipo.ObtenerTodosTipos;

public static class ObtenerTodosTiposPuntoEntrada
{
    /// <summary>GET /api/docsigner/tipo — Retorna el catalogo completo de tipos.</summary>
    public static RouteGroupBuilder MapObtenerTodosTiposPuntoEntrada(this RouteGroupBuilder grupo)
    {
        grupo.MapGet("/", async (ObtenerTodosTiposManejador manejador) =>
            Results.Ok(await manejador.EjecutarAsync()))
            .WithName("ObtenerTodosTipos")
            .WithSummary("Obtiene el catalogo completo de tipos (DocSigner).")
            .Produces<List<ObtenerTodosTiposRespuestaDto>>();

        return grupo;
    }
}
