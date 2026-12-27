using DocSigner.Features.FirmaMasiva;
using DocSigner.Features.Firmas;
using DocSigner.Features.Gestion;
using DocSigner.Features.Varios;

namespace DocSigner.Core.Hosting;

/// <summary>Mapeo centralizado de los endpoints Minimal API de todos los módulos.</summary>
public static class EndpointsExtension
{
    /// <summary>
    /// Mapea todos los módulos bajo el grupo raíz <c>/api</c>. El grupo raíz es el punto único donde añadir
    /// autenticación/autorización cuando se habilite (<c>api.RequireAuthorization()</c> se hereda a todas las rutas).
    /// </summary>
    public static WebApplication MapDocSigner(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapFirmas();
        api.MapFirmaMasiva();
        api.MapVarios();

        // Fachada de compatibilidad con el frontend: se consume en /Gestion (sin el prefijo /api).
        app.MapGestion();

        app.MapHealthChecks("/health").WithTags("Salud");
        return app;
    }
}
