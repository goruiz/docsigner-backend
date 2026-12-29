using DocSigner.Core.Excepciones;
using DocSigner.Core.Seguridad;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Firmas.Solicitud.BuscarSolicitudes;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Firmas.Turnos;

public sealed record FirmanteSeguimientoDto(
    int Orden, string Nombre, string Email, EstadoTurno Estado, DateTime? Fecha, string MotivoRechazo, string UrlFirma);

/// <param name="Id">Solicitud maestra.</param>
/// <param name="DocumentoFinalId">Registro cuyos PDF son el resultado final; nulo mientras no se complete.</param>
public sealed record SeguimientoTurnosDto(
    Guid Id, string Entidad, string Codigo, EstadoCadena Estado, bool ConSello, DateTime FechaIngreso, DateTime FechaVigencia,
    Guid? DocumentoFinalId, List<FirmanteSeguimientoDto> Firmantes);

/// <summary>Envíos por turnos que creó el usuario de la sesión, con el avance de cada firmante.</summary>
public class ConsultarFirmaTurnosManejador(IFabricaContextoBaseDatos fabricaContexto, IUsuarioActual usuarioActual)
{
    public async Task<ResultadoPaginado<SeguimientoTurnosDto>> EjecutarAsync(
        int usuarioId, int pagina, int tamano, CancellationToken cancellationToken = default)
    {
        (pagina, tamano) = ResultadoPaginado<int>.Normalizar(pagina, tamano);
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();

        var consulta = Propias(db, usuarioId);
        var total = await consulta.CountAsync(cancellationToken);
        var ids = await consulta.OrderByDescending(s => s.FechaIngreso).ThenBy(s => s.Id)
            .ApplyPaging(pagina, tamano).Select(s => s.Id).ToListAsync(cancellationToken);

        var elementos = new List<SeguimientoTurnosDto>(ids.Count);
        foreach (var id in ids)
            elementos.Add(await ArmarAsync(db, id, cancellationToken));

        return new ResultadoPaginado<SeguimientoTurnosDto>(total, pagina, tamano, elementos);
    }

    /// <summary>Lanza 404 si la solicitud no existe o la creó otra persona.</summary>
    public async Task ComprobarPropiaAsync(int usuarioId, Guid id, CancellationToken cancellationToken)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        if (!await Propias(db, usuarioId).AnyAsync(s => s.Id == id, cancellationToken))
            throw new NotFoundAppException("No se encontró la solicitud por turnos indicada.");
    }

    private static IQueryable<Solicitud.SolicitudEntidad> Propias(BddDocSignerContext db, int usuarioId) =>
        db.Solicitudes.AsNoTracking()
            .DeCreador(db, usuarioId)
            .Where(s => s.Id == s.IdDependiente && s.Tipo.Codigo == CodigosCatalogo.Tipos.Maestra
                && db.SolicitudesDetalle.Any(d => d.SolicitudId == s.Id));

    private static async Task<SeguimientoTurnosDto> ArmarAsync(BddDocSignerContext db, Guid id, CancellationToken cancellationToken)
    {
        var cadena = await CadenaTurnos.CargarAsync(db, id, cancellationToken);
        var identificaciones = cadena.Turnos.Select(t => t.Original.Identificacion).Distinct().ToList();
        var nombres = (await db.Clientes.AsNoTracking()
                .Where(c => identificaciones.Contains(c.Identificacion) && !c.EsEliminado)
                .ToListAsync(cancellationToken))
            .GroupBy(c => c.Identificacion)
            .ToDictionary(g => g.Key, g => CadenaTurnos.NombreCompleto(g.First()));

        var firmantes = cadena.Turnos.Select(t => new FirmanteSeguimientoDto(
            t.Numero,
            nombres.GetValueOrDefault(t.Original.Identificacion, t.Original.Identificacion),
            t.Original.Email,
            t.Estado,
            t.Resultado?.FechaIngreso,
            t.Estado == EstadoTurno.Rechazado ? t.Resultado.MotivoRechazo : null,
            // El enlace solo sirve a quien le toca firmar.
            t.Estado == EstadoTurno.EnTurno && cadena.Estado == EstadoCadena.EnCurso ? t.Original.UrlFirma : null)).ToList();

        return new SeguimientoTurnosDto(
            cadena.Maestra.Id, cadena.Maestra.Entidad?.Descripcion, cadena.Maestra.Codigo, cadena.Estado,
            cadena.Maestra.FirmarP12 == 1, cadena.Maestra.FechaIngreso, cadena.Maestra.FechaVigencia, cadena.Cierre?.Id, firmantes);
    }
}
