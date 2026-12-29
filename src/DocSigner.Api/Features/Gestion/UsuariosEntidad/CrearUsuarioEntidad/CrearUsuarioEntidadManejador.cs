using DocSigner.Core.Excepciones;
using DocSigner.Core.Seguridad;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Autenticacion;
using DocSigner.Features.Gestion.Dominio;
using DocSigner.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.UsuariosEntidad.CrearUsuarioEntidad;

/// <summary>
/// Crea un usuario del portal y le envía por correo su clave temporal. Reglas: campos obligatorios, correo válido y único,
/// permiso existente. Si el correo falla, el usuario queda creado y puede usar «Olvidé mi contraseña».
/// </summary>
public class CrearUsuarioEntidadManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    IValidator<CrearUsuarioEntidadSolicitudDto> validador,
    IUsuarioActual usuarioActual,
    CorreosDeAcceso correos,
    ILogger<CrearUsuarioEntidadManejador> logger)
{
    public async Task<UsuarioEntidadRespuestaDto> EjecutarAsync(CrearUsuarioEntidadSolicitudDto solicitud, CancellationToken cancellationToken = default)
    {
        var resultado = await validador.ValidateAsync(solicitud, cancellationToken);
        if (!resultado.IsValid)
            throw new ValidacionAppException(resultado.Errors);

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();

        var permiso = await ReglasUsuarioEntidad.ObtenerPermisoAsync(db, solicitud.PermisoVisualizacionId, cancellationToken);
        if (await ReglasUsuarioEntidad.ExisteEmailAsync(db, solicitud.Email, null, cancellationToken))
            throw ReglasUsuarioEntidad.EmailDuplicado(solicitud.Email);

        var usuario = new UsuarioEntidad
        {
            Nombres = solicitud.Nombres.Trim(),
            Apellidos = solicitud.Apellidos.Trim(),
            Email = solicitud.Email.Trim(),
            PermisoVisualizacionId = permiso.Id,
            EstaActivo = solicitud.EstaActivo,
            FechaCreacion = FechaEcuador.Ahora,
            CreadoPor = usuarioActual.ObtenerId()
        };

        var claveTemporal = Contrasenas.GenerarTemporal();
        Contrasenas.Asignar(usuario, claveTemporal, temporal: true);
        db.UsuariosEntidad.Add(usuario);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Carrera entre dos altas con el mismo correo: lo detecta el índice único.
            if (await ReglasUsuarioEntidad.ExisteEmailAsync(db, solicitud.Email, usuario.Id, cancellationToken))
                throw ReglasUsuarioEntidad.EmailDuplicado(solicitud.Email);
            throw;
        }

        var respuesta = UsuarioEntidadRespuestaDto.Desde(usuario, permiso);
        try
        {
            await correos.EnviarClaveTemporalAsync(usuario, claveTemporal, cancellationToken);
            respuesta.CorreoEnviado = true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo enviar la clave temporal al usuario {UsuarioId}.", usuario.Id);
            respuesta.CorreoEnviado = false;
        }

        return respuesta;
    }
}
