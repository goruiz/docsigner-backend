using DocSigner.Core.Excepciones;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Autenticacion.IniciarSesion;
using DocSigner.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DocSigner.Features.Autenticacion.Contrasena;

/// <summary>Cambia la contraseña del usuario de la sesión y devuelve un token nuevo (los anteriores dejan de valer).</summary>
public class CambiarContrasenaManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    IValidator<CambiarContrasenaSolicitudDto> validador,
    IOptions<JwtOpciones> jwt)
{
    public async Task<IniciarSesionRespuestaDto> EjecutarAsync(int usuarioId, CambiarContrasenaSolicitudDto solicitud, CancellationToken cancellationToken = default)
    {
        var resultado = await validador.ValidateAsync(solicitud, cancellationToken);
        if (!resultado.IsValid)
            throw new ValidacionAppException(resultado.Errors);

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var usuario = await db.UsuariosEntidad.Include(u => u.PermisoVisualizacion)
            .FirstOrDefaultAsync(u => u.Id == usuarioId && !u.EsEliminado && u.EstaActivo, cancellationToken)
            ?? throw new NotFoundAppException("No existe el usuario de la sesión.");

        // Con 400 y no 401: un 401 haría que el portal cerrara la sesión.
        if (!Contrasenas.Verificar(usuario, solicitud.ContrasenaActual))
            throw new ReglaNegocioException("La contraseña actual no es correcta.");

        Contrasenas.Asignar(usuario, solicitud.ContrasenaNueva);
        usuario.FechaModificacion = FechaEcuador.Ahora;
        usuario.ModificadoPor = Sesion.IdAuditoria(usuario.Id);
        await db.SaveChangesAsync(cancellationToken);

        return IniciarSesionRespuestaDto.Para(usuario, jwt.Value);
    }
}
