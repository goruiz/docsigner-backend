using System.Security.Claims;
using DocSigner.Features.Autenticacion;
using DocSigner.Features.Firmas.Solicitud.BuscarSolicitudes;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.Solicitudes;

/// <summary>Cada persona, administrador incluido, solo abre las solicitudes en las que es firmante.</summary>
public class AccesoSolicitudManejador(IFabricaContextoBaseDatos fabricaContexto)
{
    public async Task<bool> PuedeVerAsync(ClaimsPrincipal sesion, string guid, CancellationToken cancellationToken)
    {
        // Un guid mal formado lo rechaza el caso de uso con su propio mensaje.
        if (!Guid.TryParse(guid, out var id))
            return true;

        var email = sesion.ObtenerEmailSesion();
        if (string.IsNullOrWhiteSpace(email))
            return false;

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        return await db.Solicitudes.AsNoTracking()
            .Where(s => s.IdDependiente == id || s.Id == id)
            .DeFirmante(db, email)
            .AnyAsync(cancellationToken);
    }
}
