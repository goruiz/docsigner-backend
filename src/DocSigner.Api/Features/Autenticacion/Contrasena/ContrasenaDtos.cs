using FluentValidation;

namespace DocSigner.Features.Autenticacion.Contrasena;

public class CambiarContrasenaSolicitudDto
{
    public string ContrasenaActual { get; set; }
    public string ContrasenaNueva { get; set; }
}

public class OlvideContrasenaSolicitudDto
{
    public string Email { get; set; }
}

public class RestablecerContrasenaSolicitudDto
{
    public string Token { get; set; }
    public string ContrasenaNueva { get; set; }
}

public class CambiarContrasenaValidador : AbstractValidator<CambiarContrasenaSolicitudDto>
{
    public CambiarContrasenaValidador()
    {
        RuleFor(x => x.ContrasenaActual).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Ingrese su contraseña actual.")
            .MaximumLength(Contrasenas.LongitudMaxima).WithMessage("La contraseña actual no es correcta.");
        RuleFor(x => x.ContrasenaNueva).Cascade(CascadeMode.Stop).CumplePolitica()
            .NotEqual(x => x.ContrasenaActual).WithMessage("La contraseña nueva debe ser distinta de la actual.");
    }
}

public class OlvideContrasenaValidador : AbstractValidator<OlvideContrasenaSolicitudDto>
{
    public OlvideContrasenaValidador()
    {
        RuleFor(x => x.Email).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("El campo Email es obligatorio.")
            .MaximumLength(200).WithMessage("El campo Email no puede superar 200 caracteres.");
    }
}

public class RestablecerContrasenaValidador : AbstractValidator<RestablecerContrasenaSolicitudDto>
{
    public RestablecerContrasenaValidador()
    {
        RuleFor(x => x.Token).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(RestablecerContrasenaManejador.EnlaceInvalido)
            .MaximumLength(100).WithMessage(RestablecerContrasenaManejador.EnlaceInvalido);
        RuleFor(x => x.ContrasenaNueva).Cascade(CascadeMode.Stop).CumplePolitica();
    }
}
