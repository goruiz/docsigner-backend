using Microsoft.EntityFrameworkCore;
using DocSigner.Features.Firmas.Solicitud.BuscarSolicitudUnicaSinDocumento;
using DocSigner.Features.Firmas.Solicitud.Documento.DescargarDocumento;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.Solicitud.BuscarSolicitudUnica;

/// <summary>
/// Busca por <c>IdDependiente</c> la solicitud vigente y agrega sus documentos activos como lista de cadenas Base64
/// (reutiliza <see cref="BuscarSolicitudUnicaSinDocumentoManejador"/> y <see cref="DescargarDocumentoManejador"/>).
/// Lanza <c>NotFoundAppException</c> si no existe ninguna solicitud.
/// </summary>
public class BuscarSolicitudUnicaManejador(
    BuscarSolicitudUnicaSinDocumentoManejador manejadorSinDocumento,
    IFabricaContextoBaseDatos fabricaContexto,
    DescargarDocumentoManejador manejadorDescarga)
{
    public async Task<BuscarSolicitudUnicaRespuestaDto> EjecutarAsync(Guid guid, CancellationToken cancellationToken = default)
    {
        var solicitud = await manejadorSinDocumento.EjecutarAsync(guid, cancellationToken);

        await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        var idsDocumentos = await dbContext.Documentos
            .AsNoTracking()
            .Where(d => d.SolicitudId == solicitud.Id && d.Activo)
            .OrderByDescending(d => d.FechaCreacion)
            .Select(d => d.Id)
            .ToListAsync(cancellationToken);

        var documentos = new List<string>();
        foreach (var id in idsDocumentos)
        {
            var (contenido, _, _) = await manejadorDescarga.EjecutarAsync(id);
            if (contenido is not null)
                documentos.Add(Convert.ToBase64String(contenido));
        }

        return new BuscarSolicitudUnicaRespuestaDto { Solicitud = solicitud, Documentos = documentos };
    }
}
