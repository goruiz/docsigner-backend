using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.Solicitud.BuscarSolicitudes;

/// <summary>Regla de visibilidad del portal: cada persona ve las solicitudes en las que es firmante.</summary>
public static class FiltroFirmante
{
    /// <summary>Solicitudes cuyo correo, o el de alguno de sus firmantes, es el indicado (sin distinguir mayúsculas).</summary>
    public static IQueryable<SolicitudEntidad> DeFirmante(this IQueryable<SolicitudEntidad> consulta, BddDocSignerContext db, string email)
    {
        var normalizado = email.Trim().ToLower();
        return consulta.Where(s => s.Email.ToLower() == normalizado
            || db.SolicitudesDetalle.Any(d => d.SolicitudId == s.Id && d.Email.ToLower() == normalizado));
    }
}
