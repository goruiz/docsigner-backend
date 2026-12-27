using Microsoft.EntityFrameworkCore;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.Estado.ObtenerTodosEstados;

/// <summary>Retorna el catálogo completo de estados (DocSigner), excluyendo eliminados lógicamente.</summary>
public class ObtenerTodosEstadosManejador(IFabricaContextoBaseDatos fabricaContexto)
{
    public async Task<IEnumerable<ObtenerTodosEstadosRespuestaDto>> EjecutarAsync()
    {
        await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        return await dbContext.Estados
            .AsNoTracking()
            .Where(e => !e.EsEliminado)
            .Select(e => new ObtenerTodosEstadosRespuestaDto
            {
                Id = e.Id,
                Codigo = e.Codigo,
                Descripcion = e.Descripcion,
                Activo = e.Activo
            })
            .ToListAsync();
    }
}
