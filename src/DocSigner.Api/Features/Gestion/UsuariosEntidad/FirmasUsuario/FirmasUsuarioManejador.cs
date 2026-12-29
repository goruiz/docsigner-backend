using DocSigner.Core.Excepciones;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Firmas.Solicitud.BuscarSolicitudes;
using DocSigner.Features.Firmas.Solicitud.Documento.DescargarDocumento;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.UsuariosEntidad.FirmasUsuario;

/// <summary>Una solicitud creada por el usuario consultado y cómo va su firma.</summary>
/// <param name="Situacion">Firmada, Pendiente, Rechazada u Otra.</param>
/// <param name="DocumentoId">Registro cuyos PDF se pueden descargar; nulo si no hay documentos.</param>
public sealed record SolicitudDeUsuarioDto(
    Guid? DocumentoId, string Identificacion, string Entidad, string Estado, string Situacion,
    DateTime FechaSolicitud, DateTime? FechaFirma, string MotivoRechazo);

public sealed record FirmasUsuarioDto(
    int Id, string Nombres, string Apellidos, string Email, string Perfil, IReadOnlyList<SolicitudDeUsuarioDto> Solicitudes);

/// <summary>
/// Solicitudes creadas por un usuario del portal y sus firmas (el administrador ve las de cualquiera; cada usuario, las
/// suyas). Firmar, rechazar o anular no modifica la solicitud original: crea un registro hijo con <c>IdDependiente</c> =
/// original. Aquí cada original y sus hijos forman una sola línea.
/// </summary>
public class FirmasUsuarioManejador(IFabricaContextoBaseDatos fabricaContexto, DescargarDocumentoManejador descargarDocumento)
{
    private const string Firmada = "Firmada";
    private const string Pendiente = "Pendiente";
    private const string Rechazada = "Rechazada";
    private const string Otra = "Otra";

    private sealed record Registro(
        Guid Id, Guid Grupo, string Identificacion, string Entidad, string EstadoCodigo,
        string Estado, DateTime FechaIngreso, DateTime FechaVigencia, string MotivoRechazo);

    public async Task<FirmasUsuarioDto> ObtenerAsync(int usuarioId, CancellationToken cancellationToken)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var usuario = await db.UsuariosEntidad.AsNoTracking().Include(u => u.PermisoVisualizacion)
                          .FirstOrDefaultAsync(u => u.Id == usuarioId && !u.EsEliminado, cancellationToken)
                      ?? throw new NotFoundAppException("No se encontró el usuario.");
        var grupos = await db.Solicitudes.AsNoTracking().DeCreador(db, usuarioId)
            .Select(s => s.IdDependiente).Distinct().ToListAsync(cancellationToken);
        var filas = await db.Solicitudes.AsNoTracking().Where(s => grupos.Contains(s.IdDependiente))
            .Select(s => new Registro(
                s.Id, s.IdDependiente, s.Identificacion, s.Entidad.Descripcion, s.Estado.Codigo,
                s.Estado.Descripcion, s.FechaIngreso, s.FechaVigencia, s.MotivoRechazo))
            .ToListAsync(cancellationToken);

        var idsFilas = filas.Select(f => f.Id).ToList();
        var detalles = await db.SolicitudesDetalle.AsNoTracking()
            .Where(d => d.SolicitudId != null && idsFilas.Contains(d.SolicitudId.Value))
            .Select(d => new { d.Id, SolicitudId = d.SolicitudId.Value })
            .ToListAsync(cancellationToken);

        var idsDetalles = detalles.Select(d => d.Id).ToList();
        var conDocumentos = (await db.Documentos.AsNoTracking()
                .Where(d => d.Activo && ((d.SolicitudId != null && idsFilas.Contains(d.SolicitudId.Value))
                                     || (d.SolicitudDetalleId != null && idsDetalles.Contains(d.SolicitudDetalleId.Value))))
                .Select(d => new { d.SolicitudId, d.SolicitudDetalleId })
                .ToListAsync(cancellationToken))
            .SelectMany(d => new[] { d.SolicitudId, d.SolicitudDetalleId })
            .OfType<Guid>().ToHashSet();

        var solicitudes = filas.GroupBy(f => f.Grupo).Select(grupo =>
        {
            var original = grupo.FirstOrDefault(f => f.Id == grupo.Key) ?? grupo.MinBy(f => f.FechaIngreso);
            var candidatos = grupo.OrderByDescending(f => f.FechaIngreso).ToList();

            var vigente = candidatos.FirstOrDefault(f => f.EstadoCodigo == CodigosCatalogo.Estados.Firmado)
                          ?? candidatos.FirstOrDefault(f => f.EstadoCodigo == CodigosCatalogo.Estados.Rechazado)
                          ?? candidatos.FirstOrDefault(f => f.EstadoCodigo == CodigosCatalogo.Estados.Cancelado)
                          ?? candidatos[0];

            var (situacion, estado) = Clasificar(vigente);
            // Los PDF más recientes primero; en las solicitudes maestras están en los detalles.
            Guid? documento = candidatos.Prepend(vigente).Select(f => (Guid?)f.Id)
                .Concat(detalles.Where(d => grupo.Any(f => f.Id == d.SolicitudId)).Select(d => (Guid?)d.Id))
                .FirstOrDefault(id => conDocumentos.Contains(id!.Value));

            return new SolicitudDeUsuarioDto(
                documento, vigente.Identificacion, vigente.Entidad, estado, situacion, original.FechaIngreso,
                situacion == Firmada ? vigente.FechaIngreso : null,
                situacion == Rechazada ? vigente.MotivoRechazo : null);
        });

        return new FirmasUsuarioDto(usuario.Id, usuario.Nombres, usuario.Apellidos, usuario.Email,
            usuario.PermisoVisualizacion.Descripcion, solicitudes.OrderByDescending(s => s.FechaSolicitud).ToList());
    }

    /// <summary>PDF (base64) de una de las solicitudes del usuario; vacío si el documento no es suyo.</summary>
    public async Task<List<string>> DocumentosAsync(int usuarioId, Guid documentoId, CancellationToken cancellationToken)
    {
        var usuario = await ObtenerAsync(usuarioId, cancellationToken);
        var resultado = new List<string>();
        if (usuario.Solicitudes.All(s => s.DocumentoId != documentoId))
            return resultado;

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var ids = await db.Documentos.AsNoTracking()
            .Where(d => d.Activo && (d.SolicitudId == documentoId || d.SolicitudDetalleId == documentoId))
            .OrderByDescending(d => d.FechaCreacion)
            .Select(d => d.Id)
            .ToListAsync(cancellationToken);

        foreach (var id in ids)
        {
            var (contenido, _, _) = await descargarDocumento.EjecutarAsync(id);
            if (contenido is { Length: > 0 })
                resultado.Add(Convert.ToBase64String(contenido));
        }

        return resultado;
    }

    private static (string Situacion, string Estado) Clasificar(Registro registro) => registro.EstadoCodigo switch
    {
        CodigosCatalogo.Estados.Firmado => (Firmada, registro.Estado),
        CodigosCatalogo.Estados.Rechazado => (Rechazada, registro.Estado),
        CodigosCatalogo.Estados.Guardado or CodigosCatalogo.Estados.Enviado =>
            FechaEcuador.Ahora > registro.FechaVigencia ? (Otra, "Vencido") : (Pendiente, registro.Estado),
        _ => (Otra, registro.Estado)
    };
}
