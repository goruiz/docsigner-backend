using Microsoft.EntityFrameworkCore;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.Aplicacion.ObtenerTodosAplicaciones;

/// <summary>Retorna el catálogo completo de aplicaciones (DocSigner), excluyendo eliminadas lógicamente.</summary>
public class ObtenerTodosAplicacionesManejador(IFabricaContextoBaseDatos fabricaContexto)
{
    public async Task<IEnumerable<ObtenerTodosAplicacionesRespuestaDto>> EjecutarAsync()
    {
        await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        return await dbContext.Aplicaciones
            .AsNoTracking()
            .Where(a => !a.EsEliminado)
            .Select(a => new ObtenerTodosAplicacionesRespuestaDto
            {
                Id = a.Id,
                Descripcion = a.Descripcion,
                UrlRedireccion = a.UrlRedireccion,
                Metodos = a.Metodos,
                Activo = a.Activo
            })
            .ToListAsync();
    }
}
