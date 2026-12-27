namespace DocSigner.Features.Firmas.Cliente.ObtenerTodosClientes;

public static class ObtenerTodosClientesPuntoEntrada
{
    /// <summary>GET /api/docsigner/cliente - Retorna el catalogo completo de clientes.</summary>
    public static RouteGroupBuilder MapObtenerTodosClientesPuntoEntrada(this RouteGroupBuilder grupo)
    {
        grupo.MapGet("/", async (ObtenerTodosClientesManejador manejador) =>
            Results.Ok(await manejador.EjecutarAsync()))
            .WithName("ObtenerTodosClientes")
            .WithSummary("Obtiene el catalogo completo de clientes (DocSigner).")
            .Produces<List<ObtenerTodosClientesRespuestaDto>>();

        return grupo;
    }
}
