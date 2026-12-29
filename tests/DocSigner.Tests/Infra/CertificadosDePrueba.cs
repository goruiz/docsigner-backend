using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PdfSharp.Pdf;

namespace DocSigner.Tests.Infra;

/// <summary>Genera en memoria certificadoras y archivos .p12 con la forma de los que se emiten en Ecuador.</summary>
public static class CertificadosDePrueba
{
    public const string Clave = "clave-prueba";

    /// <summary>Extensión en la que Security Data publica la cédula del titular.</summary>
    public const string OidCedula = "1.3.6.1.4.1.37746.3.1";

    public static X509Certificate2 CrearAutoridad(string nombre = "CN=Certificadora de Prueba")
    {
        using var rsa = RSA.Create(2048);
        var peticion = new CertificateRequest(nombre, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        peticion.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        peticion.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        peticion.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(peticion.PublicKey, false));
        return peticion.CreateSelfSigned(DateTimeOffset.Now.AddYears(-2), DateTimeOffset.Now.AddYears(5));
    }

    public static byte[] CrearP12(
        string? cedula = "0912345678",
        X509Certificate2? autoridad = null,
        DateTimeOffset? desde = null,
        DateTimeOffset? hasta = null,
        X509KeyUsageFlags uso = X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation,
        string nombre = "CN=ANA PEREZ",
        string clave = Clave)
    {
        using var rsa = RSA.Create(2048);
        var peticion = new CertificateRequest(nombre, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        peticion.CertificateExtensions.Add(new X509KeyUsageExtension(uso, true));
        if (cedula is not null)
        {
            var valor = new AsnWriter(AsnEncodingRules.DER);
            valor.WriteCharacterString(UniversalTagNumber.UTF8String, cedula);
            peticion.CertificateExtensions.Add(new X509Extension(OidCedula, valor.Encode(), false));
        }

        var inicio = desde ?? DateTimeOffset.Now.AddDays(-1);
        var fin = hasta ?? DateTimeOffset.Now.AddYears(1);
        if (autoridad is null)
        {
            using var autofirmado = peticion.CreateSelfSigned(inicio, fin);
            return autofirmado.Export(X509ContentType.Pkcs12, clave);
        }

        using var emitido = peticion.Create(autoridad, inicio, fin, RandomNumberGenerator.GetBytes(8));
        using var conClave = emitido.CopyWithPrivateKey(rsa);
        return conClave.Export(X509ContentType.Pkcs12, clave);
    }

    public static byte[] CrearPdf(int paginas = 1)
    {
        var documento = new PdfDocument();
        for (var i = 0; i < paginas; i++)
            documento.AddPage();
        using var salida = new MemoryStream();
        documento.Save(salida, false);
        return salida.ToArray();
    }
}
