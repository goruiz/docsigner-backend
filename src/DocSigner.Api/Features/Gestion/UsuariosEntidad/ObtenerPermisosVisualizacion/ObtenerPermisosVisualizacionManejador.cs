using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.UsuariosEntidad.ObtenerPermisosVisualizacion;

/// <summary>Catálogo de permisos de visualización ordenado por id.</summary>
public class ObtenerPermisosVisualizacionManejador(IFabricaContextoBaseDatos fabricaContexto)
{
    public async Task<List<PermisoVisualizacionRespuestaDto>> EjecutarAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        return await db.PermisosVisualizacion.AsNoTracking()
            .OrderBy(p => p.Id)
            .Select(p => new PermisoVisualizacionRespuestaDto { Id = p.Id, Descripcion = p.Descripcion })
            .ToListAsync(cancellationToken);
    }
}
