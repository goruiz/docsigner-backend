using Microsoft.EntityFrameworkCore;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.UsuarioPortal.Usuario.ObtenerTodos;

/// <summary>Retorna el catalogo completo de usuarios del portal (DocSigner), excluyendo eliminados logicamente.</summary>
public class ObtenerTodosUsuariosPortalManejador(IFabricaContextoBaseDatos fabricaContexto)
{
    public async Task<IEnumerable<ObtenerTodosUsuariosPortalRespuestaDto>> EjecutarAsync()
    {
        await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        return await dbContext.UsuariosPortal
            .AsNoTracking()
            .Where(u => !u.EsEliminado)
            .Select(u => new ObtenerTodosUsuariosPortalRespuestaDto
            {
                Id = u.Id,
                Nombre = u.Nombre,
                Email = u.Email,
                Rol = u.Rol,
                Activo = u.Activo
            })
            .ToListAsync();
    }
}
