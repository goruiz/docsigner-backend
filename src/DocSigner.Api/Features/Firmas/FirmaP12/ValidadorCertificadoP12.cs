using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using DocSigner.Core.Excepciones;
using Microsoft.Extensions.Options;

namespace DocSigner.Features.Firmas.FirmaP12;

/// <summary>Certificado abierto y ya validado. Al liberarlo se descarta la clave privada.</summary>
public sealed class CertificadoFirmante(X509Certificate2 certificado, X509Certificate2Collection contenido) : IDisposable
{
    public X509Certificate2 Certificado { get; } = certificado;

    /// <summary>Certificados intermedios que venían en el archivo; se incluyen en la firma para que se pueda verificar.</summary>
    public IEnumerable<X509Certificate2> Intermedios => contenido.Where(c => !c.HasPrivateKey);

    public string Nombre => Certificado.GetNameInfo(X509NameType.SimpleName, forIssuer: false);

    public void Dispose()
    {
        foreach (var c in contenido)
            c.Dispose();
    }
}

/// <summary>
/// Abre el .p12 del firmante y comprueba que sirva para firmar esa solicitud: clave correcta, certificado vigente, del mismo titular,
/// emitido por una entidad autorizada y no revocado. Nada del archivo ni de la clave se guarda ni se escribe en el log.
/// </summary>
public partial class ValidadorCertificadoP12(
    IOptions<FirmaP12Opciones> opciones,
    IHostEnvironment entorno,
    ILogger<ValidadorCertificadoP12> logger)
{
    private const string OidNumeroSerieSujeto = "2.5.4.5";

    // Las certificadoras de Ecuador publican la identificación del titular en una extensión propia: <su OID>.3.1 (cédula o pasaporte) y .3.11 (RUC).
    [GeneratedRegex(@"^1\.3\.6\.1\.4\.1\.\d+\.3\.(1|11)$")]
    private static partial Regex OidIdentificacion();

    [GeneratedRegex(@"^(IDC|PAS|PNO|TIN)[A-Z]{2}-")]
    private static partial Regex PrefijoIdentificacion();

    /// <summary>Devuelve el certificado listo para firmar o lanza <see cref="ReglaNegocioException"/> con el motivo.</summary>
    public CertificadoFirmante Validar(byte[] archivo, string clave, string identificacion)
    {
        var contenido = Abrir(archivo, clave);
        try
        {
            var certificado = ElegirCertificadoDeFirma(contenido);

            var ahora = DateTime.Now;
            if (ahora < certificado.NotBefore)
                throw new ReglaNegocioException("El certificado todavía no está vigente.");
            if (ahora > certificado.NotAfter)
                throw new ReglaNegocioException($"El certificado caducó el {certificado.NotAfter:dd/MM/yyyy}.");

            ComprobarTitular(certificado, identificacion);
            ComprobarEmisor(certificado, contenido);

            return new CertificadoFirmante(certificado, contenido);
        }
        catch
        {
            foreach (var c in contenido)
                c.Dispose();
            throw;
        }
    }

    private static X509Certificate2Collection Abrir(byte[] archivo, string clave)
    {
        // La clave privada vive solo en memoria (macOS no admite claves efímeras).
        var almacenamiento = OperatingSystem.IsMacOS() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet;
        try
        {
            return X509CertificateLoader.LoadPkcs12Collection(archivo, clave ?? string.Empty, almacenamiento);
        }
        catch (CryptographicException)
        {
            throw new ReglaNegocioException("No se pudo abrir el certificado. Verifique que sea un archivo .p12 o .pfx y que la clave sea correcta.");
        }
    }

    private static X509Certificate2 ElegirCertificadoDeFirma(X509Certificate2Collection contenido)
    {
        // Algunos .p12 traen además un certificado de cifrado: solo sirve el que permite firmar.
        var candidato = contenido
            .Where(c => c.HasPrivateKey && !EsDeAutoridad(c))
            .Select(c => (Certificado: c, Uso: c.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault()?.KeyUsages))
            .Where(c => c.Uso is null || (c.Uso.Value & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation)) != 0)
            .OrderByDescending(c => (c.Uso & X509KeyUsageFlags.NonRepudiation) == X509KeyUsageFlags.NonRepudiation)
            .Select(c => c.Certificado)
            .FirstOrDefault();

        return candidato ?? throw new ReglaNegocioException("El archivo no contiene un certificado de firma con su clave privada.");
    }

    private static bool EsDeAutoridad(X509Certificate2 certificado) =>
        certificado.Extensions.OfType<X509BasicConstraintsExtension>().Any(e => e.CertificateAuthority);

    private static void ComprobarTitular(X509Certificate2 certificado, string identificacion)
    {
        var declaradas = LeerIdentificaciones(certificado).ToList();
        if (declaradas.Count == 0)
            throw new ReglaNegocioException("El certificado no indica la identificación de su titular, así que no se puede usar para firmar.");

        var esperada = identificacion.Trim();
        // El RUC de una persona natural es su cédula seguida de 001.
        var coincide = declaradas.Any(d => d.Equals(esperada, StringComparison.OrdinalIgnoreCase)
            || (esperada.Length == 13 && esperada.EndsWith("001", StringComparison.Ordinal) && d == esperada[..10]));
        if (!coincide)
            throw new ReglaNegocioException("El certificado pertenece a otra persona: su identificación no coincide con la de esta solicitud.");
    }

    /// <summary>Identificaciones que el certificado declara para su titular.</summary>
    public static IEnumerable<string> LeerIdentificaciones(X509Certificate2 certificado)
    {
        var deExtensiones = certificado.Extensions
            .Where(e => e.Oid?.Value is { } oid && OidIdentificacion().IsMatch(oid))
            .Select(e => LeerTexto(e.RawData));

        var delSujeto = certificado.SubjectName.EnumerateRelativeDistinguishedNames()
            .Where(n => !n.HasMultipleElements && n.GetSingleElementType().Value == OidNumeroSerieSujeto)
            .Select(n => n.GetSingleElementValue());

        return deExtensiones.Concat(delSujeto)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => PrefijoIdentificacion().Replace(v!.Trim(), string.Empty));
    }

    /// <summary>El valor suele ser una cadena ASN.1; algunas certificadoras guardan el texto sin codificar.</summary>
    private static string LeerTexto(byte[] datos)
    {
        try
        {
            var lector = new AsnReader(datos, AsnEncodingRules.BER);
            var etiqueta = lector.PeekTag();
            if (etiqueta.TagClass == TagClass.Universal
                && (UniversalTagNumber)etiqueta.TagValue is UniversalTagNumber.UTF8String or UniversalTagNumber.PrintableString
                    or UniversalTagNumber.IA5String or UniversalTagNumber.NumericString or UniversalTagNumber.BMPString or UniversalTagNumber.T61String)
                return lector.ReadCharacterString((UniversalTagNumber)etiqueta.TagValue);
        }
        catch (AsnContentException)
        {
            // No es ASN.1: se toma como texto plano.
        }

        return Encoding.UTF8.GetString(datos);
    }

    private void ComprobarEmisor(X509Certificate2 certificado, X509Certificate2Collection contenido)
    {
        var configuracion = opciones.Value;
        if (!configuracion.ExigirCadenaConfiable)
        {
            logger.LogWarning("FirmaP12:ExigirCadenaConfiable está desactivado: no se comprueba quién emitió el certificado.");
            return;
        }

        var confiables = CargarConfiables(configuracion.RutaCertificadosConfiables);
        try
        {
            // Primero sin revocación: así no se consultan las direcciones que indique un certificado que nadie avala.
            var estados = ConstruirCadena(certificado, contenido, confiables, X509RevocationMode.NoCheck);
            if (estados == X509ChainStatusFlags.NoError && configuracion.ComprobarRevocacion)
                estados = ConstruirCadena(certificado, contenido, confiables, X509RevocationMode.Online);

            if (estados == X509ChainStatusFlags.NoError)
                return;

            logger.LogWarning("Certificado rechazado (huella {Huella}, emisor {Emisor}): {Estados}", certificado.Thumbprint, certificado.Issuer, estados);
            if (estados.HasFlag(X509ChainStatusFlags.Revoked))
                throw new ReglaNegocioException("El certificado está revocado.");
            if ((estados & ~(X509ChainStatusFlags.RevocationStatusUnknown | X509ChainStatusFlags.OfflineRevocation)) == 0)
                throw new ReglaNegocioException("No se pudo comprobar si el certificado está revocado. Intente de nuevo en unos minutos.");
            throw new ReglaNegocioException("El certificado no fue emitido por una entidad certificadora autorizada.");
        }
        finally
        {
            foreach (var c in confiables)
                c.Dispose();
        }
    }

    private static X509ChainStatusFlags ConstruirCadena(
        X509Certificate2 certificado, X509Certificate2Collection contenido, X509Certificate2Collection confiables, X509RevocationMode revocacion)
    {
        using var cadena = new X509Chain();
        var politica = cadena.ChainPolicy;
        politica.TrustMode = X509ChainTrustMode.CustomRootTrust;
        politica.DisableCertificateDownloads = true;
        politica.RevocationMode = revocacion;
        politica.RevocationFlag = X509RevocationFlag.ExcludeRoot;
        politica.UrlRetrievalTimeout = TimeSpan.FromSeconds(10);
        foreach (var c in confiables)
        {
            if (c.SubjectName.RawData.AsSpan().SequenceEqual(c.IssuerName.RawData))
                politica.CustomTrustStore.Add(c);
            else
                politica.ExtraStore.Add(c);
        }
        politica.ExtraStore.AddRange(contenido);

        var correcta = cadena.Build(certificado);
        var estados = cadena.ChainStatus.Aggregate(X509ChainStatusFlags.NoError, (suma, e) => suma | e.Status);
        foreach (var elemento in cadena.ChainElements)
            if (!ReferenceEquals(elemento.Certificate, certificado))
                elemento.Certificate.Dispose();

        return correcta ? X509ChainStatusFlags.NoError
            : estados == X509ChainStatusFlags.NoError ? X509ChainStatusFlags.PartialChain : estados;
    }

    private X509Certificate2Collection CargarConfiables(string ruta)
    {
        var carpeta = Path.GetFullPath(ruta, entorno.ContentRootPath);
        var coleccion = new X509Certificate2Collection();
        if (Directory.Exists(carpeta))
        {
            foreach (var archivo in Directory.EnumerateFiles(carpeta)
                         .Where(a => Path.GetExtension(a).ToLowerInvariant() is ".cer" or ".crt" or ".pem"))
                coleccion.Add(X509CertificateLoader.LoadCertificateFromFile(archivo));
        }

        if (coleccion.Count > 0)
            return coleccion;

        logger.LogError("No hay certificados de entidades certificadoras en {Carpeta}: la firma con .p12 no puede funcionar.", carpeta);
        throw new ReglaNegocioException("La firma con certificado .p12 no está configurada en el servidor. Comuníquese con quien le envió el documento.");
    }
}
