namespace DocSigner.Features.Autenticacion;

/// <summary>Configuración de los tokens de sesión (sección <c>Jwt</c>).</summary>
public sealed class JwtOpciones
{
    public const string Seccion = "Jwt";

    /// <summary>Clave secreta de firma (HMAC-SHA256), de al menos 32 caracteres. Nunca se versiona fuera de desarrollo.</summary>
    public string Clave { get; set; } = string.Empty;

    public string Emisor { get; set; } = "DocSigner";

    public string Audiencia { get; set; } = "DocSigner";

    public int MinutosExpiracion { get; set; } = 480;
}

/// <summary>Administrador que se garantiza al arrancar (sección <c>Autenticacion:AdministradorInicial</c>).</summary>
public sealed class AdministradorInicialOpciones
{
    public const string Seccion = "Autenticacion:AdministradorInicial";

    public string Email { get; set; } = string.Empty;

    public string Contrasena { get; set; } = string.Empty;

    /// <summary>Si es <c>true</c>, al arrancar la contraseña vuelve a la configurada. Solo para desarrollo.</summary>
    public bool Restablecer { get; set; }
}
