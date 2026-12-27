using DocSigner.Core.Seguridad;
using DocSigner.Core.Utilitarios;
using DocSigner.Infrastructure.Persistence;

namespace DocSigner.Features.Gestion.Grupos.EliminarGrupo;

/// <summary>
/// Elimina lógicamente un grupo. Sus asignaciones se conservan pero dejan de conceder acceso a solicitudes
/// (las consultas de permisos solo consideran grupos no eliminados y activos).
/// </summary>
public class EliminarGrupoManejador(IFabricaContextoBaseDatos fabricaContexto, IUsuarioActual usuarioActual)
{
    public async Task EjecutarAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var grupo = await ReglasGrupo.ObtenerGrupoAsync(db, id, cancellationToken);

        grupo.EsEliminado = true;
        grupo.FechaEliminacion = FechaEcuador.Ahora;
        grupo.EliminadoPor = usuarioActual.ObtenerId();
        await db.SaveChangesAsync(cancellationToken);
    }
}
