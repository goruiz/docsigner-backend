using Microsoft.EntityFrameworkCore;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.UsuarioPortal.Menu.ObtenerTodos;

/// <summary>Retorna el catalogo completo de opciones de menu (DocSigner), excluyendo eliminadas logicamente.</summary>
public class ObtenerTodosMenusManejador(IFabricaContextoBaseDatos fabricaContexto)
{
    public async Task<IEnumerable<ObtenerTodosMenusRespuestaDto>> EjecutarAsync()
    {
        await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        return await dbContext.Menus
            .AsNoTracking()
            .Where(m => !m.EsEliminado)
            .OrderBy(m => m.Orden)
            .Select(m => new ObtenerTodosMenusRespuestaDto
            {
                Id = m.Id,
                Acronimo = m.Acronimo,
                Descripcion = m.Descripcion,
                Icono = m.Icono,
                Ruta = m.Ruta,
                Orden = m.Orden
            })
            .ToListAsync();
    }
}
