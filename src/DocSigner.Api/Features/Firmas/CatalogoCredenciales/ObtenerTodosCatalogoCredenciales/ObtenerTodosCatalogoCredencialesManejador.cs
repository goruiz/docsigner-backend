using Microsoft.EntityFrameworkCore;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.CatalogoCredenciales.ObtenerTodosCatalogoCredenciales;

/// <summary>
/// Lista todas las credenciales no eliminadas. No incluye <c>Token</c>, <c>Token2</c>,
/// <c>Contrasena</c> ni <c>Otp</c> (datos sensibles) en el listado; usar
/// <c>ObtenerCatalogoCredencialPorId</c> para obtenerlos.
/// </summary>
public class ObtenerTodosCatalogoCredencialesManejador(IFabricaContextoBaseDatos fabricaContexto)
{
    public async Task<List<ObtenerTodosCatalogoCredencialesRespuestaDto>> EjecutarAsync()
    {
        await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        return await dbContext.CatalogoCredenciales
            .AsNoTracking()
            .Where(c => !c.EsEliminado)
            .Select(c => new ObtenerTodosCatalogoCredencialesRespuestaDto
            {
                Id = c.Id,
                Identificador = c.Identificador,
                Entorno = c.Entorno,
                Activo = c.Activo
            })
            .ToListAsync();
    }
}
