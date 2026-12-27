using Microsoft.EntityFrameworkCore;
using DocSigner.Core.Excepciones;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Firmas.Solicitud.BuscarSolicitudUnicaSinDocumento;
using DocSigner.Features.Firmas.Solicitud.BuscarUltimoEstadoSolicitud;
using DocSigner.Infrastructure.AlmacenDocumentos;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.Solicitud.BuscarUltimoEstadoGuidSolicitud;

/// <summary>
/// Busca por <c>IdDependiente</c> la solicitud Firmada o Rechazada de mayor vigencia, con documentos y cliente.
/// Lanza <see cref="NotFoundAppException"/> si no hay resultado.
/// </summary>
public class BuscarUltimoEstadoGuidSolicitudManejador(IFabricaContextoBaseDatos fabricaContexto, IAlmacenDocumentos almacenDocumentos)
{
    private static readonly string[] CodigosEstadoFinal = [CodigosCatalogo.Estados.Firmado, CodigosCatalogo.Estados.Rechazado];

    public async Task<BuscarUltimoEstadoSolicitudRespuestaDto> EjecutarAsync(Guid guid, CancellationToken cancellationToken = default)
    {
        await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        var solicitud = await dbContext.Solicitudes
            .AsNoTracking()
            .Where(s => s.IdDependiente == guid
                && CodigosEstadoFinal.Contains(s.Estado!.Codigo)
                && dbContext.Clientes.Any(c => c.Identificacion == s.Identificacion))
            .OrderByDescending(s => s.FechaVigencia)
            .Select(BuscarSolicitudUnicaSinDocumentoManejador.Proyeccion)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundAppException("No se encontró una solicitud firmada o rechazada con el código indicado.");

        return await BuscarUltimoEstadoSolicitudMapeo.ConstruirAsync(dbContext, almacenDocumentos, solicitud, cancellationToken);
    }
}
