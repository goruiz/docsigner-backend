namespace DocSigner.Features.Firmas.UsuarioPortal.Menu.ObtenerTodos;

public static class ObtenerTodosMenusPuntoEntrada
{
    /// <summary>GET /api/docsigner/menu — Retorna el catalogo completo de opciones de menu del portal.</summary>
    public static RouteGroupBuilder MapObtenerTodosMenusPuntoEntrada(this RouteGroupBuilder grupo)
    {
        grupo.MapGet("/", async (ObtenerTodosMenusManejador manejador) =>
            Results.Ok(await manejador.EjecutarAsync()))
            .WithName("ObtenerTodosMenus")
            .WithSummary("Obtiene el catalogo completo de opciones de menu del portal administrativo (DocSigner).")
            .Produces<List<ObtenerTodosMenusRespuestaDto>>();

        return grupo;
    }
}
