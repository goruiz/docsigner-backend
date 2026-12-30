using DocSigner.Features.Autenticacion;
using DocSigner.Features.FirmaMasiva;
using DocSigner.Features.Firmas;
using DocSigner.Features.Firmas.Turnos;
using DocSigner.Features.Gestion;
using DocSigner.Features.Varios;

namespace DocSigner.Core.Hosting;

/// <summary>Mapeo centralizado de los endpoints Minimal API de todos los módulos.</summary>
public static class EndpointsExtension
{
    /// <summary>
    /// Mapea todos los módulos. Todo <c>/api</c> exige un administrador; solo quedan abiertos los puntos de entrada
    /// marcados con <c>AllowAnonymous()</c> (firma pública e integraciones).
    /// </summary>
    public static WebApplication MapDocSigner(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(Sesion.PoliticaAdministrador);

        api.MapFirmas();
        api.MapFirmaMasiva();
        api.MapVarios();

        // Fuera de /api: también la usan los usuarios que no son administradores.
        app.MapFirmaTurnos();

        app.MapAutenticacion();

        // Fachada de compatibilidad con el frontend: se consume en /Gestion (sin el prefijo /api).
        app.MapGestion();

        app.MapHealthChecks("/health").WithTags("Salud");
        return app;
    }
}
