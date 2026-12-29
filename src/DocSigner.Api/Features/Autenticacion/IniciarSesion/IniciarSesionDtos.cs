using DocSigner.Features.Gestion.Dominio;
using FluentValidation;

namespace DocSigner.Features.Autenticacion.IniciarSesion;

public class IniciarSesionSolicitudDto
{
    /// <summary>Correo, o la parte anterior a la <c>@</c>.</summary>
    public string Email { get; set; }
    public string Contrasena { get; set; }
}

public sealed record UsuarioSesionDto(
    int Id, string Email, string Nombres, string Apellidos, string Rol, bool DebeCambiarContrasena = false);

public sealed record MenuSesionDto(string Descripcion, string Icono, string Ruta);

public sealed record IniciarSesionRespuestaDto(string Token, DateTime ExpiraEn, UsuarioSesionDto Usuario)
{
    /// <summary>Emite el token del usuario (requiere <c>PermisoVisualizacion</c> cargado).</summary>
    public static IniciarSesionRespuestaDto Para(UsuarioEntidad usuario, JwtOpciones opciones)
    {
        var (token, expira) = Sesion.EmitirToken(usuario, opciones);
        return new(token, expira, new UsuarioSesionDto(usuario.Id, usuario.Email, usuario.Nombres, usuario.Apellidos,
            usuario.PermisoVisualizacion.Descripcion, usuario.DebeCambiarContrasena));
    }
}

/// <summary>Al entrar solo se valida el formato: la política de contraseñas se aplica al crearlas.</summary>
public class IniciarSesionValidador : AbstractValidator<IniciarSesionSolicitudDto>
{
    public IniciarSesionValidador()
    {
        RuleFor(x => x.Email).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("El campo Email es obligatorio.")
            .MaximumLength(200).WithMessage("El campo Email no puede superar 200 caracteres.");
        RuleFor(x => x.Contrasena).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("El campo Contrasena es obligatorio.")
            .MaximumLength(Contrasenas.LongitudMaxima)
            .WithMessage($"El campo Contrasena no puede superar {Contrasenas.LongitudMaxima} caracteres.");
    }
}
