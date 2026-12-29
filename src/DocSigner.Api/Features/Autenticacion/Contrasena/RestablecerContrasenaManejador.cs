using DocSigner.Core.Excepciones;
using DocSigner.Core.Utilitarios;
using DocSigner.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Autenticacion.Contrasena;

/// <summary>Asigna una contraseña nueva a quien presenta un enlace de recuperación vigente. El enlace sirve una vez.</summary>
public class RestablecerContrasenaManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    IValidator<RestablecerContrasenaSolicitudDto> validador)
{
    public const string EnlaceInvalido = "El enlace no es válido o ya venció. Solicite uno nuevo.";

    public async Task EjecutarAsync(RestablecerContrasenaSolicitudDto solicitud, CancellationToken cancellationToken = default)
    {
        var resultado = await validador.ValidateAsync(solicitud, cancellationToken);
        if (!resultado.IsValid)
            throw new ValidacionAppException(resultado.Errors);

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var hash = TokenRestablecimiento.Hash(solicitud.Token);
        var usuario = await db.UsuariosEntidad.FirstOrDefaultAsync(
            u => !u.EsEliminado && u.EstaActivo && u.TokenRestablecimientoHash == hash
                && u.TokenRestablecimientoExpira > DateTime.UtcNow,
            cancellationToken)
            ?? throw new ReglaNegocioException(EnlaceInvalido);

        Contrasenas.Asignar(usuario, solicitud.ContrasenaNueva);
        usuario.FechaModificacion = FechaEcuador.Ahora;
        usuario.ModificadoPor = Sesion.IdAuditoria(usuario.Id);
        await db.SaveChangesAsync(cancellationToken);
    }
}
