using Microsoft.EntityFrameworkCore;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.CatalogoCredenciales;

/// <inheritdoc cref="ICatalogoCredencialesQueryService"/>
public class CatalogoCredencialesQueryService(IFabricaContextoBaseDatos fabricaContexto) : ICatalogoCredencialesQueryService
{
    public async Task<CatalogoCredencialEntidad?> BuscarPorIdentificadorAsync(string identificador, CancellationToken cancellationToken = default)
    {
        var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        return await dbContext.CatalogoCredenciales
            .Where(c => c.Identificador == identificador && c.Activo && !c.EsEliminado)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
