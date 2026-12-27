using DocSigner.Core.Excepciones;
using DocSigner.Core.Seguridad;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Gestion.Dominio;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.Grupos.AgregarUsuarioAGrupo;

/// <summary>
/// Asigna un usuario a un grupo. Si ya existía una asignación desactivada la reactiva; si ya estaba activa lanza
/// <see cref="ReglaNegocioException"/> (no se duplican asignaciones).
/// </summary>
public class AgregarUsuarioAGrupoManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    FluentValidation.IValidator<GrupoUsuarioSolicitudDto> validador,
    IUsuarioActual usuarioActual)
{
    public async Task EjecutarAsync(GrupoUsuarioSolicitudDto solicitud, CancellationToken cancellationToken = default)
    {
        var resultado = await validador.ValidateAsync(solicitud, cancellationToken);
        if (!resultado.IsValid)
            throw new ValidacionAppException(resultado.Errors);

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var grupo = await ReglasGrupo.ObtenerGrupoAsync(db, solicitud.GrupoId, cancellationToken);
        var usuario = await ReglasGrupo.ObtenerUsuarioAsync(db, solicitud.EntidadUsuarioId, cancellationToken);

        var asignacion = await db.GruposUsuarioEntidad.FirstOrDefaultAsync(a => a.GrupoId == grupo.Id && a.UsuarioEntidadId == usuario.Id, cancellationToken);
        if (asignacion is null)
        {
            db.GruposUsuarioEntidad.Add(new GrupoUsuarioEntidad
            {
                GrupoId = grupo.Id,
                UsuarioEntidadId = usuario.Id,
                ConexionActiva = true,
                FechaCreacion = FechaEcuador.Ahora,
                CreadoPor = usuarioActual.ObtenerId()
            });
        }
        else if (asignacion.ConexionActiva)
        {
            throw new ReglaNegocioException("El usuario ya está asignado al grupo.");
        }
        else
        {
            asignacion.ConexionActiva = true;
            asignacion.FechaModificacion = FechaEcuador.Ahora;
            asignacion.ModificadoPor = usuarioActual.ObtenerId();
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
