using Microsoft.EntityFrameworkCore;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.Tipo.ObtenerTodosTipos;

/// <summary>Retorna el catalogo completo de tipos (DocSigner), excluyendo eliminados logicamente.</summary>
public class ObtenerTodosTiposManejador(IFabricaContextoBaseDatos fabricaContexto)
{
    public async Task<IEnumerable<ObtenerTodosTiposRespuestaDto>> EjecutarAsync()
    {
        await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        return await dbContext.Tipos
            .AsNoTracking()
            .Where(t => !t.EsEliminado)
            .Select(t => new ObtenerTodosTiposRespuestaDto
            {
                Id = t.Id,
                Codigo = t.Codigo,
                Descripcion = t.Descripcion,
                Activo = t.Activo
            })
            .ToListAsync();
    }
}
