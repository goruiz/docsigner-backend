using DocSigner.Core.Excepciones;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Firmas.Cliente;
using DocSigner.Features.Firmas.Solicitud;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Firmas.Turnos;

/// <summary>Cómo va un firmante dentro de la cadena.</summary>
public enum EstadoTurno
{
    /// <summary>Todavía no le toca.</summary>
    EnEspera,
    /// <summary>Es quien debe firmar ahora.</summary>
    EnTurno,
    Firmado,
    Rechazado
}

/// <summary>Cómo va el envío completo.</summary>
public enum EstadoCadena
{
    EnCurso,
    /// <summary>Firmaron todos y falta cerrar (sello de la empresa y documento final).</summary>
    PorCerrar,
    Completada,
    Rechazada,
    Anulada,
    Vencida
}

/// <summary>Un firmante: su registro original (el del enlace) y, si ya respondió, el registro con el resultado.</summary>
public sealed record Turno(SolicitudDetalleEntidad Original, SolicitudDetalleEntidad Resultado, EstadoTurno Estado)
{
    public int Numero => Original.Orden ?? 0;
}

/// <summary>
/// Solicitud maestra con sus firmantes en orden. Firmar o rechazar no modifica el registro del firmante: agrega otro
/// <see cref="SolicitudDetalleEntidad"/> con <c>IdDependiente</c> = original. El estado de la cadena se deduce de esas filas.
/// </summary>
public sealed record CadenaTurnos(
    SolicitudEntidad Maestra, IReadOnlyList<Turno> Turnos, EstadoCadena Estado, SolicitudEntidad Cierre)
{
    /// <summary>Nombre para mostrar, sin los "..." con que se guardan los datos que no se conocen.</summary>
    public static string NombreCompleto(ClienteEntidad cliente) =>
        string.Join(' ', new[] { cliente?.Nombres, cliente?.ApellidoPaterno, cliente?.ApellidoMaterno }
            .Where(parte => !string.IsNullOrWhiteSpace(parte) && parte != "..."));

    public Turno Actual => Turnos.FirstOrDefault(t => t.Estado == EstadoTurno.EnTurno);

    /// <summary>Registro firmado más reciente: sus PDF acumulan todas las firmas anteriores.</summary>
    public SolicitudDetalleEntidad UltimaFirma => Turnos.LastOrDefault(t => t.Estado == EstadoTurno.Firmado)?.Resultado;

    public static async Task<CadenaTurnos> CargarAsync(BddDocSignerContext db, Guid maestraId, CancellationToken cancellationToken = default)
    {
        var maestra = await db.Solicitudes.Include(s => s.Entidad)
            .FirstOrDefaultAsync(s => s.Id == maestraId, cancellationToken)
            ?? throw new NotFoundAppException("No se encontró la solicitud por turnos indicada.");

        var detalles = await db.SolicitudesDetalle.Include(d => d.Estado)
            .Where(d => d.SolicitudId == maestraId)
            .ToListAsync(cancellationToken);
        var hijas = await db.Solicitudes.Include(s => s.Estado)
            .Where(s => s.IdDependiente == maestraId && s.Id != maestraId)
            .ToListAsync(cancellationToken);

        return Armar(maestra, detalles, hijas, FechaEcuador.Ahora);
    }

    public static CadenaTurnos Armar(
        SolicitudEntidad maestra, IReadOnlyCollection<SolicitudDetalleEntidad> detalles,
        IReadOnlyCollection<SolicitudEntidad> hijas, DateTime ahora)
    {
        var turnos = new List<Turno>();
        var detenida = false;
        foreach (var original in detalles.Where(d => d.Id == d.IdDependiente).OrderBy(d => d.Orden).ThenBy(d => d.FechaIngreso))
        {
            var resultados = detalles.Where(d => d.IdDependiente == original.Id && d.Id != original.Id)
                .OrderByDescending(d => d.FechaIngreso).ToList();
            var firmado = resultados.FirstOrDefault(d => d.Estado?.Codigo == CodigosCatalogo.Estados.Firmado);
            var rechazado = resultados.FirstOrDefault(d => d.Estado?.Codigo == CodigosCatalogo.Estados.Rechazado);

            if (firmado is not null)
                turnos.Add(new(original, firmado, EstadoTurno.Firmado));
            else if (rechazado is not null)
            {
                turnos.Add(new(original, rechazado, EstadoTurno.Rechazado));
                detenida = true;
            }
            else
            {
                // Solo el primero sin resultado está en turno; después de él (o de un rechazo) todos esperan.
                turnos.Add(new(original, null, detenida ? EstadoTurno.EnEspera : EstadoTurno.EnTurno));
                detenida = true;
            }
        }

        var cierre = hijas.Where(h => h.Estado?.Codigo == CodigosCatalogo.Estados.Firmado)
            .OrderByDescending(h => h.FechaIngreso).FirstOrDefault();

        var estado = hijas.Any(h => h.Estado?.Codigo == CodigosCatalogo.Estados.Cancelado) ? EstadoCadena.Anulada
            : turnos.Any(t => t.Estado == EstadoTurno.Rechazado) ? EstadoCadena.Rechazada
            : cierre is not null ? EstadoCadena.Completada
            : turnos.Count > 0 && turnos.All(t => t.Estado == EstadoTurno.Firmado) ? EstadoCadena.PorCerrar
            : ahora > maestra.FechaVigencia ? EstadoCadena.Vencida
            : EstadoCadena.EnCurso;

        return new CadenaTurnos(maestra, turnos, estado, cierre);
    }
}
