using DocSigner.Core.Excepciones;
using DocSigner.Core.Seguridad;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Gestion.Dominio;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.Grupos.AgregarEntidadAGrupo;

/// <summary>
/// Asigna una entidad a un grupo. Si ya existía una asignación desactivada la reactiva; si ya estaba activa lanza
/// <see cref="ReglaNegocioException"/> (no se duplican asignaciones).
/// </summary>
public class AgregarEntidadAGrupoManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    FluentValidation.IValidator<GrupoEntidadSolicitudDto> validador,
    IUsuarioActual usuarioActual)
{
    public async Task EjecutarAsync(GrupoEntidadSolicitudDto solicitud, CancellationToken cancellationToken = default)
    {
        var resultado = await validador.ValidateAsync(solicitud, cancellationToken);
        if (!resultado.IsValid)
            throw new ValidacionAppException(resultado.Errors);

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var grupo = await ReglasGrupo.ObtenerGrupoAsync(db, solicitud.GrupoId, cancellationToken);
        var entidad = await ReglasGrupo.ObtenerEntidadAsync(db, solicitud.EntidadId, cancellationToken);

        var asignacion = await db.GruposEntidad.FirstOrDefaultAsync(a => a.GrupoId == grupo.Id && a.EntidadId == entidad.Id, cancellationToken);
        if (asignacion is null)
        {
            db.GruposEntidad.Add(new GrupoEntidad
            {
                GrupoId = grupo.Id,
                EntidadId = entidad.Id,
                ConexionActiva = true,
                FechaCreacion = FechaEcuador.Ahora,
                CreadoPor = usuarioActual.ObtenerId()
            });
        }
        else if (asignacion.ConexionActiva)
        {
            throw new ReglaNegocioException("La entidad ya está asignada al grupo.");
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
