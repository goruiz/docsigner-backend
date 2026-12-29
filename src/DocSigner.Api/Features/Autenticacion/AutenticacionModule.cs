using System.Security.Claims;
using System.Threading.RateLimiting;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Autenticacion.Contrasena;
using DocSigner.Features.Autenticacion.IniciarSesion;
using DocSigner.Features.Gestion.Dominio;
using DocSigner.Features.Gestion.UsuariosEntidad;
using DocSigner.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DocSigner.Features.Autenticacion;

/// <summary>Inicio de sesión con correo y contraseña, tokens JWT y políticas de autorización.</summary>
public static class AutenticacionModule
{
    private const string LimiteLogin = "login";

    public static IServiceCollection AddAutenticacion(this IServiceCollection services, IConfiguration configuracion)
    {
        services.AddOptions<JwtOpciones>().Bind(configuracion.GetSection(JwtOpciones.Seccion))
            .Validate(o => o.Clave.Length >= 32, "Jwt:Clave es obligatoria y debe tener al menos 32 caracteres (variable de entorno Jwt__Clave).")
            .Validate(o => o.MinutosExpiracion > 0, "Jwt:MinutosExpiracion debe ser mayor que cero.")
            .ValidateOnStart();
        services.AddOptions<AdministradorInicialOpciones>().Bind(configuracion.GetSection(AdministradorInicialOpciones.Seccion));

        services.AddOptions<PortalOpciones>().Bind(configuracion.GetSection(PortalOpciones.Seccion));
        services.AddScoped<CorreosDeAcceso>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.ConfigureOptions<ConfigurarJwtBearer>();
        services.AddAuthorizationBuilder()
            // Todo lo que solo pide sesión rechaza además a quien aún tiene la contraseña temporal.
            .SetDefaultPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireAssertion(c => !c.User.HasClaim(x => x.Type == Sesion.ClaimCambioPendiente))
                .Build())
            .AddPolicy(Sesion.PoliticaSesionIniciada, p => p.RequireAuthenticatedUser())
            .AddPolicy(Sesion.PoliticaAdministrador, p => p.RequireRole(PermisoVisualizacion.DescripcionAdministrador));

        // Frena la prueba masiva de contraseñas desde una misma dirección (además del bloqueo por cuenta).
        services.AddRateLimiter(opciones =>
        {
            opciones.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            opciones.OnRejected = async (contexto, cancellationToken) =>
                await contexto.HttpContext.Response.WriteAsJsonAsync(
                    new { mensaje = "Demasiados intentos. Espere un minuto y vuelva a probar." }, cancellationToken);
            opciones.AddPolicy(LimiteLogin, contexto => RateLimitPartition.GetFixedWindowLimiter(
                contexto.Connection.RemoteIpAddress?.ToString() ?? "local",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
        });

        return services;
    }

    /// <summary>Mapea <c>/api/docsigner/auth</c>: inicio de sesión, contraseñas, <c>perfil</c> y <c>menu</c>.</summary>
    public static IEndpointRouteBuilder MapAutenticacion(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/api/docsigner/auth").WithTags("DocSigner - Autenticacion");

        grupo.MapPost("/login", async (IniciarSesionSolicitudDto solicitud, IniciarSesionManejador manejador, CancellationToken ct) =>
            {
                var respuesta = await manejador.EjecutarAsync(solicitud, ct);
                return respuesta is null
                    ? Results.Json(new { mensaje = "Correo o contraseña incorrectos. Tras 5 intentos fallidos la cuenta se bloquea 15 minutos." },
                        statusCode: StatusCodes.Status401Unauthorized)
                    : Results.Ok(respuesta);
            })
            .WithName("IniciarSesion")
            .WithSummary("Inicia sesión y devuelve el token de acceso.")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteLogin)
            .Produces<IniciarSesionRespuestaDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        grupo.MapPost("/cambiar-contrasena", async (CambiarContrasenaSolicitudDto solicitud, ClaimsPrincipal sesion,
                CambiarContrasenaManejador manejador, CancellationToken ct) =>
                Results.Ok(await manejador.EjecutarAsync(sesion.ObtenerUsuarioEntidadId(), solicitud, ct)))
            .WithName("CambiarContrasena")
            .WithSummary("Cambia la contraseña propia y devuelve un token nuevo.")
            .RequireAuthorization(Sesion.PoliticaSesionIniciada)
            .RequireRateLimiting(LimiteLogin)
            .Produces<IniciarSesionRespuestaDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        grupo.MapPost("/olvide-contrasena", async (OlvideContrasenaSolicitudDto solicitud, OlvideContrasenaManejador manejador, CancellationToken ct) =>
            {
                await manejador.EjecutarAsync(solicitud, ct);
                return Results.Ok(new { mensaje = "Si el correo está registrado, recibirá un enlace para restablecer su contraseña." });
            })
            .WithName("OlvideContrasena")
            .WithSummary("Envía por correo el enlace de recuperación.")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteLogin)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);

        grupo.MapPost("/restablecer-contrasena", async (RestablecerContrasenaSolicitudDto solicitud, RestablecerContrasenaManejador manejador, CancellationToken ct) =>
            {
                await manejador.EjecutarAsync(solicitud, ct);
                return Results.Ok(new { mensaje = "Contraseña actualizada. Ya puede iniciar sesión." });
            })
            .WithName("RestablecerContrasena")
            .WithSummary("Define una contraseña nueva con el enlace de recuperación.")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteLogin)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);

        grupo.MapGet("/perfil", async (ClaimsPrincipal sesion, IFabricaContextoBaseDatos fabrica, CancellationToken ct) =>
            {
                await using var db = await fabrica.CrearDbContextDocSignerAsync();
                var id = sesion.ObtenerUsuarioEntidadId();
                return Results.Ok(await db.UsuariosEntidad.AsNoTracking().Where(u => u.Id == id)
                    .Select(u => new UsuarioSesionDto(u.Id, u.Email, u.Nombres, u.Apellidos, u.PermisoVisualizacion.Descripcion))
                    .FirstOrDefaultAsync(ct));
            })
            .WithName("ObtenerPerfil")
            .WithSummary("Datos del usuario de la sesión actual.")
            .RequireAuthorization()
            .Produces<UsuarioSesionDto>()
            .Produces(StatusCodes.Status401Unauthorized);

        grupo.MapGet("/menu", async (ClaimsPrincipal sesion, IFabricaContextoBaseDatos fabrica, CancellationToken ct) =>
            {
                await using var db = await fabrica.CrearDbContextDocSignerAsync();
                var id = sesion.ObtenerUsuarioEntidadId();
                return Results.Ok(await db.PerfilesMenu.AsNoTracking()
                    .Where(p => !p.Menu.EsEliminado
                        && db.UsuariosEntidad.Any(u => u.Id == id && u.PermisoVisualizacionId == p.PermisoVisualizacionId))
                    .OrderBy(p => p.Menu.Orden)
                    .Select(p => new MenuSesionDto(p.Menu.Descripcion, p.Menu.Icono, p.Menu.Ruta))
                    .ToListAsync(ct));
            })
            .WithName("ObtenerMenuSesion")
            .WithSummary("Opciones de menú del perfil del usuario actual.")
            .RequireAuthorization()
            .Produces<List<MenuSesionDto>>()
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }

    /// <summary>
    /// Garantiza que exista quien pueda entrar: crea el administrador configurado, o le pone contraseña si no tiene.
    /// Solo cambia una contraseña ya establecida si <c>Restablecer</c> está activo.
    /// </summary>
    public static async Task InicializarAdministradorAsync(this WebApplication app)
    {
        var opciones = app.Services.GetRequiredService<IOptions<AdministradorInicialOpciones>>().Value;
        if (string.IsNullOrWhiteSpace(opciones.Email) || string.IsNullOrEmpty(opciones.Contrasena))
            return;

        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("AdministradorInicial");
        try
        {
            await using var ambito = app.Services.CreateAsyncScope();
            await using var db = await ambito.ServiceProvider.GetRequiredService<IFabricaContextoBaseDatos>().CrearDbContextDocSignerAsync();

            var email = ReglasUsuarioEntidad.NormalizarEmail(opciones.Email);
            var usuario = await db.UsuariosEntidad.FirstOrDefaultAsync(u => !u.EsEliminado && u.Email.ToLower() == email);
            if (usuario?.PasswordHash is not null
                && (!opciones.Restablecer || Contrasenas.Verificar(usuario, opciones.Contrasena)))
                return;

            if (usuario is null)
            {
                usuario = new UsuarioEntidad
                {
                    Nombres = "Administrador",
                    Apellidos = "Inicial",
                    Email = opciones.Email.Trim(),
                    PermisoVisualizacionId = ConstantesNegocio.PermisosDeVisualizacion.Administrador,
                    FechaCreacion = FechaEcuador.Ahora
                };
                db.UsuariosEntidad.Add(usuario);
            }

            Contrasenas.Asignar(usuario, opciones.Contrasena);
            await db.SaveChangesAsync();
            logger.LogInformation("Contraseña inicial asignada al usuario {Email}.", usuario.Email);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo preparar el administrador inicial.");
        }
    }
}
