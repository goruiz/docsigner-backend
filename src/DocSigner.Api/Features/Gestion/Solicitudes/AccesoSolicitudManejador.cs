using System.Security.Claims;
using DocSigner.Features.Autenticacion;
using DocSigner.Features.Gestion.Entidades.ObtenerEntidadesPermitidasPorUsuario;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.Solicitudes;

/// <summary>Un visualizador solo ve las solicitudes de las entidades de sus grupos; un administrador, todas.</summary>
public class AccesoSolicitudManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    ObtenerEntidadesPermitidasPorUsuarioManejador entidadesPermitidas)
{
    public async Task<bool> PuedeVerAsync(ClaimsPrincipal sesion, string guid, CancellationToken cancellationToken)
    {
        // Un guid mal formado lo rechaza el caso de uso con su propio mensaje.
        if (sesion.EsAdministrador() || !Guid.TryParse(guid, out var id))
            return true;

        var permitidas = await entidadesPermitidas.EjecutarAsync(
            new EntidadesPermitidasSolicitudDto { UsuarioId = sesion.ObtenerUsuarioEntidadId(), Email = sesion.ObtenerEmailSesion() },
            cancellationToken);
        if (permitidas is null)
            return true;

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var entidadId = await db.Solicitudes.AsNoTracking()
            .Where(s => s.IdDependiente == id || s.Id == id)
            .OrderBy(s => s.IdDependiente == id ? 0 : 1)
            .Select(s => (Guid?)s.EntidadId)
            .FirstOrDefaultAsync(cancellationToken);

        return entidadId is { } entidad && permitidas.Contains(entidad);
    }
}
