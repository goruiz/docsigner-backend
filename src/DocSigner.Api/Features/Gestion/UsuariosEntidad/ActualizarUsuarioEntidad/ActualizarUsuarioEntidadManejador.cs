using DocSigner.Core.Excepciones;
using DocSigner.Core.Seguridad;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Autenticacion;
using DocSigner.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.UsuariosEntidad.ActualizarUsuarioEntidad;

/// <summary>Actualiza parcialmente un usuario: solo se modifican los campos presentes en la solicitud. El correo sigue siendo único.</summary>
public class ActualizarUsuarioEntidadManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    IValidator<ActualizarUsuarioEntidadSolicitudDto> validador,
    IUsuarioActual usuarioActual)
{
    public async Task<UsuarioEntidadRespuestaDto> EjecutarAsync(ActualizarUsuarioEntidadSolicitudDto solicitud, CancellationToken cancellationToken = default)
    {
        var resultado = await validador.ValidateAsync(solicitud, cancellationToken);
        if (!resultado.IsValid)
            throw new ValidacionAppException(resultado.Errors);

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();

        var usuario = await db.UsuariosEntidad.FirstOrDefaultAsync(u => u.Id == solicitud.Id && !u.EsEliminado, cancellationToken)
            ?? throw new NotFoundAppException($"No existe el usuario con id {solicitud.Id}.");

        if (solicitud.Nombres is not null) usuario.Nombres = solicitud.Nombres.Trim();
        if (solicitud.Apellidos is not null) usuario.Apellidos = solicitud.Apellidos.Trim();

        if (solicitud.Email is not null)
        {
            if (await ReglasUsuarioEntidad.ExisteEmailAsync(db, solicitud.Email, usuario.Id, cancellationToken))
                throw ReglasUsuarioEntidad.EmailDuplicado(solicitud.Email);
            if (ReglasUsuarioEntidad.NormalizarEmail(solicitud.Email) != ReglasUsuarioEntidad.NormalizarEmail(usuario.Email))
            {
                // Un enlace enviado al correo anterior no debe seguir sirviendo.
                usuario.TokenRestablecimientoHash = null;
                usuario.TokenRestablecimientoExpira = null;
            }
            usuario.Email = solicitud.Email.Trim();
        }

        if (solicitud.PermisoVisualizacionId.HasValue)
        {
            var nuevo = await ReglasUsuarioEntidad.ObtenerPermisoAsync(db, solicitud.PermisoVisualizacionId.Value, cancellationToken);
            usuario.PermisoVisualizacionId = nuevo.Id;
        }

        if (solicitud.EstaActivo.HasValue) usuario.EstaActivo = solicitud.EstaActivo.Value;

        // La que un administrador pone a otra persona es temporal.
        if (solicitud.Contrasena is not null)
            Contrasenas.Asignar(usuario, solicitud.Contrasena,
                temporal: usuarioActual.ObtenerId() != Sesion.IdAuditoria(usuario.Id));

        usuario.FechaModificacion = FechaEcuador.Ahora;
        usuario.ModificadoPor = usuarioActual.ObtenerId();

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            if (solicitud.Email is not null && await ReglasUsuarioEntidad.ExisteEmailAsync(db, solicitud.Email, usuario.Id, cancellationToken))
                throw ReglasUsuarioEntidad.EmailDuplicado(solicitud.Email);
            throw;
        }

        var permiso = await db.PermisosVisualizacion.AsNoTracking().FirstAsync(p => p.Id == usuario.PermisoVisualizacionId, cancellationToken);
        return UsuarioEntidadRespuestaDto.Desde(usuario, permiso);
    }
}
