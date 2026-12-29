using DocSigner.Core.Utilitarios;
using DocSigner.Features.Firmas.Notificaciones.EnviarNotificacionSolicitud;
using DocSigner.Features.Firmas.Solicitud;
using DocSigner.Features.Firmas.Solicitud.Documento;
using DocSigner.Features.Firmas.Solicitud.FirmarSolicitud.Infraestructura;
using DocSigner.Infrastructure.AlmacenDocumentos;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Firmas.Turnos;

/// <summary>
/// Mueve la cadena al paso que corresponde: entrega al siguiente firmante el PDF con las firmas anteriores y le avisa,
/// o, si ya firmaron todos, aplica el sello de la empresa y publica el documento final. Se puede llamar varias veces.
/// </summary>
public class AvanzarTurnoManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    EnviarNotificacionSolicitudManejador notificaciones,
    SelloEmpresaManejador sello,
    IAlmacenDocumentos almacenDocumentos,
    ILogger<AvanzarTurnoManejador> logger)
{
    private const string PlantillaFirmado = "PLANTILLACORREOELECTRONICOFIRMADO";

    /// <summary>Versión para después de firmar: la firma ya está guardada, así que un fallo aquí solo se registra.</summary>
    public async Task IntentarAsync(Guid maestraId)
    {
        try
        {
            await EjecutarAsync(maestraId, reenviar: false, CancellationToken.None);
        }
        catch (Exception excepcion)
        {
            logger.LogError(excepcion, "No se pudo avanzar la solicitud por turnos {SolicitudId}.", maestraId);
        }
    }

    /// <param name="maestraId">Solicitud maestra.</param>
    /// <param name="reenviar">Vuelve a enviar el correo al firmante en turno aunque ya se le haya enviado.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    public async Task EjecutarAsync(Guid maestraId, bool reenviar, CancellationToken cancellationToken)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        // El bloqueo evita que dos peticiones entreguen o cierren la misma cadena a la vez (solo con base relacional).
        await using var control = db.Database.IsRelational()
            ? await ControlIntentoFirma.AdquirirAsync(fabricaContexto, "Turnos", maestraId, cancellationToken)
            : null;

        var cadena = await CadenaTurnos.CargarAsync(db, maestraId, cancellationToken);
        if (cadena.Estado == EstadoCadena.EnCurso && cadena.Actual is { } actual)
        {
            var entregado = await EntregarDocumentosAsync(db, cadena, actual, cancellationToken);
            if (entregado || reenviar)
                await AvisarAsync(cadena, actual, reenviar, cancellationToken);
        }
        else if (cadena.Estado == EstadoCadena.PorCerrar)
        {
            await CerrarAsync(db, cadena, cancellationToken);
        }
    }

    /// <summary>Deja en el firmante en turno los PDF a firmar. Devuelve <c>false</c> si ya los tenía.</summary>
    private async Task<bool> EntregarDocumentosAsync(BddDocSignerContext db, CadenaTurnos cadena, Turno actual, CancellationToken cancellationToken)
    {
        var existentes = await db.Documentos.Where(d => d.SolicitudDetalleId == actual.Original.Id).ToListAsync(cancellationToken);
        var anterior = cadena.UltimaFirma;
        // Una copia previa a la última firma (cadenas creadas por la API masiva) no sirve: le faltaría esa firma.
        if (existentes.Count > 0 && (anterior is null || existentes.All(d => d.FechaCreacion >= anterior.FechaIngreso)))
            return false;

        var origen = await LeerAsync(db, anterior, cadena.Maestra.Id, cancellationToken);
        db.Documentos.RemoveRange(existentes);

        var fecha = FechaEcuador.Ahora;
        foreach (var (nombre, contenido) in origen)
        {
            var documento = NuevoDocumento(nombre, fecha);
            documento.SolicitudDetalleId = actual.Original.Id;
            await documento.GuardarContenidoAsync(almacenDocumentos, actual.Original.Id, contenido, cancellationToken);
            db.Documentos.Add(documento);
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>PDF de la última firma o, si nadie ha firmado, los originales de la maestra. Siempre en el mismo orden.</summary>
    private async Task<List<(string Nombre, byte[] Contenido)>> LeerAsync(
        BddDocSignerContext db, SolicitudDetalleEntidad firma, Guid maestraId, CancellationToken cancellationToken)
    {
        var consulta = db.Documentos.AsNoTracking();
        consulta = firma is null
            ? consulta.Where(d => d.SolicitudId == maestraId)
            : consulta.Where(d => d.SolicitudDetalleId == firma.Id);
        var documentos = (await consulta.ToListAsync(cancellationToken))
            // Por longitud y luego por texto: el documento 10 queda después del 9.
            .OrderBy(d => d.Nombre.Length).ThenBy(d => d.Nombre, StringComparer.Ordinal)
            .ToList();

        var contenidos = await DocumentosFirmaUtilitario.LeerDocumentosAsync(documentos, almacenDocumentos, cancellationToken);
        return documentos.Select(d => (d.Nombre, contenidos[d.Id])).ToList();
    }

    private static DocumentoEntidad NuevoDocumento(string nombre, DateTime fecha) => new()
    {
        Id = Guid.NewGuid(), Nombre = nombre, Extension = ".pdf", Tipo = "application/pdf", Activo = true, FechaCreacion = fecha
    };

    private async Task AvisarAsync(CadenaTurnos cadena, Turno turno, bool exigirEnvio, CancellationToken cancellationToken)
    {
        var correo = new EnviarNotificacionSolicitudSolicitudDto
        {
            SolicitudId = turno.Original.Id,
            EntidadId = cadena.Maestra.EntidadId,
            Identificacion = turno.Original.Identificacion,
            Email = turno.Original.Email,
            Codigo = cadena.Maestra.Codigo,
            UrlFirma = turno.Original.UrlFirma ?? string.Empty
        };

        // Al reenviar a mano el usuario debe enterarse si el correo no salió.
        if (exigirEnvio)
            await notificaciones.EnviarConConfirmacionAsync(correo, cancellationToken);
        else
            await notificaciones.EjecutarAsync(correo, cancellationToken);
    }

    private async Task CerrarAsync(BddDocSignerContext db, CadenaTurnos cadena, CancellationToken cancellationToken)
    {
        var maestra = cadena.Maestra;
        var documentos = await LeerAsync(db, cadena.UltimaFirma, maestra.Id, cancellationToken);
        var finales = documentos.Select(d => d.Contenido).ToList();
        var conSello = maestra.FirmarP12 == 1;
        if (conSello)
            finales = await sello.SellarAsync(finales, maestra.FirmanteFirmarP12, cancellationToken);

        var fecha = FechaEcuador.Ahora;
        var cierre = CrearCierre(maestra, await db.ObtenerEstadoIdAsync(CodigosCatalogo.Estados.Firmado, cancellationToken), fecha);
        db.Solicitudes.Add(cierre);
        for (var i = 0; i < finales.Count; i++)
        {
            var documento = NuevoDocumento(documentos[i].Nombre, fecha);
            documento.SolicitudId = cierre.Id;
            await documento.GuardarContenidoAsync(almacenDocumentos, cierre.Id, finales[i], cancellationToken);
            db.Documentos.Add(documento);
        }

        maestra.SolicitudValida = 1;
        await db.SaveChangesAsync(cancellationToken);

        // El último firmante ya recibió este mismo documento al firmar; con sello recibe además la versión sellada.
        var destinatarios = cadena.Turnos.SkipLast(conSello ? 0 : 1)
            .Select(t => (t.Original.Identificacion, t.Original.Email));
        foreach (var (identificacion, email) in destinatarios)
            await EnviarFinalAsync(cadena, identificacion, email, null, finales, cancellationToken);
        await EnviarFinalAsync(cadena, maestra.Identificacion, maestra.Email, maestra.EmailNotificantes, finales, cancellationToken);
    }

    private Task EnviarFinalAsync(
        CadenaTurnos cadena, string identificacion, string email, string notificantes, List<byte[]> archivos, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(email)
            ? Task.CompletedTask
            : notificaciones.EjecutarAsync(new EnviarNotificacionSolicitudSolicitudDto
            {
                SolicitudId = cadena.Maestra.Id,
                EntidadId = cadena.Maestra.EntidadId,
                Identificacion = identificacion,
                Email = email,
                EmailNotificantes = notificantes,
                Codigo = cadena.Maestra.Codigo,
                UrlFirma = string.Empty,
                IdentificadorPlantilla = PlantillaFirmado,
                Archivos = archivos
            }, cancellationToken);

    /// <summary>Registro hijo de la maestra con el resultado, igual que en una solicitud individual.</summary>
    public static SolicitudEntidad CrearCierre(SolicitudEntidad maestra, Guid estadoId, DateTime fecha, string motivoRechazo = "") => new()
    {
        Id = Guid.NewGuid(), EstadoId = estadoId, EntidadId = maestra.EntidadId, TipoId = maestra.TipoId,
        IdDependiente = maestra.Id, Codigo = maestra.Codigo, Identificacion = maestra.Identificacion, Email = maestra.Email,
        Celular = maestra.Celular, FechaIngreso = fecha, FechaVigencia = maestra.FechaVigencia, IngresoGestorDocumental = 0,
        SignUuid = string.Empty, DocId = string.Empty, UrlFirma = string.Empty, MotivoRechazo = motivoRechazo, SolicitudValida = 0
    };
}
