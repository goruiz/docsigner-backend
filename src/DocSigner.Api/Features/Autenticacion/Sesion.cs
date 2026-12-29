using System.Security.Claims;
using System.Text;
using DocSigner.Features.Gestion.Dominio;
using DocSigner.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace DocSigner.Features.Autenticacion;

/// <summary>Nombres de los claims y de las políticas de autorización.</summary>
public static class Sesion
{
    public const string ClaimUsuarioEntidad = "uid";
    public const string ClaimId = "id";
    public const string ClaimEmail = "email";
    public const string ClaimRol = "rol";
    public const string ClaimSello = "sello";

    /// <summary>Claim presente mientras el usuario tenga una contraseña temporal.</summary>
    public const string ClaimCambioPendiente = "cambio_pendiente";

    public const string PoliticaAdministrador = "Administrador";

    /// <summary>Basta con la sesión, aunque la contraseña sea temporal (solo para cambiarla).</summary>
    public const string PoliticaSesionIniciada = "SesionIniciada";

    /// <summary>La auditoría usa Guid y los usuarios del portal, enteros: se deriva un Guid estable a partir del id.</summary>
    public static Guid IdAuditoria(int usuarioId) => new(usuarioId, 0, 0, new byte[8]);

    public static int ObtenerUsuarioEntidadId(this ClaimsPrincipal usuario) =>
        int.TryParse(usuario.FindFirst(ClaimUsuarioEntidad)?.Value, out var id) ? id : 0;

    public static string ObtenerEmailSesion(this ClaimsPrincipal usuario) => usuario.FindFirst(ClaimEmail)?.Value ?? string.Empty;

    public static bool EsAdministrador(this ClaimsPrincipal usuario) => usuario.IsInRole(PermisoVisualizacion.DescripcionAdministrador);

    public static SymmetricSecurityKey Clave(JwtOpciones opciones) => new(Encoding.UTF8.GetBytes(opciones.Clave));

    /// <summary>Emite el token de sesión. El rol no viaja en él: se lee de la base en cada petición.</summary>
    public static (string Token, DateTime ExpiraEn) EmitirToken(UsuarioEntidad usuario, JwtOpciones opciones)
    {
        var expira = DateTime.UtcNow.AddMinutes(opciones.MinutosExpiracion);
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = opciones.Emisor,
            Audience = opciones.Audiencia,
            Expires = expira,
            SigningCredentials = new SigningCredentials(Clave(opciones), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [ClaimUsuarioEntidad] = usuario.Id.ToString(),
                [ClaimId] = IdAuditoria(usuario.Id).ToString(),
                [ClaimEmail] = usuario.Email,
                [ClaimSello] = usuario.SelloSeguridad.ToString()
            }
        });
        return (token, expira);
    }
}

/// <summary>Validación del token Bearer: firma, vigencia y que el usuario siga habilitado.</summary>
public class ConfigurarJwtBearer(IOptions<JwtOpciones> jwt) : IConfigureNamedOptions<JwtBearerOptions>
{
    public void Configure(JwtBearerOptions opciones) => Configure(JwtBearerDefaults.AuthenticationScheme, opciones);

    public void Configure(string? nombre, JwtBearerOptions opciones)
    {
        opciones.MapInboundClaims = false;
        opciones.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Value.Emisor,
            ValidAudience = jwt.Value.Audiencia,
            IssuerSigningKey = Sesion.Clave(jwt.Value),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = Sesion.ClaimEmail,
            RoleClaimType = Sesion.ClaimRol
        };
        opciones.Events = new JwtBearerEvents
        {
            OnTokenValidated = ValidarUsuarioAsync,
            OnChallenge = contexto =>
            {
                contexto.HandleResponse();
                contexto.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return contexto.Response.WriteAsJsonAsync(new { mensaje = "Inicie sesión para continuar." });
            },
            OnForbidden = contexto =>
            {
                contexto.Response.StatusCode = StatusCodes.Status403Forbidden;
                var mensaje = contexto.HttpContext.User.HasClaim(c => c.Type == Sesion.ClaimCambioPendiente)
                    ? "Debe cambiar su contraseña temporal antes de continuar."
                    : "No tiene permisos para realizar esta acción.";
                return contexto.Response.WriteAsJsonAsync(new { mensaje });
            }
        };
    }

    /// <summary>Rechaza el token si el usuario fue eliminado, desactivado o cambió su contraseña, y agrega su rol actual.</summary>
    private static async Task ValidarUsuarioAsync(TokenValidatedContext contexto)
    {
        var principal = contexto.Principal!;
        var id = principal.ObtenerUsuarioEntidadId();
        var fabrica = contexto.HttpContext.RequestServices.GetRequiredService<IFabricaContextoBaseDatos>();
        await using var db = await fabrica.CrearDbContextDocSignerAsync();

        var usuario = await db.UsuariosEntidad.AsNoTracking()
            .Where(u => u.Id == id && !u.EsEliminado && u.EstaActivo)
            .Select(u => new { u.SelloSeguridad, u.DebeCambiarContrasena, u.PermisoVisualizacion.Descripcion })
            .FirstOrDefaultAsync(contexto.HttpContext.RequestAborted);

        if (usuario is null || principal.FindFirst(Sesion.ClaimSello)?.Value != usuario.SelloSeguridad.ToString())
        {
            contexto.Fail("La sesión ya no es válida.");
            return;
        }

        // Con contraseña temporal no se agrega el rol, así que las políticas de rol tampoco pasan.
        ((ClaimsIdentity)principal.Identity!).AddClaim(usuario.DebeCambiarContrasena
            ? new Claim(Sesion.ClaimCambioPendiente, "true")
            : new Claim(Sesion.ClaimRol, usuario.Descripcion));
    }
}
