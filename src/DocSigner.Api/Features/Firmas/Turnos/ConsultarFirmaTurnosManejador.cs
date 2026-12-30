using DocSigner.Core.Excepciones;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Autenticacion;
using DocSigner.Features.Firmas.Solicitud;
using DocSigner.Features.Firmas.Solicitud.BuscarSolicitudes;
using DocSigner.Features.Firmas.Solicitud.Documento.DescargarDocumento;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Firmas.Turnos;

/// <summary>Quién consulta: el administrador ve los envíos de cualquiera; los demás, solo los suyos.</summary>
public sealed record Consultante(int UsuarioId, bool EsAdministrador);

/// <summary>Un usuario del portal con el resumen de sus envíos.</summary>
/// <param name="Pendientes">En curso o por cerrar.</param>
/// <param name="NoCompletados">Rechazados, anulados o vencidos.</param>
public sealed record UsuarioFirmaMasivaDto(
    int UsuarioId, string Nombre, string Email, int Total, int Pendientes, int Completados, int NoCompletados, DateTime? UltimoEnvio);

/// <summary>Una fila de la tabla de envíos.</summary>
public sealed record EnvioResumenDto(
    Guid Id, string Entidad, string Codigo, EstadoCadena Estado, DateTime FechaIngreso, DateTime FechaVigencia,
    int Firmados, int TotalFirmantes);

/// <summary>Página de los envíos de un usuario, con su nombre para el encabezado.</summary>
public sealed record EnviosDeUsuarioDto(
    int Total, int Pagina, int TamanoPagina, IReadOnlyList<EnvioResumenDto> Elementos, int UsuarioId, string Usuario);

public sealed record FirmanteSeguimientoDto(
    int Orden, string Nombre, string Email, EstadoTurno Estado, DateTime? Fecha, string MotivoRechazo, string UrlFirma);

/// <param name="Id">Solicitud maestra.</param>
/// <param name="DocumentoFinalId">Registro cuyos PDF son el resultado final; nulo mientras no se complete.</param>
/// <param name="UsuarioId">Quien creó el envío; nulo si no se conoce.</param>
public sealed record SeguimientoTurnosDto(
    Guid Id, string Entidad, string Codigo, EstadoCadena Estado, bool ConSello, DateTime FechaIngreso, DateTime FechaVigencia,
    Guid? DocumentoFinalId, List<FirmanteSeguimientoDto> Firmantes, int? UsuarioId, string Usuario);

/// <summary>
/// Consultas de la firma masiva. Un envío pertenece a quien lo creó, que es quien figura en sus documentos originales.
/// </summary>
public class ConsultarFirmaTurnosManejador(IFabricaContextoBaseDatos fabricaContexto, DescargarDocumentoManejador descargarDocumento)
{
    private const string NoEncontrada = "No se encontró la firma masiva indicada.";

    /// <summary>Todos los usuarios del portal, primero los que enviaron algo más recientemente.</summary>
    public async Task<ResultadoPaginado<UsuarioFirmaMasivaDto>> UsuariosAsync(
        int pagina, int tamano, CancellationToken cancellationToken = default)
    {
        (pagina, tamano) = ResultadoPaginado<int>.Normalizar(pagina, tamano);
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();

        var envios = await (from s in Envios(db)
                            join d in db.Documentos on (Guid?)s.Id equals d.SolicitudId
                            select new { s.Id, s.FechaIngreso, d.CreadoPor })
            .Distinct().ToListAsync(cancellationToken);
        var porCreador = envios.ToLookup(e => e.CreadoPor);

        var usuarios = await db.UsuariosEntidad.AsNoTracking()
            .Select(u => new { u.Id, u.Nombres, u.Apellidos, u.Email, u.EsEliminado })
            .ToListAsync(cancellationToken);
        // Un usuario eliminado sigue apareciendo si dejó envíos.
        var visibles = usuarios
            .Select(u => new { Usuario = u, Envios = porCreador[Sesion.IdAuditoria(u.Id)].ToList() })
            .Where(u => !u.Usuario.EsEliminado || u.Envios.Count > 0)
            .OrderByDescending(u => u.Envios.Count > 0 ? u.Envios.Max(e => e.FechaIngreso) : DateTime.MinValue)
            .ThenBy(u => u.Usuario.Nombres).ThenBy(u => u.Usuario.Apellidos).ThenBy(u => u.Usuario.Id)
            .ToList();
        var enPagina = visibles.Skip((pagina - 1) * tamano).Take(tamano).ToList();

        // El estado de cada envío se deduce de sus filas: solo se cargan los de la página.
        var cadenas = await CargarAsync(db, enPagina.SelectMany(u => u.Envios).Select(e => e.Id).Distinct().ToList(), cancellationToken);

        var elementos = enPagina.Select(u =>
        {
            var estados = u.Envios.Select(e => cadenas[e.Id].Estado).ToList();
            var pendientes = estados.Count(e => e is EstadoCadena.EnCurso or EstadoCadena.PorCerrar);
            var completados = estados.Count(e => e == EstadoCadena.Completada);
            return new UsuarioFirmaMasivaDto(
                u.Usuario.Id, $"{u.Usuario.Nombres} {u.Usuario.Apellidos}".Trim(), u.Usuario.Email, estados.Count,
                pendientes, completados, estados.Count - pendientes - completados,
                u.Envios.Count > 0 ? u.Envios.Max(e => e.FechaIngreso) : null);
        }).ToList();

        return new ResultadoPaginado<UsuarioFirmaMasivaDto>(visibles.Count, pagina, tamano, elementos);
    }

    public async Task<EnviosDeUsuarioDto> EnviosAsync(
        int usuarioId, int pagina, int tamano, CancellationToken cancellationToken = default)
    {
        (pagina, tamano) = ResultadoPaginado<int>.Normalizar(pagina, tamano);
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();

        var consulta = Envios(db).DeCreador(db, usuarioId);
        var total = await consulta.CountAsync(cancellationToken);
        var ids = await consulta.OrderByDescending(s => s.FechaIngreso).ThenBy(s => s.Id)
            .ApplyPaging(pagina, tamano).Select(s => s.Id).ToListAsync(cancellationToken);
        var cadenas = await CargarAsync(db, ids, cancellationToken);

        var elementos = ids.Select(id => cadenas[id]).Select(c => new EnvioResumenDto(
            c.Maestra.Id, c.Maestra.Entidad?.Descripcion, c.Maestra.Codigo, c.Estado, c.Maestra.FechaIngreso,
            c.Maestra.FechaVigencia, c.Turnos.Count(t => t.Estado == EstadoTurno.Firmado), c.Turnos.Count)).ToList();

        return new EnviosDeUsuarioDto(total, pagina, tamano, elementos, usuarioId, await NombreAsync(db, usuarioId, cancellationToken));
    }

    public async Task<SeguimientoTurnosDto> DetalleAsync(
        Consultante consultante, Guid id, CancellationToken cancellationToken = default)
    {
        await ComprobarAccesoAsync(consultante, id, cancellationToken);
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();

        var cadena = await CadenaTurnos.CargarAsync(db, id, cancellationToken);
        var creador = await db.Documentos.AsNoTracking().Where(d => d.SolicitudId == id && d.CreadoPor != Guid.Empty)
            .Select(d => d.CreadoPor).FirstOrDefaultAsync(cancellationToken);
        var creadorId = (await db.UsuariosEntidad.AsNoTracking().Select(u => u.Id).ToListAsync(cancellationToken))
            .Cast<int?>().FirstOrDefault(u => Sesion.IdAuditoria(u!.Value) == creador);

        var identificaciones = cadena.Turnos.Select(t => t.Original.Identificacion).Distinct().ToList();
        var nombres = (await db.Clientes.AsNoTracking()
                .Where(c => identificaciones.Contains(c.Identificacion) && !c.EsEliminado)
                .ToListAsync(cancellationToken))
            .GroupBy(c => c.Identificacion)
            .ToDictionary(g => g.Key, g => CadenaTurnos.NombreCompleto(g.First()));

        // Con el enlace se puede firmar en nombre de otro: solo lo ve quien creó el envío.
        var esPropio = creadorId == consultante.UsuarioId;
        var firmantes = cadena.Turnos.Select(t => new FirmanteSeguimientoDto(
            t.Numero,
            nombres.GetValueOrDefault(t.Original.Identificacion, t.Original.Identificacion),
            t.Original.Email,
            t.Estado,
            t.Resultado?.FechaIngreso,
            t.Estado == EstadoTurno.Rechazado ? t.Resultado.MotivoRechazo : null,
            // Y solo sirve a quien le toca firmar.
            esPropio && t.Estado == EstadoTurno.EnTurno && cadena.Estado == EstadoCadena.EnCurso ? t.Original.UrlFirma : null)).ToList();

        return new SeguimientoTurnosDto(
            cadena.Maestra.Id, cadena.Maestra.Entidad?.Descripcion, cadena.Maestra.Codigo, cadena.Estado,
            cadena.Maestra.FirmarP12 == 1, cadena.Maestra.FechaIngreso, cadena.Maestra.FechaVigencia, cadena.Cierre?.Id, firmantes,
            creadorId, creadorId is null ? null : await NombreAsync(db, creadorId.Value, cancellationToken));
    }

    /// <summary>PDF finales (base64) del envío; vacío mientras no se complete.</summary>
    public async Task<List<string>> DocumentosAsync(Consultante consultante, Guid id, CancellationToken cancellationToken = default)
    {
        await ComprobarAccesoAsync(consultante, id, cancellationToken);
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var cierre = (await CadenaTurnos.CargarAsync(db, id, cancellationToken)).Cierre;
        var resultado = new List<string>();
        if (cierre is null)
            return resultado;

        var documentos = (await db.Documentos.AsNoTracking().Where(d => d.Activo && d.SolicitudId == cierre.Id)
                .Select(d => new { d.Id, d.Nombre }).ToListAsync(cancellationToken))
            .OrderBy(d => d.Nombre.Length).ThenBy(d => d.Nombre, StringComparer.Ordinal);
        foreach (var documento in documentos)
        {
            var (contenido, _, _) = await descargarDocumento.EjecutarAsync(documento.Id);
            if (contenido is { Length: > 0 })
                resultado.Add(Convert.ToBase64String(contenido));
        }

        return resultado;
    }

    /// <summary>Lanza 404 si el envío no existe o es de otra persona y quien consulta no es administrador.</summary>
    public async Task ComprobarAccesoAsync(Consultante consultante, Guid id, CancellationToken cancellationToken)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var consulta = Envios(db);
        if (!consultante.EsAdministrador)
            consulta = consulta.DeCreador(db, consultante.UsuarioId);
        if (!await consulta.AnyAsync(s => s.Id == id, cancellationToken))
            throw new NotFoundAppException(NoEncontrada);
    }

    /// <summary>Solicitudes maestras con firmantes.</summary>
    private static IQueryable<SolicitudEntidad> Envios(BddDocSignerContext db) =>
        db.Solicitudes.AsNoTracking()
            .Where(s => s.Id == s.IdDependiente && s.Tipo.Codigo == CodigosCatalogo.Tipos.Maestra
                && db.SolicitudesDetalle.Any(d => d.SolicitudId == s.Id));

    /// <summary>Arma varias cadenas con tres consultas en total.</summary>
    private static async Task<Dictionary<Guid, CadenaTurnos>> CargarAsync(
        BddDocSignerContext db, List<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return [];

        var maestras = await db.Solicitudes.AsNoTracking().Include(s => s.Entidad)
            .Where(s => ids.Contains(s.Id)).ToListAsync(cancellationToken);
        var detalles = (await db.SolicitudesDetalle.AsNoTracking().Include(d => d.Estado)
                .Where(d => d.SolicitudId != null && ids.Contains(d.SolicitudId.Value)).ToListAsync(cancellationToken))
            .ToLookup(d => d.SolicitudId.Value);
        var hijas = (await db.Solicitudes.AsNoTracking().Include(s => s.Estado)
                .Where(s => ids.Contains(s.IdDependiente) && s.Id != s.IdDependiente).ToListAsync(cancellationToken))
            .ToLookup(s => s.IdDependiente);

        var ahora = FechaEcuador.Ahora;
        return maestras.ToDictionary(m => m.Id, m => CadenaTurnos.Armar(m, detalles[m.Id].ToList(), hijas[m.Id].ToList(), ahora));
    }

    private static async Task<string> NombreAsync(BddDocSignerContext db, int usuarioId, CancellationToken cancellationToken)
    {
        var usuario = await db.UsuariosEntidad.AsNoTracking().Where(u => u.Id == usuarioId)
            .Select(u => new { u.Nombres, u.Apellidos }).FirstOrDefaultAsync(cancellationToken);
        return usuario is null ? null : $"{usuario.Nombres} {usuario.Apellidos}".Trim();
    }
}
