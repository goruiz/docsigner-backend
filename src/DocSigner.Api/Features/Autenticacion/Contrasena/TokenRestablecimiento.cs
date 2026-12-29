using System.Security.Cryptography;
using System.Text;

namespace DocSigner.Features.Autenticacion.Contrasena;

/// <summary>Token aleatorio de recuperación. En la base solo se guarda su hash.</summary>
public static class TokenRestablecimiento
{
    public static string Generar() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
