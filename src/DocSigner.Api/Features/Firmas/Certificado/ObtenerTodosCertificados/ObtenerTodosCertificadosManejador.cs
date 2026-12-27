using Microsoft.EntityFrameworkCore;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.Certificado.ObtenerTodosCertificados;

/// <summary>
/// Lista todos los certificados no eliminados. No incluye <c>Clave</c> ni <c>Archivo</c>
/// (datos sensibles) en el listado; usar <c>ObtenerCertificadoPorId</c> para obtenerlos.
/// </summary>
public class ObtenerTodosCertificadosManejador(IFabricaContextoBaseDatos fabricaContexto)
{
    public async Task<List<ObtenerTodosCertificadosRespuestaDto>> EjecutarAsync()
    {
        await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        return await dbContext.Certificados
            .AsNoTracking()
            .Where(c => !c.EsEliminado)
            .Select(c => new ObtenerTodosCertificadosRespuestaDto
            {
                Id = c.Id,
                Nombre = c.Nombre,
                Acronimo = c.Acronimo,
                Activo = c.Activo
            })
            .ToListAsync();
    }
}
