using FluentValidation;
using DocSigner.Features.Firmas.CatalogoCredenciales;
using DocSigner.Features.Firmas.Solicitud.FirmarSolicitud.Infraestructura;
using DocSigner.Core.Excepciones;
using DocSigner.Core.Utilitarios;

namespace DocSigner.Features.Firmas.Solicitud.Eclisoft.SubirImagen;

/// <summary>
/// Genera el QR local a partir
/// del signuuid y lo sube a la solicitud ECLISOFT, expuesto como paso individual.
/// </summary>
public class SubirImagenEclisoftManejador(
    IEclisoftClient eclisoftClient,
    ICatalogoCredencialesQueryService catalogoCredencialesQueryService,
    IValidator<SubirImagenEclisoftSolicitudDto> validador)
{
    private const string IdentificadorSubirImagen = "ECLISOFTSUBIRIMAGEN";

    public async Task<SubirImagenEclisoftRespuestaDto> EjecutarAsync(SubirImagenEclisoftSolicitudDto solicitud, CancellationToken cancellationToken = default)
    {
        var resultado = await validador.ValidateAsync(solicitud, cancellationToken);
        if (!resultado.IsValid)
            throw new ValidacionAppException(resultado.Errors);

        var credencial = await catalogoCredencialesQueryService.BuscarPorIdentificadorAsync(IdentificadorSubirImagen, cancellationToken)
            ?? throw new ReglaNegocioException($"No se encontro la credencial '{IdentificadorSubirImagen}' en el catalogo.");

        var qrBytes = GenerarQrUtilitario.Generar(solicitud.SignUuid);

        var subida = await eclisoftClient.SubirImagenAsync(
            credencial.Url ?? string.Empty,
            solicitud.SignUuid,
            solicitud.Token,
            qrBytes,
            "qr.png",
            cancellationToken);

        return new SubirImagenEclisoftRespuestaDto
        {
            Exitoso = subida.Exitoso,
            Datos = subida.Datos,
            Mensaje = subida.Mensaje
        };
    }
}
