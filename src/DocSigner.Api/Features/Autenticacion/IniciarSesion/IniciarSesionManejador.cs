using DocSigner.Core.Excepciones;
using DocSigner.Features.Gestion.UsuariosEntidad;
using DocSigner.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DocSigner.Features.Autenticacion.IniciarSesion;

/// <summary>Comprueba las credenciales y emite el token. Devuelve <c>null</c> si no se puede entrar, sin decir por qué.</summary>
public class IniciarSesionManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    IValidator<IniciarSesionSolicitudDto> validador,
    IOptions<JwtOpciones> jwt,
    ILogger<IniciarSesionManejador> logger)
{
    public const int IntentosMaximos = 5;
    public static readonly TimeSpan DuracionBloqueo = TimeSpan.FromMinutes(15);

    public async Task<IniciarSesionRespuestaDto> EjecutarAsync(IniciarSesionSolicitudDto solicitud, CancellationToken cancellationToken = default)
    {
        var resultado = await validador.ValidateAsync(solicitud, cancellationToken);
        if (!resultado.IsValid)
            throw new ValidacionAppException(resultado.Errors);

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var email = ReglasUsuarioEntidad.NormalizarEmail(solicitud.Email);
        var esCorreo = email.Contains('@');
        var prefijo = email + "@";
        var candidatos = await db.UsuariosEntidad.Include(u => u.PermisoVisualizacion)
            .Where(u => !u.EsEliminado && (esCorreo ? u.Email.ToLower() == email : u.Email.ToLower().StartsWith(prefijo)))
            .Take(2)
            .ToListAsync(cancellationToken);
        // Sin la @, solo vale si no hay dos usuarios con el mismo nombre.
        var usuario = candidatos.Count == 1 ? candidatos[0] : null;

        var correcta = Contrasenas.Verificar(usuario, solicitud.Contrasena);
        if (usuario is null || !usuario.EstaActivo || usuario.BloqueadoHasta > DateTime.UtcNow)
            return null;

        if (!correcta)
        {
            usuario.IntentosFallidos++;
            if (usuario.IntentosFallidos >= IntentosMaximos)
            {
                usuario.IntentosFallidos = 0;
                usuario.BloqueadoHasta = DateTime.UtcNow.Add(DuracionBloqueo);
                logger.LogWarning("Cuenta del usuario {UsuarioId} bloqueada por intentos fallidos.", usuario.Id);
            }

            await db.SaveChangesAsync(cancellationToken);
            return null;
        }

        usuario.IntentosFallidos = 0;
        usuario.BloqueadoHasta = null;
        await db.SaveChangesAsync(cancellationToken);

        var (token, expira) = Sesion.EmitirToken(usuario, jwt.Value);
        return new IniciarSesionRespuestaDto(token, expira,
            new UsuarioSesionDto(usuario.Id, usuario.Email, usuario.Nombres, usuario.Apellidos, usuario.PermisoVisualizacion.Descripcion));
    }
}
