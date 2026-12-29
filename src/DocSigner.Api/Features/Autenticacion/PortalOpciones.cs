namespace DocSigner.Features.Autenticacion;

/// <summary>Dirección del portal web, usada en los enlaces de los correos de acceso (sección <c>Portal</c>).</summary>
public sealed class PortalOpciones
{
    public const string Seccion = "Portal";

    /// <summary>P. ej. <c>https://firmas.empresa.com</c>. Sin ella no se puede enviar el enlace de recuperación.</summary>
    public string UrlBase { get; set; } = string.Empty;

    /// <summary>Dirección absoluta de una ruta del portal, o <c>null</c> si no está configurado.</summary>
    public string? Enlace(string ruta) =>
        string.IsNullOrWhiteSpace(UrlBase) ? null : $"{UrlBase.Trim().TrimEnd('/')}/{ruta}";
}
