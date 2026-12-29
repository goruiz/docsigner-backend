using System.Text.RegularExpressions;
using DocSigner.Core.Excepciones;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Firmas.FirmaPublica;
using DocSigner.Features.Firmas.Notificaciones.EnviarNotificacionSolicitud;
using DocSigner.Features.Firmas.Solicitud.Documento.DescargarDocumento;
using DocSigner.Features.Firmas.Solicitud.FirmarSolicitudDetalle;
using DocSigner.Features.Firmas.Solicitud.RechazarSolicitud;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Firmas.Turnos;

/// <summary>
/// La página pública de firma cuando el enlace es de un firmante por turnos. Como en la solicitud individual, el navegador
/// solo envía su decisión: los datos del firmante se toman de la base y se delega en los casos de uso de firma y rechazo.
/// </summary>
public partial class FirmaPublicaTurnoManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    FirmarSolicitudDetalleManejador firmar,
    RechazarSolicitudManejador rechazar,
    AvanzarTurnoManejador avanzar,
    EnviarNotificacionSolicitudManejador notificaciones,
    DescargarDocumentoManejador descarga)
{
    [GeneratedRegex(@"^\d{4,8}$")]
    private static partial Regex PatronOtp();

    private sealed record Contexto(CadenaTurnos Cadena, Turno Turno, EstadoFirmaPublica Estado);

    /// <summary>Indica si el enlace es de un firmante por turnos (y no de una solicitud individual).</summary>
    public async Task<bool> EsTurnoAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        return await db.SolicitudesDetalle.AnyAsync(d => d.Id == id && d.IdDependiente == id && d.SolicitudId != null, cancellationToken);
    }

    public async Task<FirmaPublicaDto> ConsultarAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var contexto = await ResolverAsync(db, id, cancellationToken);
        var (cadena, turno, estado) = contexto;
        var original = turno.Original;

        var documentos = new List<DocumentoFirmaPublicaDto>();
        if (DocumentosDe(contexto) is { } origen)
        {
            documentos = (await db.Documentos.AsNoTracking().Where(d => d.SolicitudDetalleId == origen && d.Activo)
                    .ToListAsync(cancellationToken))
                .OrderBy(d => d.Nombre.Length).ThenBy(d => d.Nombre, StringComparer.Ordinal)
                .Select(d => new DocumentoFirmaPublicaDto { Id = d.Id, Nombre = d.Nombre, Extension = d.Extension.TrimStart('.') })
                .ToList();
        }

        var cliente = await db.Clientes.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Identificacion == original.Identificacion && !c.EsEliminado, cancellationToken);
        var nombre = CadenaTurnos.NombreCompleto(cliente);

        return new FirmaPublicaDto
        {
            Id = original.Id,
            Estado = estado,
            Entidad = cadena.Maestra.Entidad?.Descripcion,
            NombreFirmante = nombre.Length == 0 ? null : nombre,
            IdentificacionEnmascarada = Enmascarar.Identificacion(original.Identificacion),
            EmailEnmascarado = Enmascarar.Email(original.Email),
            FechaVigencia = original.FechaVigencia,
            FechaResultado = estado is EstadoFirmaPublica.Firmada or EstadoFirmaPublica.Rechazada ? turno.Resultado?.FechaIngreso : null,
            MotivoRechazo = estado == EstadoFirmaPublica.Rechazada ? turno.Resultado?.MotivoRechazo : null,
            RequiereOtp = cadena.Maestra.Entidad?.Otp == 1,
            PuedeFirmar = estado == EstadoFirmaPublica.Pendiente && documentos.Count > 0,
            PermiteFirmaProveedor = true,
            PermiteFirmaP12 = false,
            Turno = turno.Numero,
            TotalFirmantes = cadena.Turnos.Count,
            Documentos = documentos
        };
    }

    public async Task<(byte[] Contenido, string Nombre)> DocumentoAsync(Guid id, Guid documentoId, CancellationToken cancellationToken)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var origen = DocumentosDe(await ResolverAsync(db, id, cancellationToken));
        var documento = await db.Documentos.AsNoTracking()
            .FirstOrDefaultAsync(d => origen != null && d.Id == documentoId && d.SolicitudDetalleId == origen && d.Activo, cancellationToken)
            ?? throw new NotFoundAppException("No se encontró el documento solicitado.");

        var (contenido, nombre, _) = await descarga.EjecutarAsync(documento.Id);
        return contenido is null
            ? throw new NotFoundAppException("No se encontró el documento solicitado.")
            : (contenido, $"{nombre}.pdf");
    }

    public async Task<FirmaPublicaResultadoDto> FirmarAsync(Guid id, FirmarFirmaPublicaSolicitudDto cuerpo, CancellationToken cancellationToken)
    {
        if (!cuerpo.AceptaTerminos)
            throw new ValidacionAppException("Debe confirmar que revisó el documento para poder firmar.");

        Contexto contexto;
        string nombre;
        await using (var db = await fabricaContexto.CrearDbContextDocSignerAsync())
        {
            contexto = await ResolverAsync(db, id, cancellationToken);
            var identificacion = contexto.Turno.Original.Identificacion;
            var cliente = await db.Clientes.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Identificacion == identificacion && !c.EsEliminado, cancellationToken);
            nombre = CadenaTurnos.NombreCompleto(cliente);
        }

        var (cadena, turno, estado) = contexto;
        // Firmada se admite: reintentar devuelve el resultado previo y completa la entrega al siguiente.
        if (estado is not (EstadoFirmaPublica.Pendiente or EstadoFirmaPublica.Firmada))
            throw new ReglaNegocioException(Mensaje(estado));

        var requiereOtp = cadena.Maestra.Entidad?.Otp == 1;
        if (estado == EstadoFirmaPublica.Pendiente && requiereOtp && !PatronOtp().IsMatch(cuerpo.Otp ?? string.Empty))
            throw new ValidacionAppException("Ingrese el código de verificación (de 4 a 8 dígitos).");

        var original = turno.Original;
        var respuesta = await firmar.EjecutarAsync(new FirmarSolicitudDetalleSolicitudDto
        {
            Guid = original.Id,
            GuidMaestro = cadena.Maestra.Id,
            Entidad = cadena.Maestra.EntidadId,
            VerificacionOTP = requiereOtp ? 1 : 0,
            Codigo = cadena.Maestra.Codigo,
            Nombre = nombre,
            Identificacion = original.Identificacion,
            Email = original.Email,
            Celular = original.Celular,
            IngresoGestorDocumental = 0,
            OTP = requiereOtp ? cuerpo.Otp : null,
            Orden = turno.Numero.ToString(System.Globalization.CultureInfo.InvariantCulture)
        }, cancellationToken);

        await avanzar.IntentarAsync(cadena.Maestra.Id);

        return new FirmaPublicaResultadoDto
        {
            Estado = EstadoFirmaPublica.Firmada,
            FechaResultado = respuesta.FechaIngreso,
            Mensaje = turno.Numero < cadena.Turnos.Count
                ? "El documento fue firmado correctamente. Se avisó al siguiente firmante."
                : "El documento fue firmado correctamente."
        };
    }

    public async Task<FirmaPublicaResultadoDto> RechazarAsync(Guid id, RechazarFirmaPublicaSolicitudDto cuerpo, CancellationToken cancellationToken)
    {
        var motivo = cuerpo.Motivo?.Trim();
        if (string.IsNullOrEmpty(motivo))
            throw new ValidacionAppException("Indique el motivo del rechazo.");
        if (motivo.Length > RechazarFirmaPublicaManejador.MaximoMotivo)
            throw new ValidacionAppException($"El motivo no puede superar {RechazarFirmaPublicaManejador.MaximoMotivo} caracteres.");

        Contexto contexto;
        await using (var db = await fabricaContexto.CrearDbContextDocSignerAsync())
            contexto = await ResolverAsync(db, id, cancellationToken);
        if (contexto.Estado != EstadoFirmaPublica.Pendiente)
            throw new ReglaNegocioException(Mensaje(contexto.Estado));

        var maestra = contexto.Cadena.Maestra;
        var original = contexto.Turno.Original;
        var respuesta = await rechazar.EjecutarAsync(new RechazarSolicitudSolicitudDto
        {
            SolicitudId = original.Id,
            EntidadId = maestra.EntidadId,
            Codigo = maestra.Codigo,
            Identificacion = original.Identificacion,
            Email = original.Email,
            Celular = original.Celular,
            MotivoRechazo = motivo
        });

        await CerrarRechazadaAsync(maestra.Id, motivo);

        return new FirmaPublicaResultadoDto
        {
            Estado = EstadoFirmaPublica.Rechazada,
            FechaResultado = respuesta.FechaIngreso,
            Mensaje = "La solicitud fue rechazada."
        };
    }

    /// <summary>Deja constancia del rechazo en la solicitud maestra (es lo que ve quien la envió) y le avisa.</summary>
    private async Task CerrarRechazadaAsync(Guid maestraId, string motivo)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var maestra = await db.Solicitudes.FirstAsync(s => s.Id == maestraId);
        maestra.SolicitudValida = 1;
        var rechazadoId = await db.ObtenerEstadoIdAsync(CodigosCatalogo.Estados.Rechazado);
        db.Solicitudes.Add(AvanzarTurnoManejador.CrearCierre(maestra, rechazadoId, FechaEcuador.Ahora, motivo));
        await db.SaveChangesAsync();

        if (!string.IsNullOrWhiteSpace(maestra.Email))
        {
            await notificaciones.EjecutarAsync(new EnviarNotificacionSolicitudSolicitudDto
            {
                SolicitudId = maestra.Id,
                EntidadId = maestra.EntidadId,
                Identificacion = maestra.Identificacion,
                Email = maestra.Email,
                Codigo = maestra.Codigo,
                UrlFirma = string.Empty,
                IdentificadorPlantilla = "PLANTILLACORREOELECTRONICORECHAZADO"
            });
        }
    }

    private static async Task<Contexto> ResolverAsync(BddDocSignerContext db, Guid id, CancellationToken cancellationToken)
    {
        var maestraId = await db.SolicitudesDetalle.AsNoTracking()
            .Where(d => d.Id == id && d.IdDependiente == id)
            .Select(d => d.SolicitudId)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundAppException("No se encontró la solicitud de firma indicada.");

        var cadena = await CadenaTurnos.CargarAsync(db, maestraId, cancellationToken);
        var turno = cadena.Turnos.First(t => t.Original.Id == id);

        var estado = turno.Estado switch
        {
            EstadoTurno.Firmado => EstadoFirmaPublica.Firmada,
            EstadoTurno.Rechazado => EstadoFirmaPublica.Rechazada,
            _ when cadena.Estado == EstadoCadena.Anulada => EstadoFirmaPublica.Anulada,
            _ when cadena.Estado == EstadoCadena.Vencida => EstadoFirmaPublica.Vencida,
            _ when cadena.Estado != EstadoCadena.EnCurso => EstadoFirmaPublica.NoDisponible,
            EstadoTurno.EnEspera => EstadoFirmaPublica.EnEspera,
            _ when turno.Original.SolicitudValida == 1 => EstadoFirmaPublica.NoDisponible,
            _ => EstadoFirmaPublica.Pendiente
        };

        return new Contexto(cadena, turno, estado);
    }

    /// <summary>Registro cuyos PDF puede ver el firmante: los que va a firmar o los que ya firmó.</summary>
    private static Guid? DocumentosDe(Contexto contexto) => contexto.Estado switch
    {
        EstadoFirmaPublica.Pendiente => contexto.Turno.Original.Id,
        EstadoFirmaPublica.Firmada => contexto.Turno.Resultado.Id,
        _ => null
    };

    private static string Mensaje(EstadoFirmaPublica estado) => estado == EstadoFirmaPublica.EnEspera
        ? "Todavía no es su turno de firmar; recibirá un correo cuando le toque."
        : ResolverFirmaPublicaManejador.MensajeNoDisponible(estado);
}
