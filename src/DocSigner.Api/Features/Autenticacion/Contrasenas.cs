using DocSigner.Features.Gestion.Dominio;
using FluentValidation;
using Microsoft.AspNetCore.Identity;

namespace DocSigner.Features.Autenticacion;

/// <summary>Reglas, cifrado (PBKDF2 con sal, de ASP.NET Core Identity) y asignación de contraseñas.</summary>
public static class Contrasenas
{
    public const int LongitudMinima = 8;
    public const int LongitudMaxima = 100;

    private static readonly PasswordHasher<UsuarioEntidad> Cifrador = new();

    /// <summary>Hash de referencia para que un correo inexistente tarde lo mismo en responder que uno real.</summary>
    private static readonly string HashSenuelo = Cifrador.HashPassword(null!, Guid.NewGuid().ToString());

    /// <summary>Política que debe cumplir una contraseña nueva.</summary>
    public static IRuleBuilderOptions<T, string> CumplePolitica<T>(this IRuleBuilder<T, string> regla) =>
        regla.NotEmpty().WithMessage("El campo Contrasena es obligatorio.")
            .MinimumLength(LongitudMinima).WithMessage($"La contraseña debe tener al menos {LongitudMinima} caracteres.")
            .MaximumLength(LongitudMaxima).WithMessage($"La contraseña no puede superar {LongitudMaxima} caracteres.")
            .Matches(@"\p{Lu}").WithMessage("La contraseña debe incluir una letra mayúscula.")
            .Matches(@"\p{Ll}").WithMessage("La contraseña debe incluir una letra minúscula.")
            .Matches(@"\d").WithMessage("La contraseña debe incluir un número.");

    /// <summary>Guarda el hash, desbloquea la cuenta e invalida las sesiones abiertas.</summary>
    public static void Asignar(UsuarioEntidad usuario, string contrasena)
    {
        usuario.PasswordHash = Cifrador.HashPassword(usuario, contrasena);
        usuario.SelloSeguridad = Guid.NewGuid();
        usuario.IntentosFallidos = 0;
        usuario.BloqueadoHasta = null;
    }

    public static bool Verificar(UsuarioEntidad? usuario, string contrasena)
    {
        var coincide = Cifrador.VerifyHashedPassword(usuario!, usuario?.PasswordHash ?? HashSenuelo, contrasena)
                       != PasswordVerificationResult.Failed;
        return coincide && usuario?.PasswordHash is not null;
    }
}
