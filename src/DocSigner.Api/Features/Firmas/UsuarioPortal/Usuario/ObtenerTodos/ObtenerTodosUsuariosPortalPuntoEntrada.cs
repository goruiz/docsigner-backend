namespace DocSigner.Features.Firmas.UsuarioPortal.Usuario.ObtenerTodos;

public static class ObtenerTodosUsuariosPortalPuntoEntrada
{
    /// <summary>GET /api/docsigner/usuario-portal — Retorna el catalogo completo de usuarios del portal.</summary>
    public static RouteGroupBuilder MapObtenerTodosUsuariosPortalPuntoEntrada(this RouteGroupBuilder grupo)
    {
        grupo.MapGet("/", async (ObtenerTodosUsuariosPortalManejador manejador) =>
            Results.Ok(await manejador.EjecutarAsync()))
            .WithName("ObtenerTodosUsuariosPortal")
            .WithSummary("Obtiene el catalogo completo de usuarios del portal administrativo (DocSigner).")
            .Produces<List<ObtenerTodosUsuariosPortalRespuestaDto>>();

        return grupo;
    }
}
