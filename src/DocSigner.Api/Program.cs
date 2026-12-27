using DocSigner.Core.Hosting;
using DocSigner.Core.Middleware;
using DocSigner.Core.Opciones;
using DocSigner.Features.Autenticacion;
using DocSigner.Features.FirmaMasiva;
using DocSigner.Features.Firmas;
using DocSigner.Features.Gestion;
using DocSigner.Infrastructure;
using DocSigner.Infrastructure.Persistence.Desarrollo;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Configuración: appsettings.json + appsettings.{Entorno}.json + user-secrets (Development) + variables de entorno.
builder.ConfigurarKestrel();
builder.Services.AddServiciosApi(builder.Configuration, builder.Environment);
builder.Services.AddInfraestructura(builder.Configuration);
builder.Services.AddFirmas(builder.Configuration);
builder.Services.AddFirmaMasiva(builder.Configuration);
builder.Services.AddGestion(builder.Configuration);
builder.Services.AddAutenticacion(builder.Configuration);

var app = builder.Build();

// Pipeline HTTP. El manejo de errores va primero para capturar las excepciones de todo lo demás.
app.UseMiddleware<ManejadorErroresMiddleware>();
app.UseCorsDocSigner();

if (app.Services.GetRequiredService<IOptions<SwaggerOpciones>>().Value.Habilitado)
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapDocSigner();

// Solo en Development: migraciones y datos de ejemplo (usuario administrador, catálogos, solicitudes). No-op en otros entornos.
await app.InicializarDesarrolloAsync();
// En cualquier entorno, si está configurado (después de las migraciones de desarrollo).
await app.InicializarAdministradorAsync();

await app.RunAsync();

/// <summary>Ancla de ensamblado para el registro por convención, FluentValidation y las pruebas de integración.</summary>
public partial class Program { }
