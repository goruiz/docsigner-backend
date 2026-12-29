using DocSigner.Core.Excepciones;
using DocSigner.Features.Gestion.UsuariosEntidad;
using DocSigner.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Autenticacion.Contrasena;

/// <summary>
/// Genera el enlace de recuperación. No revela si el correo existe: responde igual en todos los casos y el envío ocurre en
/// segundo plano para que tampoco se note por el tiempo de respuesta.
/// </summary>
public class OlvideContrasenaManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    IValidator<OlvideContrasenaSolicitudDto> validador,
    IServiceScopeFactory ambitos,
    ILogger<OlvideContrasenaManejador> logger)
{
    public static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(60);

    /// <summary>No se envía otro correo al mismo usuario antes de este tiempo.</summary>
    public static readonly TimeSpan EsperaEntreEnvios = TimeSpan.FromMinutes(2);

    public async Task EjecutarAsync(OlvideContrasenaSolicitudDto solicitud, CancellationToken cancellationToken = default)
    {
        var resultado = await validador.ValidateAsync(solicitud, cancellationToken);
        if (!resultado.IsValid)
            throw new ValidacionAppException(resultado.Errors);

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var email = ReglasUsuarioEntidad.NormalizarEmail(solicitud.Email);
        var usuario = await db.UsuariosEntidad
            .FirstOrDefaultAsync(u => !u.EsEliminado && u.EstaActivo && u.Email.ToLower() == email, cancellationToken);
        if (usuario is null || usuario.TokenRestablecimientoExpira > DateTime.UtcNow + Vigencia - EsperaEntreEnvios)
            return;

        var token = TokenRestablecimiento.Generar();
        usuario.TokenRestablecimientoHash = TokenRestablecimiento.Hash(token);
        usuario.TokenRestablecimientoExpira = DateTime.UtcNow + Vigencia;
        await db.SaveChangesAsync(cancellationToken);

        _ = Task.Run(async () =>
        {
            try
            {
                await using var ambito = ambitos.CreateAsyncScope();
                await ambito.ServiceProvider.GetRequiredService<CorreosDeAcceso>()
                    .EnviarEnlaceRestablecimientoAsync(usuario, token, Vigencia);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "No se pudo enviar el correo de recuperación al usuario {UsuarioId}.", usuario.Id);
            }
        }, CancellationToken.None);
    }
}
