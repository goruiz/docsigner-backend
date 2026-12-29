using Microsoft.EntityFrameworkCore;
using DocSigner.Features.Firmas.Cliente;
using DocSigner.Features.Firmas.Notificaciones.EnviarNotificacionSolicitud;
using DocSigner.Features.Firmas.Redireccion.EnviarNotificacionCrmEventos;
using DocSigner.Features.Firmas.Redireccion.EnviarRedireccionCrm;
using DocSigner.Features.Firmas.Solicitud.Documento;
using DocSigner.Features.Firmas.Solicitud.Documento.SubirDocumentoGestorDocumental;
using DocSigner.Features.Firmas.Solicitud.FirmarSolicitud.Infraestructura;
using DocSigner.Infrastructure.AlmacenDocumentos;
using DocSigner.Infrastructure.Persistence;
using DocSigner.Core.Utilitarios;
using EntidadFirmaEntidad = DocSigner.Features.Firmas.Entidad.EntidadFirmaEntidad;

namespace DocSigner.Features.Firmas.Solicitud.FirmarSolicitud;

/// <summary>PDF ya firmados y los identificadores con los que se registra la firma, venga del proveedor o de un certificado .p12.</summary>
public sealed record ResultadoFirma(List<byte[]> Archivos, string SignUuid, string DocId);

/// <summary>
/// Todo lo que ocurre una vez firmados los PDF: guarda la solicitud firmada y sus documentos y, sin afectar la firma si fallan,
/// sube al gestor documental, avisa al CRM, envía el correo y notifica a los observadores.
/// Lo comparten la firma con Eclisoft y la firma con certificado .p12.
/// </summary>
public class RegistrarSolicitudFirmadaManejador(
    SubirDocumentoGestorDocumentalManejador subirDocumentoGestorDocumentalManejador,
    EnviarRedireccionCrmManejador enviarRedireccionCrmManejador,
    EnviarNotificacionCrmEventosManejador enviarNotificacionCrmEventosManejador,
    EnviarNotificacionSolicitudManejador enviarNotificacionSolicitudManejador,
    ILogger<RegistrarSolicitudFirmadaManejador> logger,
    IAlmacenDocumentos almacenDocumentos,
    IEnumerable<IObservadorSolicitudFirmada> observadores)
{
    /// <summary>Guarda la firma y ejecuta las integraciones posteriores.</summary>
    /// <param name="dbContext">Contexto con el que se guarda todo.</param>
    /// <param name="entidad">Entidad de firma de la solicitud.</param>
    /// <param name="solicitudEntidad">Solicitud original que se firmó.</param>
    /// <param name="solicitud">Datos del firmante.</param>
    /// <param name="cliente">Cliente asociado a la identificación, si existe.</param>
    /// <param name="resultado">PDF firmados e identificadores.</param>
    /// <param name="intento">Intento de firma externa a cerrar; nulo si la firma se hizo localmente.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    public async Task<SolicitudEntidad> EjecutarAsync(
        BddDocSignerContext dbContext,
        EntidadFirmaEntidad entidad,
        SolicitudEntidad solicitudEntidad,
        FirmarSolicitudSolicitudDto solicitud,
        ClienteEntidad? cliente,
        ResultadoFirma resultado,
        IntentoFirmaEntidad? intento,
        CancellationToken cancellationToken)
    {
        var estadoFirmadoId = await dbContext.ObtenerEstadoIdAsync(CodigosCatalogo.Estados.Firmado, cancellationToken);

        // Marca la solicitud original como ya procesada tras la firma exitosa.
        var solicitudRaiz = await dbContext.Solicitudes
            .FirstOrDefaultAsync(s => s.Id == solicitud.Guid, cancellationToken);
        if (solicitudRaiz is not null)
            solicitudRaiz.SolicitudValida = 1;

        var nuevaSolicitud = new SolicitudEntidad
        {
            Id = Guid.NewGuid(),
            EstadoId = estadoFirmadoId,
            EntidadId = entidad.Id,
            SubEntidadId = solicitudEntidad.SubEntidadId,
            Codigo = solicitud.Codigo,
            IdDependiente = solicitud.Guid,
            Identificacion = solicitud.Identificacion,
            Email = solicitud.Email,
            EmailNotificantes = solicitud.EmailNotificantes,
            Celular = solicitud.Celular ?? string.Empty,
            FechaIngreso = FechaEcuador.Ahora,
            FechaVigencia = FechaEcuador.Ahora.AddMonths(entidad.MesesVigencia),
            IngresoGestorDocumental = solicitud.IngresoGestorDocumental,
            SignUuid = resultado.SignUuid,
            DocId = resultado.DocId,
            UrlFirma = string.Empty,
            MotivoRechazo = string.Empty,
            SolicitudValida = 0,
            Usuario = solicitud.OTP
        };

        // ETAPA 1: Persistencia Base Local Inmediata (Solicitud y Documentos en BD).
        dbContext.Solicitudes.Add(nuevaSolicitud);

        var nombreCliente = cliente is not null
            ? $"{cliente.Nombres} {cliente.ApellidoPaterno} {cliente.ApellidoMaterno}".Trim()
            : string.Empty;

        var documentosNuevos = new List<DocumentoEntidad>();
        for (var i = 0; i < resultado.Archivos.Count; i++)
        {
            var nombreArchivo = ObtenerNombreArchivo(entidad, solicitud, i, resultado.Archivos.Count);

            var documentoNuevo = new DocumentoEntidad
            {
                Id = Guid.NewGuid(),
                SolicitudId = nuevaSolicitud.Id,
                Nombre = nombreArchivo,
                Extension = ".pdf",
                Tipo = "application/pdf",
                FechaCreacion = FechaEcuador.Ahora
            };
            await documentoNuevo.GuardarContenidoAsync(almacenDocumentos, nuevaSolicitud.Id, resultado.Archivos[i], cancellationToken);
            documentosNuevos.Add(documentoNuevo);
        }

        dbContext.Documentos.AddRange(documentosNuevos);
        if (intento is not null)
        {
            intento.ResultadoId = nuevaSolicitud.Id;
            intento.FechaFinalizacion = FechaEcuador.Ahora;
        }
        await using (var transaccion = await dbContext.Database.BeginTransactionAsync(cancellationToken))
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
        }
        TrazaFirma.Nota($"GUARDADO EN BD: nueva solicitud FIRMADA {nuevaSolicitud.Id} (hija de {solicitud.Guid}) con {documentosNuevos.Count} PDF firmado(s). Desde aquí la firma es definitiva.");
        TrazaFirma.Nota("Siguen, sin afectar la firma si fallan: gestor documental, CRM/webhook, correo 'firmado', servicios de Fianzas/Finiquito y observadores.");

        // ETAPA 2: Integracion con Gestor Documental (Aislado y Tolerante a Fallos).
        if (entidad.SubirGestorDocumental == 1)
        {
            for (var i = 0; i < documentosNuevos.Count; i++)
            {
                try
                {
                    var documentoGestor = new SubirDocumentoGestorDocumentalDto
                    {
                        Identificacion = solicitud.Identificacion,
                        Nombre = nombreCliente,
                        Tipo = SubirDocumentoGestorDocumentalManejador.ObtenerTipoDocumento(solicitud.Identificacion),
                        Clase = entidad.Clase,
                        SubClase = entidad.SubClase,
                        TipoDocumento = entidad.TipoDocumento,
                        NombreArchivo = documentosNuevos[i].Nombre,
                        ExtensionArchivo = "pdf",
                        ArchivoBase64 = Convert.ToBase64String(resultado.Archivos[i]),
                        Codigo = solicitud.Codigo,
                        FechaFirma = FechaEcuador.Ahora.ToString("yyyy-MM-dd")
                    };

                    (bool exitoso, string? mensaje) resultadoGestorDocumental = await subirDocumentoGestorDocumentalManejador.EjecutarAsync(
                        entidad, documentoGestor, cancellationToken);

                    if (!resultadoGestorDocumental.exitoso)
                    {
                        logger.LogWarning("Fallo la subida al Gestor Documental para la Solicitud {Guid}: {Mensaje}", nuevaSolicitud.Id, resultadoGestorDocumental.mensaje);
                        continue;
                    }

                    // Marca el ingreso exitoso al Gestor Documental.
                    nuevaSolicitud.IngresoGestorDocumental = 1;
                    nuevaSolicitud.DescripcionIngresoGestorDocumental = resultadoGestorDocumental.mensaje;
                }
                catch (Exception exGestorDocumental)
                {
                    logger.LogError(exGestorDocumental, "Error subiendo al Gestor Documental para la Solicitud {Guid}: {Message}", nuevaSolicitud.Id, exGestorDocumental.Message);
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        // ETAPA 3: Redireccion / Webhook + sincronizacion CRM (Aislado y Tolerante a Fallos).
        try
        {
            await enviarRedireccionCrmManejador.EjecutarParaSolicitudAsync(dbContext, entidad, nuevaSolicitud, CodigosCatalogo.Estados.Firmado, cancellationToken);
        }
        catch (Exception exRedireccion)
        {
            logger.LogError(exRedireccion, "Error en redireccion/webhook para Solicitud {Guid}: {Message}", nuevaSolicitud.Id, exRedireccion.Message);
        }

        // ETAPA 3.1: Notificacion por correo de "firmado exitosamente" (aislada y tolerante a fallos).
        try
        {
            await enviarNotificacionSolicitudManejador.EjecutarAsync(new EnviarNotificacionSolicitudSolicitudDto
            {
                SolicitudId = nuevaSolicitud.Id,
                EntidadId = entidad.Id,
                Identificacion = nuevaSolicitud.Identificacion,
                Email = nuevaSolicitud.Email,
                EmailNotificantes = nuevaSolicitud.EmailNotificantes,
                Codigo = nuevaSolicitud.Codigo,
                UrlFirma = nuevaSolicitud.UrlFirma,
                IdentificadorPlantilla = "PLANTILLACORREOELECTRONICOFIRMADO",
                Archivos = resultado.Archivos
            }, cancellationToken);
        }
        catch (Exception exNotificacion)
        {
            logger.LogError(exNotificacion, "Error enviando notificacion de firma exitosa para Solicitud {Guid}: {Message}", nuevaSolicitud.Id, exNotificacion.Message);
        }

        // ETAPA 4: Servicios satelite especificos por entidad (Aislados y Tolerantes a Fallos).
        try
        {
            if (entidad.Codigo == CodigosCatalogo.Entidades.Fianzas)
                await enviarNotificacionCrmEventosManejador.NotificarGarantesAsync(solicitud.Identificacion, cancellationToken);
            else if (entidad.Codigo == CodigosCatalogo.Entidades.Finiquito)
                await enviarNotificacionCrmEventosManejador.EjecutarFiniquitoAsync(solicitud.Codigo ?? string.Empty, cancellationToken);
        }
        catch (Exception exCrmEventos)
        {
            logger.LogError(exCrmEventos, "Error ejecutando servicios satelite CRM para Solicitud {Guid}: {Message}", nuevaSolicitud.Id, exCrmEventos.Message);
        }

        // ETAPA 5: Observadores de solicitud firmada (aislados y tolerantes a fallos).
        await NotificarObservadoresAsync(new(solicitud.Guid, nuevaSolicitud.Id, entidad.Id, EsReintento: false));

        TrazaFirma.Titulo("FIRMA COMPLETADA", $"Solicitud firmada: {nuevaSolicitud.Id} | signuuid {nuevaSolicitud.SignUuid}");

        return nuevaSolicitud;
    }

    /// <summary>
    /// Notifica a cada <see cref="IObservadorSolicitudFirmada"/> por separado; nunca lanza. Usa
    /// CancellationToken.None porque la firma ya esta confirmada y no debe cortarse si el cliente se desconecta.
    /// </summary>
    public async Task NotificarObservadoresAsync(SolicitudFirmadaEvento evento)
    {
        foreach (var observador in observadores)
        {
            try
            {
                await observador.SolicitudFirmadaAsync(evento, CancellationToken.None);
            }
            catch (Exception exObservador)
            {
                logger.LogError(exObservador,
                    "Error en el observador {Observador} para la Solicitud original {SolicitudOriginalId} (firmada {SolicitudFirmadaId}): {Message}",
                    observador.GetType().Name, evento.SolicitudOriginalId, evento.SolicitudFirmadaId, exObservador.Message);
            }
        }
    }

    /// <summary>
    /// Nombre del archivo firmado: el nombre del documento firmado varia segun el tipo de Entidad.
    /// Con mas de un documento se agrega el sufijo <c>-{numero}</c> (numero desde 1) para que
    /// cada documento tenga un nombre unico en el Gestor Documental (LEMFiles), que reemplaza el archivo con el
    /// mismo nombre. Con un solo documento el nombre no cambia. Documentos Regulatorios conserva su
    /// <c>{contador}</c> original (ya era unico por documento) y no lleva sufijo.
    /// </summary>
    private static string ObtenerNombreArchivo(EntidadFirmaEntidad entidad, FirmarSolicitudSolicitudDto solicitud, int contador, int totalDocumentos)
    {
        var sufijo = totalDocumentos > 1 ? $"-{contador + 1}" : string.Empty;

        if (entidad.Codigo is CodigosCatalogo.Entidades.RolPago or CodigosCatalogo.Entidades.FormularioEmpleados)
            return $"{solicitud.Codigo}{sufijo}";

        if (entidad.Codigo == CodigosCatalogo.Entidades.DocumentosRegulatorios)
        {
            var fecha = FechaEcuador.Ahora.ToString("yyyyMMddHHmmss");
            return $"{solicitud.Identificacion} - {entidad.Descripcion?.ToUpper()} {FechaEcuador.Ahora.Year} - {fecha}{contador}";
        }

        if (entidad.Codigo == CodigosCatalogo.Entidades.Fianzas)
        {
            var fecha = FechaEcuador.Ahora.ToString("dd/MM/yyyy");
            return $"{solicitud.Identificacion} INFORMACION BASICA CLIENTE {fecha}{sufijo}";
        }

        if (entidad.Codigo == CodigosCatalogo.Entidades.Finiquito)
        {
            var fecha = FormatearFecha(FechaEcuador.Ahora);
            return $"{solicitud.Identificacion} - {solicitud.Codigo} - {entidad.Descripcion?.ToUpper()} - {fecha}{sufijo}";
        }

        var fechaDefecto = FormatearFecha(FechaEcuador.Ahora);
        return $"{solicitud.Identificacion} - {entidad.Descripcion?.ToUpper()} - {fechaDefecto}{sufijo}";
    }

    /// <summary>
    /// Retorna "{MES EN ESPANOL} {ANIO}" (ej. "ENERO 2025").
    /// </summary>
    private static string FormatearFecha(DateTime fecha)
    {
        var meses = new[]
        {
            "ENERO", "FEBRERO", "MARZO", "ABRIL", "MAYO", "JUNIO",
            "JULIO", "AGOSTO", "SEPTIEMBRE", "OCTUBRE", "NOVIEMBRE", "DICIEMBRE"
        };

        return $"{meses[fecha.Month - 1]} {fecha.Year}";
    }
}
