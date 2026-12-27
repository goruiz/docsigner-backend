using DocSigner.Core.Excepciones;
using DocSigner.Features.Firmas.Entidad;
using DocSigner.Features.Gestion.Dominio;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.Grupos;

/// <summary>Búsquedas y validaciones de existencia compartidas por los casos de uso de grupos y asignaciones.</summary>
public static class ReglasGrupo
{
    /// <summary>Obtiene (con seguimiento) un grupo no eliminado o lanza <see cref="NotFoundAppException"/>.</summary>
    public static async Task<Grupo> ObtenerGrupoAsync(BddDocSignerContext db, int grupoId, CancellationToken cancellationToken)
    {
        if (grupoId <= 0)
            throw new ValidacionAppException("El campo grupoId es obligatorio.");

        return await db.Grupos.FirstOrDefaultAsync(g => g.Id == grupoId && !g.EsEliminado, cancellationToken)
            ?? throw new NotFoundAppException($"No existe el grupo con id {grupoId}.");
    }

    /// <summary>Obtiene una entidad de firma no eliminada o lanza <see cref="NotFoundAppException"/>.</summary>
    public static async Task<EntidadFirmaEntidad> ObtenerEntidadAsync(BddDocSignerContext db, Guid entidadId, CancellationToken cancellationToken)
    {
        if (entidadId == Guid.Empty)
            throw new ValidacionAppException("El campo entidadId es obligatorio.");

        return await db.EntidadesFirma.AsNoTracking().FirstOrDefaultAsync(e => !e.EsEliminado && e.Id == entidadId, cancellationToken)
            ?? throw new NotFoundAppException($"No existe la entidad con id {entidadId}.");
    }

    /// <summary>Obtiene un usuario no eliminado o lanza <see cref="NotFoundAppException"/>.</summary>
    public static async Task<UsuarioEntidad> ObtenerUsuarioAsync(BddDocSignerContext db, int usuarioId, CancellationToken cancellationToken)
    {
        if (usuarioId <= 0)
            throw new ValidacionAppException("El campo entidadUsuarioId es obligatorio.");

        return await db.UsuariosEntidad.AsNoTracking().FirstOrDefaultAsync(u => u.Id == usuarioId && !u.EsEliminado, cancellationToken)
            ?? throw new NotFoundAppException($"No existe el usuario con id {usuarioId}.");
    }
}
