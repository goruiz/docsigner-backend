using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using DocSigner.Features.Firmas.CatalogoCredenciales;
using DocSigner.Features.Firmas.Notificaciones.Correo;
using DocSigner.Core.Utilitarios;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.Notificaciones.EnviarNotificacionSolicitud;

/// <summary>
/// Envia los correos de solicitud, firma, rechazo y notificacion.
/// El firmante y los notificantes reciben mensajes separados con sus respectivas plantillas;
/// solamente el correo de firma exitosa al firmante incluye documentos adjuntos.
/// EjecutarAsync registra los errores sin interrumpir el flujo que origina la notificacion.
/// </summary>
public partial class EnviarNotificacionSolicitudManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    ICatalogoCredencialesQueryService catalogoCredencialesQueryService,
    IServicioCorreo servicioCorreo,
    ILogger<EnviarNotificacionSolicitudManejador> logger) : IEnvioNotificacionSolicitud
{
    /// <summary>La línea de la plantilla que muestra el código de la solicitud.</summary>
    [GeneratedRegex(@"(<br\s*/?>\s*)?Referencia:\s*\[USUARIO\]", RegexOptions.IgnoreCase)]
    private static partial Regex PatronReferencia();

    /// <summary>Intenta enviar la notificacion sin interrumpir el flujo que la origina.</summary>
    public async Task EjecutarAsync(EnviarNotificacionSolicitudSolicitudDto solicitud, CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"[CORREO-DEBUG] >>> Notificacion solicitud={solicitud.SolicitudId} plantilla={solicitud.IdentificadorPlantilla} email='{solicitud.Email}' notificantes='{solicitud.EmailNotificantes}' archivos={solicitud.Archivos?.Count ?? 0}");
        try
        {
            await EnviarConConfirmacionAsync(solicitud, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo enviar la notificacion por correo de la solicitud {SolicitudId}.", solicitud.SolicitudId);
        }
    }

/// <summary>Envia mensajes separados al firmante y a los notificantes; propaga los errores de configuracion o de SMTP.</summary>
public async Task EnviarConConfirmacionAsync(EnviarNotificacionSolicitudSolicitudDto solicitud, CancellationToken cancellationToken = default)
{
    await EnviarCorreoAsync(solicitud, solicitud.Email, solicitud.IdentificadorPlantilla, solicitud.Archivos, cancellationToken);

    if (!string.IsNullOrWhiteSpace(solicitud.EmailNotificantes?.Replace(",", string.Empty)))
    {
        var plantillaNotificantes = solicitud.IdentificadorPlantilla switch
        {
            "PLANTILLACORREOELECTRONICOSOLICITUD" => "PLANTILLACORREOELECTRONICONOTIFICANTES",
            "PLANTILLACORREOELECTRONICOFIRMADO" => "PLANTILLACORREOELECTRONICONOTIFICANTESEXITO",
            _ => throw new InvalidOperationException($"La plantilla '{solicitud.IdentificadorPlantilla}' no tiene una notificacion separada para responsables.")
        };

        await EnviarCorreoAsync(solicitud, solicitud.EmailNotificantes, plantillaNotificantes, null, cancellationToken);
    }
}

private async Task EnviarCorreoAsync(EnviarNotificacionSolicitudSolicitudDto solicitud, string destinatario, string identificadorPlantilla, List<byte[]>? archivos, CancellationToken cancellationToken)
{
    Console.WriteLine($"[CORREO-DEBUG] Buscando plantilla '{identificadorPlantilla}' para destinatario '{destinatario}'...");
    var plantilla = await catalogoCredencialesQueryService.BuscarPorIdentificadorAsync(identificadorPlantilla, cancellationToken);
    Console.WriteLine($"[CORREO-DEBUG] Plantilla encontrada={plantilla is not null}, HTML={(plantilla?.PlantillaHtml?.Length ?? 0)} chars");

    if (plantilla?.PlantillaHtml is null)
    {
        throw new InvalidOperationException($"No se puede enviar la notificacion de la solicitud {solicitud.SolicitudId}: falta la plantilla '{identificadorPlantilla}'.");
    }

    await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

    var entidad = await dbContext.EntidadesFirma
        .AsNoTracking()
        .FirstOrDefaultAsync(e => e.Id == solicitud.EntidadId, cancellationToken);

    if (entidad is null)
        throw new InvalidOperationException($"No se encontro la entidad {solicitud.EntidadId} para la solicitud {solicitud.SolicitudId}.");

    var cliente = await dbContext.Clientes
        .AsNoTracking()
        .FirstOrDefaultAsync(c => c.Identificacion == solicitud.Identificacion && !c.EsEliminado, cancellationToken);

    var nombreCompleto = $"{cliente?.Nombres} {cliente?.ApellidoPaterno} {cliente?.ApellidoMaterno}".Trim();
    var nombreNormalizado = nombreCompleto.ToUpperInvariant().Replace("...", string.Empty);

    var (textoContenido, asunto) = identificadorPlantilla switch
    {
        "PLANTILLACORREOELECTRONICOSOLICITUD" => (entidad.TextoContenido, $"SOLICITUD DE FIRMA {nombreNormalizado}"),
        "PLANTILLACORREOELECTRONICOFIRMADO" => (entidad.TextoAceptacion, $"FIRMADO EXITOSAMENTE {nombreNormalizado}"),
        "PLANTILLACORREOELECTRONICORECHAZADO" => (entidad.TextoRechazo, $"RECHAZADO {nombreCompleto}"),
        "PLANTILLACORREOELECTRONICONOTIFICANTES" => (entidad.TextoContenido, $"NOTIFICACIÓN {nombreNormalizado}"),
        "PLANTILLACORREOELECTRONICONOTIFICANTESEXITO" => (entidad.TextoContenido, $"CONFIRMACIÓN DE FIRMA {nombreNormalizado}"),
        _ => throw new InvalidOperationException($"El tipo de correo de la plantilla '{identificadorPlantilla}' no esta soportado.")
    };

    var contenido = (textoContenido ?? string.Empty)
        .Replace("[NOMBRECLIENTE]", nombreNormalizado)
        .Replace("[ENTIDAD]", entidad.Descripcion);

    // Los correos de firma masiva no muestran el código de la solicitud.
    var esMasiva = await EsFirmaMasivaAsync(dbContext, solicitud.SolicitudId, cancellationToken);
    var html = esMasiva ? PatronReferencia().Replace(plantilla.PlantillaHtml, string.Empty) : plantilla.PlantillaHtml;

    var cuerpo = html
        .Replace("[NOMBRECLIENTE]", nombreCompleto.ToUpperInvariant().Replace("...", string.Empty))
        .Replace("[ENTIDAD]", entidad.Descripcion)
        .Replace("[DETALLE]", contenido)
        .Replace("[LINK]", solicitud.UrlFirma)
        .Replace("[EMAIL]", destinatario)
        .Replace("[EMAILSOLICITANTE]", destinatario)
        .Replace("[USUARIO]", esMasiva ? string.Empty : solicitud.Codigo ?? string.Empty);

    List<AdjuntoCorreo>? adjuntos = null;
    if (identificadorPlantilla == "PLANTILLACORREOELECTRONICOFIRMADO" && archivos is not null)
    {
        adjuntos = archivos
            .Select((archivo, indice) => new AdjuntoCorreo($"{solicitud.Identificacion} - {entidad.Descripcion}{indice + 1}.pdf", archivo))
            .ToList();
    }

    await servicioCorreo.EnviarAsync(new MensajeCorreo(destinatario, asunto, cuerpo, adjuntos), cancellationToken);
}

/// <summary>El identificador puede ser el de la solicitud maestra, el de una hija suya o el de un firmante.</summary>
private static async Task<bool> EsFirmaMasivaAsync(BddDocSignerContext db, Guid solicitudId, CancellationToken cancellationToken) =>
    await db.Solicitudes.AnyAsync(s => s.Id == solicitudId && s.Tipo!.Codigo == CodigosCatalogo.Tipos.Maestra, cancellationToken)
    || await db.SolicitudesDetalle.AnyAsync(d => d.Id == solicitudId && d.Solicitud!.Tipo!.Codigo == CodigosCatalogo.Tipos.Maestra, cancellationToken);
}
