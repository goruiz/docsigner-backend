using DocSigner.Core.Excepciones;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Firmas.FirmaP12;
using DocSigner.Features.Firmas.Solicitud.FirmarSolicitud;
using DocSigner.Features.Firmas.Solicitud.FirmarSolicitud.Infraestructura;
using DocSigner.Infrastructure.AlmacenDocumentos;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Firmas.FirmaPublica;

/// <summary>
/// Firma desde la página pública con el certificado .p12 del propio firmante. La firma se calcula aquí (no interviene Eclisoft ni el OTP:
/// la posesión del certificado y su clave identifica al firmante) y el archivo y la clave se descartan al terminar.
/// </summary>
public class FirmarFirmaPublicaP12Manejador(
    IFabricaContextoBaseDatos fabricaContexto,
    ResolverFirmaPublicaManejador resolver,
    ValidadorCertificadoP12 validador,
    RegistrarSolicitudFirmadaManejador registrar,
    IAlmacenDocumentos almacenDocumentos)
{
    public async Task<FirmaPublicaResultadoDto> EjecutarAsync(
        Guid guid, byte[] certificado, string clave, bool aceptaTerminos, CancellationToken cancellationToken = default)
    {
        TrazaFirma.Titulo($"FIRMA CON .p12 - INICIO (solicitud {guid})",
            $"Archivo recibido: {TrazaFirma.Tamano(certificado.Length)} | aceptó los términos: {(aceptaTerminos ? "sí" : "no")} | la clave no se imprime");
        try
        {
            return await FirmarAsync(guid, certificado, clave, aceptaTerminos, cancellationToken);
        }
        catch (Exception excepcion)
        {
            TrazaFirma.Titulo("FIRMA CON .p12 - FALLÓ", $"{excepcion.GetType().Name}: {excepcion.Message}");
            throw;
        }
    }

    private async Task<FirmaPublicaResultadoDto> FirmarAsync(
        Guid guid, byte[] certificado, string clave, bool aceptaTerminos, CancellationToken cancellationToken)
    {
        if (!aceptaTerminos)
            throw new ValidacionAppException("Debe confirmar que revisó el documento para poder firmar.");

        ContextoFirmaPublica contexto;
        await using (var db = await fabricaContexto.CrearDbContextDocSignerAsync())
            contexto = await resolver.EjecutarAsync(db, guid, cancellationToken);

        // Reintento tras perder la respuesta: ya está firmada y se informa el resultado previo.
        TrazaFirma.Nota($"PASO 1 - Solicitud encontrada: estado {contexto.Estado} | identificación {contexto.Raiz.Identificacion} | admite .p12: {(contexto.PermiteFirmaP12 ? "sí" : "no")}");
        if (contexto.Estado == EstadoFirmaPublica.Firmada)
        {
            TrazaFirma.Nota("Ya estaba firmada: no se firma de nuevo.");
            return Resultado(contexto.Efectiva.FechaIngreso);
        }
        if (contexto.Estado != EstadoFirmaPublica.Pendiente)
            throw new ReglaNegocioException(ResolverFirmaPublicaManejador.MensajeNoDisponible(contexto.Estado));
        if (!contexto.PermiteFirmaP12)
            throw new ReglaNegocioException("Esta solicitud no admite la firma con certificado .p12.");

        using var firmante = validador.Validar(certificado, clave, contexto.Raiz.Identificacion);
        TrazaFirma.Nota($"PASO 2 - Certificado ACEPTADO: {firmante.Nombre}");
        TrazaFirma.Nota($"         emisor: {firmante.Certificado.Issuer}");
        TrazaFirma.Nota($"         vigente del {firmante.Certificado.NotBefore:dd/MM/yyyy} al {firmante.Certificado.NotAfter:dd/MM/yyyy} | huella {firmante.Certificado.Thumbprint}");

        // Mismo bloqueo que la firma con Eclisoft: no pueden firmarse a la vez.
        await using var control = await ControlIntentoFirma.AdquirirAsync(fabricaContexto, "Solicitud", guid, cancellationToken);
        await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        var actual = await resolver.EjecutarAsync(dbContext, guid, cancellationToken);
        if (actual.Estado == EstadoFirmaPublica.Firmada)
            return Resultado(actual.Efectiva.FechaIngreso);
        if (actual.Estado != EstadoFirmaPublica.Pendiente)
            throw new ReglaNegocioException(ResolverFirmaPublicaManejador.MensajeNoDisponible(actual.Estado));

        // Un intento con Eclisoft sin resultado conocido se concilia antes de firmar de otra forma.
        await ControlIntentoFirma.VerificarAsync(dbContext, "Solicitud", guid, null, cancellationToken);

        var entidad = await dbContext.EntidadesFirma.FirstAsync(e => e.Id == actual.Raiz.EntidadId, cancellationToken);
        var original = await dbContext.Solicitudes
            .Where(s => s.IdDependiente == guid && s.Identificacion == actual.Raiz.Identificacion && s.EntidadId == entidad.Id
                && FechaEcuador.Ahora <= s.FechaVigencia)
            .OrderByDescending(s => s.FechaVigencia)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundAppException("Solicitud", guid);

        var documentos = await dbContext.Documentos.Where(d => d.SolicitudId == original.Id).ToListAsync(cancellationToken);
        var contenidos = await DocumentosFirmaUtilitario.LeerDocumentosAsync(documentos, almacenDocumentos, cancellationToken);

        // Se firman todos antes de guardar nada: un PDF que no se pueda firmar no deja la solicitud a medias.
        var firmados = new List<byte[]>(documentos.Count);
        TrazaFirma.Nota($"PASO 3 - PDF leídos para firmar: {documentos.Count}");
        foreach (var documento in documentos)
        {
            var firmado = await FirmadorPdfP12.FirmarAsync(contenidos[documento.Id], firmante, entidad.PosicionFirma, FechaEcuador.Ahora);
            TrazaFirma.Nota($"PASO 4 - '{documento.Nombre}' firmado: {TrazaFirma.Tamano(contenidos[documento.Id].Length)} -> {TrazaFirma.Tamano(firmado.Length)}");

            // Antes de guardar se comprueba la firma recién hecha: una firma que no verifica no se da por buena.
            var (valida, detalle) = FirmadorPdfP12.Verificar(firmado);
            TrazaFirma.Nota($"PASO 5 - Verificación: FIRMA {(valida ? "VÁLIDA" : "INVÁLIDA")} ({detalle})");
            if (!valida)
                throw new ReglaNegocioException("La firma generada no superó la verificación; no se guardó nada.");

            firmados.Add(firmado);
        }

        var datos = FirmarFirmaPublicaManejador.ConstruirSolicitudFirma(actual, new FirmarFirmaPublicaSolicitudDto { AceptaTerminos = true });
        datos.OTP = null;

        // En una firma local no hay identificador de proveedor: la huella del certificado deja constancia de con cuál se firmó.
        var resultado = new ResultadoFirma(firmados, "P12-" + firmante.Certificado.Thumbprint, string.Empty);
        var firmada = await registrar.EjecutarAsync(dbContext, entidad, original, datos, actual.Cliente, resultado, intento: null, cancellationToken);

        TrazaFirma.Titulo("FIRMA CON .p12 - COMPLETADA Y GUARDADA",
            $"Solicitud firmada: {firmada.Id}", $"Marca en la base: {firmada.SignUuid}");
        return Resultado(firmada.FechaIngreso);
    }

    private static FirmaPublicaResultadoDto Resultado(DateTime fecha) => new()
    {
        Estado = EstadoFirmaPublica.Firmada,
        FechaResultado = fecha,
        Mensaje = "El documento fue firmado correctamente."
    };
}
