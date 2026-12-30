using System.Security.Claims;
using System.Text.Encodings.Web;
using DocSigner.Features.Autenticacion;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DocSigner.Tests.Infra;

/// <summary>
/// Sustituye al token real en las pruebas que no tratan de autenticación: toda petición llega como administrador,
/// salvo que <see cref="ComoVisualizador"/> indique otra cosa.
/// </summary>
public sealed class AutenticacionDePrueba(IOptionsMonitor<AuthenticationSchemeOptions> opciones, ILoggerFactory logger, UrlEncoder codificador)
    : AuthenticationHandler<AuthenticationSchemeOptions>(opciones, logger, codificador)
{
    public const string Esquema = "Prueba";

    /// <summary>Id de usuario del administrador de prueba.</summary>
    public const int IdAdministrador = 1000;

    private const string CabeceraId = "X-Prueba-Visor-Id";
    private const string CabeceraEmail = "X-Prueba-Visor-Email";

    /// <summary>Las siguientes peticiones del cliente llegan como ese visualizador.</summary>
    public static void ComoVisualizador(HttpClient cliente, int id, string email)
    {
        ComoAdministrador(cliente);
        cliente.DefaultRequestHeaders.Add(CabeceraId, id.ToString());
        cliente.DefaultRequestHeaders.Add(CabeceraEmail, email);
    }

    public static void ComoAdministrador(HttpClient cliente)
    {
        cliente.DefaultRequestHeaders.Remove(CabeceraId);
        cliente.DefaultRequestHeaders.Remove(CabeceraEmail);
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var visor = Request.Headers[CabeceraId].ToString();
        var identidad = new ClaimsIdentity(
            visor.Length == 0
                ? [new Claim(Sesion.ClaimUsuarioEntidad, IdAdministrador.ToString()), new Claim(Sesion.ClaimId, Sesion.IdAuditoria(IdAdministrador).ToString()),
                    new Claim(Sesion.ClaimEmail, "admin@docsigner.example"), new Claim(Sesion.ClaimRol, "Administrador")]
                : [new Claim(Sesion.ClaimUsuarioEntidad, visor), new Claim(Sesion.ClaimId, Sesion.IdAuditoria(int.Parse(visor)).ToString()),
                    new Claim(Sesion.ClaimEmail, Request.Headers[CabeceraEmail].ToString()),
                    new Claim(Sesion.ClaimRol, "Usuario")],
            Esquema, Sesion.ClaimEmail, Sesion.ClaimRol);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identidad), Esquema)));
    }
}
