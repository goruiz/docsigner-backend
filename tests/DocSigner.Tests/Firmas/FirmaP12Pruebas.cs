using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using DocSigner.Core.Excepciones;
using DocSigner.Features.Firmas.FirmaP12;
using DocSigner.Tests.Infra;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PdfSharp.Pdf.IO;

namespace DocSigner.Tests.Firmas;

/// <summary>Validación del certificado .p12 del firmante y firma del PDF.</summary>
public sealed class FirmaP12Pruebas : IDisposable
{
    private const string Cedula = "0912345678";
    private readonly string carpeta = Directory.CreateTempSubdirectory("docsigner-p12-").FullName;

    public void Dispose() => Directory.Delete(carpeta, recursive: true);

    private ValidadorCertificadoP12 Validador(bool exigirCadena = false) => new(
        Options.Create(new FirmaP12Opciones
        {
            ExigirCadenaConfiable = exigirCadena, ComprobarRevocacion = false, RutaCertificadosConfiables = carpeta
        }),
        new HostingEnvironment { ContentRootPath = carpeta },
        NullLogger<ValidadorCertificadoP12>.Instance);

    private string Rechazo(byte[] p12, bool exigirCadena = false, string identificacion = Cedula, string clave = CertificadosDePrueba.Clave) =>
        Assert.Throws<ReglaNegocioException>(() => Validador(exigirCadena).Validar(p12, clave, identificacion).Dispose()).Message;

    private void Confiar(X509Certificate2 autoridad) =>
        File.WriteAllBytes(Path.Combine(carpeta, $"{Guid.NewGuid():N}.cer"), autoridad.Export(X509ContentType.Cert));

    [Fact]
    public void Validar_CertificadoCorrecto_DevuelveElTitular()
    {
        using var firmante = Validador().Validar(CertificadosDePrueba.CrearP12(), CertificadosDePrueba.Clave, Cedula);

        Assert.Equal("ANA PEREZ", firmante.Nombre);
        Assert.True(firmante.Certificado.HasPrivateKey);
    }

    [Fact]
    public void Validar_RucDePersonaNatural_AceptaLaCedula()
    {
        using var firmante = Validador().Validar(CertificadosDePrueba.CrearP12(), CertificadosDePrueba.Clave, Cedula + "001");
    }

    [Fact]
    public void Validar_IdentificacionEnElSujeto_Aceptada()
    {
        var p12 = CertificadosDePrueba.CrearP12(cedula: null, nombre: $"CN=ANA PEREZ, SERIALNUMBER=IDCEC-{Cedula}");

        using var firmante = Validador().Validar(p12, CertificadosDePrueba.Clave, Cedula);
    }

    [Fact]
    public void Validar_ClaveIncorrecta_Rechaza() =>
        Assert.Contains("clave", Rechazo(CertificadosDePrueba.CrearP12(), clave: "otra"));

    [Fact]
    public void Validar_ArchivoQueNoEsP12_Rechaza() =>
        Assert.Contains(".p12", Rechazo(Encoding.ASCII.GetBytes("esto no es un certificado")));

    [Fact]
    public void Validar_CertificadoDeOtraPersona_Rechaza() =>
        Assert.Contains("otra persona", Rechazo(CertificadosDePrueba.CrearP12(cedula: "1700000000")));

    [Fact]
    public void Validar_SinIdentificacion_Rechaza() =>
        Assert.Contains("no indica la identificación", Rechazo(CertificadosDePrueba.CrearP12(cedula: null)));

    [Fact]
    public void Validar_Caducado_Rechaza() =>
        Assert.Contains("caducó", Rechazo(CertificadosDePrueba.CrearP12(desde: DateTimeOffset.Now.AddYears(-2), hasta: DateTimeOffset.Now.AddDays(-1))));

    [Fact]
    public void Validar_SoloDeCifrado_Rechaza() =>
        Assert.Contains("no contiene un certificado de firma", Rechazo(CertificadosDePrueba.CrearP12(uso: X509KeyUsageFlags.KeyEncipherment)));

    [Fact]
    public void Validar_EmitidoPorUnaCertificadoraConfiable_Acepta()
    {
        using var autoridad = CertificadosDePrueba.CrearAutoridad();
        Confiar(autoridad);

        using var firmante = Validador(exigirCadena: true)
            .Validar(CertificadosDePrueba.CrearP12(autoridad: autoridad), CertificadosDePrueba.Clave, Cedula);
    }

    [Fact]
    public void Validar_Autofirmado_ConCadenaExigida_Rechaza()
    {
        using var autoridad = CertificadosDePrueba.CrearAutoridad();
        Confiar(autoridad);

        Assert.Contains("no fue emitido por una entidad certificadora autorizada", Rechazo(CertificadosDePrueba.CrearP12(), exigirCadena: true));
    }

    [Fact]
    public void Validar_EmitidoPorOtraCertificadora_Rechaza()
    {
        using var confiable = CertificadosDePrueba.CrearAutoridad();
        using var ajena = CertificadosDePrueba.CrearAutoridad("CN=Certificadora de Prueba"); // mismo nombre, otra clave
        Confiar(confiable);

        Assert.Contains("no fue emitido", Rechazo(CertificadosDePrueba.CrearP12(autoridad: ajena), exigirCadena: true));
    }

    [Fact]
    public void Validar_SinCertificadorasConfiguradas_Rechaza() =>
        Assert.Contains("no está configurada", Rechazo(CertificadosDePrueba.CrearP12(), exigirCadena: true));

    [Fact]
    public async Task Firmar_ProduceUnaFirmaValidaEnLaUltimaPagina()
    {
        using var firmante = Validador().Validar(CertificadosDePrueba.CrearP12(), CertificadosDePrueba.Clave, Cedula);

        var firmado = await FirmadorPdfP12.FirmarAsync(CertificadosDePrueba.CrearPdf(paginas: 3), firmante, "10, 10, 150, 59", DateTime.Now);

        VerificarFirma(firmado, firmante.Certificado.Thumbprint);
        using var flujo = new MemoryStream(firmado);
        using var documento = PdfReader.Open(flujo, PdfDocumentOpenMode.Import);
        Assert.Equal(3, documento.PageCount);
        Assert.Equal(0, documento.Pages[0].Annotations.Count);
        Assert.Equal(1, documento.Pages[2].Annotations.Count);
    }

    [Fact]
    public async Task Firmar_DocumentoYaFirmado_Rechaza()
    {
        using var firmante = Validador().Validar(CertificadosDePrueba.CrearP12(), CertificadosDePrueba.Clave, Cedula);
        var firmado = await FirmadorPdfP12.FirmarAsync(CertificadosDePrueba.CrearPdf(), firmante, null, DateTime.Now);

        var error = await Assert.ThrowsAsync<ReglaNegocioException>(() => FirmadorPdfP12.FirmarAsync(firmado, firmante, null, DateTime.Now));

        Assert.Contains("ya contiene una firma", error.Message);
    }

    [Fact]
    public async Task Firmar_PdfDanado_Rechaza()
    {
        using var firmante = Validador().Validar(CertificadosDePrueba.CrearP12(), CertificadosDePrueba.Clave, Cedula);

        await Assert.ThrowsAsync<ReglaNegocioException>(
            () => FirmadorPdfP12.FirmarAsync("%PDF-1.4 roto"u8.ToArray(), firmante, null, DateTime.Now));
    }

    /// <summary>Comprueba la firma CMS sobre los bytes que declara <c>/ByteRange</c>, que deben cubrir todo el archivo.</summary>
    private static void VerificarFirma(byte[] pdf, string huella)
    {
        var texto = Encoding.Latin1.GetString(pdf);
        var rango = Regex.Match(texto, @"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)");
        Assert.True(rango.Success);
        var v = Enumerable.Range(1, 4).Select(i => int.Parse(rango.Groups[i].Value)).ToArray();
        Assert.Equal(0, v[0]);
        Assert.Equal(pdf.Length, v[2] + v[3]);

        byte[] firmado = [.. pdf.AsSpan(v[0], v[1]), .. pdf.AsSpan(v[2], v[3])];
        var cms = new SignedCms(new ContentInfo(firmado), detached: true);
        cms.Decode(Convert.FromHexString(texto.AsSpan(v[1] + 1, v[2] - v[1] - 2)));
        cms.CheckSignature(verifySignatureOnly: true);
        Assert.Equal(huella, cms.SignerInfos[0].Certificate!.Thumbprint);
    }
}
