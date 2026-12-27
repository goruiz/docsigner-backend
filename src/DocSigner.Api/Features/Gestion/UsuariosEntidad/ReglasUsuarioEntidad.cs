using DocSigner.Core.Excepciones;
using DocSigner.Features.Gestion.Dominio;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.UsuariosEntidad;

/// <summary>Reglas compartidas por los casos de uso de usuarios (correo único, permiso existente).</summary>
public static class ReglasUsuarioEntidad
{
    /// <summary>Normaliza el correo para comparar: recorta y pasa a minúsculas.</summary>
    public static string NormalizarEmail(string email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>Indica si ya existe un usuario no eliminado con ese correo (sin distinguir mayúsculas), excluyendo opcionalmente un id.</summary>
    public static Task<bool> ExisteEmailAsync(BddDocSignerContext db, string email, int? excluirId, CancellationToken cancellationToken)
    {
        var normalizado = NormalizarEmail(email);
        return db.UsuariosEntidad.AnyAsync(
            u => !u.EsEliminado && u.Email.ToLower() == normalizado && (excluirId == null || u.Id != excluirId),
            cancellationToken);
    }

    /// <summary>Obtiene el permiso o lanza <see cref="ReglaNegocioException"/> si no existe.</summary>
    public static async Task<PermisoVisualizacion> ObtenerPermisoAsync(BddDocSignerContext db, int permisoId, CancellationToken cancellationToken) =>
        await db.PermisosVisualizacion.AsNoTracking().FirstOrDefaultAsync(p => p.Id == permisoId, cancellationToken)
        ?? throw new ReglaNegocioException("El permiso de visualización indicado no existe.");

    public static ReglaNegocioException EmailDuplicado(string email) =>
        new($"Ya existe un usuario con el correo '{email.Trim()}'.");
}
