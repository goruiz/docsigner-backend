using DocSigner.Features.Autenticacion;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Firmas.Solicitud.BuscarSolicitudes;

public static class FiltroCreador
{
    /// <summary>
    /// Solicitudes que creó el usuario del portal, por su id (no por correo). El creador queda en los documentos de la
    /// solicitud original; firmar, rechazar o anular crea registros hijos, que se incluyen por <c>IdDependiente</c>.
    /// Las creadas sin sesión (integraciones externas) no tienen creador y no aparecen.
    /// </summary>
    public static IQueryable<SolicitudEntidad> DeCreador(this IQueryable<SolicitudEntidad> consulta, BddDocSignerContext db, int usuarioId)
    {
        // Sin usuario no se muestra nada: el id 0 equivaldría al Guid vacío de "sin creador".
        if (usuarioId <= 0)
            return consulta.Where(s => false);

        var creador = Sesion.IdAuditoria(usuarioId);
        return consulta.Where(s => db.Documentos.Any(d => d.CreadoPor == creador
            && (d.SolicitudId == s.Id || d.SolicitudId == s.IdDependiente
                || db.SolicitudesDetalle.Any(x => x.Id == d.SolicitudDetalleId
                    && (x.SolicitudId == s.Id || x.SolicitudId == s.IdDependiente)))));
    }
}
