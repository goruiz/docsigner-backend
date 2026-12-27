using Microsoft.EntityFrameworkCore;
using DocSigner.Infrastructure.Persistence;
using DocSigner.Core.Excepciones;

namespace DocSigner.Features.Firmas.Certificado.ObtenerCertificadoPorId;

public class ObtenerCertificadoPorIdManejador(IFabricaContextoBaseDatos fabricaContexto)
{
    public async Task<ObtenerCertificadoPorIdRespuestaDto> EjecutarAsync(Guid id)
    {
        await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        var certificado = await dbContext.Certificados
            .AsNoTracking()
            .Where(c => c.Id == id && !c.EsEliminado)
            .Select(c => new ObtenerCertificadoPorIdRespuestaDto
            {
                Id = c.Id,
                Nombre = c.Nombre,
                Clave = c.Clave,
                Acronimo = c.Acronimo,
                Archivo = c.Archivo,
                Activo = c.Activo
            })
            .FirstOrDefaultAsync();

        if (certificado is null)
            throw new NotFoundAppException("Certificado", id);

        return certificado;
    }
}
