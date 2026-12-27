using Microsoft.EntityFrameworkCore;
using DocSigner.Features.FirmaMasiva.Configuracion;
using DocSigner.Infrastructure.Persistence;
using DocSigner.Core.Excepciones;

namespace DocSigner.Features.FirmaMasiva.CargaEnvio.Entrada;

/// <summary>
/// Obtiene el resumen de la carpeta única de entrada de una entidad.
/// </summary>
public sealed class ObtenerEntradaFirmaMasivaManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    IConfiguracionFirmaMasiva configuracionFirmaMasiva)
{
    /// <summary>
    /// Cuenta los PDFs directos de la carpeta IN sin modificar el filesystem.
    /// </summary>
    public async Task<ObtenerEntradaFirmaMasivaRespuestaDto> EjecutarAsync(Guid entidadId)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var existe = await db.EntidadesFirma
            .AsNoTracking()
            .AnyAsync(entidad => entidad.Id == entidadId && !entidad.EsEliminado);
        if (!existe)
            throw new NotFoundAppException("EntidadFirma", entidadId);

        var rutaEntrada = await configuracionFirmaMasiva.ObtenerRutaEntradaAsync(entidadId);
        var carpetaEntrada = await configuracionFirmaMasiva.ObtenerCarpetaEntradaAsync(entidadId);
        var fechas = Directory.EnumerateFiles(carpetaEntrada)
            .Where(ruta => string.Equals(
                Path.GetExtension(ruta), ".pdf", StringComparison.OrdinalIgnoreCase))
            .Select(File.GetLastWriteTime)
            .ToList();

        return new ObtenerEntradaFirmaMasivaRespuestaDto
        {
            RutaEntrada = rutaEntrada,
            CantidadPdf = fechas.Count,
            FechaModificacion = fechas.Count == 0 ? null : fechas.Max()
        };
    }
}
