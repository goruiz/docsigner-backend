using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using DocSigner.Core.Excepciones;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Firmas.CatalogoCredenciales;
using DocSigner.Features.Firmas.Certificado;
using DocSigner.Features.Firmas.FirmaP12;
using DocSigner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Firmas.Turnos;

/// <summary>
/// Firma de la empresa con un certificado .p12 guardado en el catálogo, al terminar los turnos.
/// Si existe la credencial <c>FIRMARDOCUMENTOQR</c> la hace ese servicio externo (como en el sistema original);
/// si no, se firma aquí, lo que solo es posible si el PDF aún no tiene firmas electrónicas.
/// </summary>
public class SelloEmpresaManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    ICatalogoCredencialesQueryService catalogoCredencialesQueryService,
    IHttpClientFactory httpClientFactory)
{
    private const string IdentificadorFirmarDocumentoQr = "FIRMARDOCUMENTOQR";
    private const string PosicionSello = "420, 10, 170, 59";

    /// <summary>Longitud de la columna donde se guarda el acrónimo en la solicitud.</summary>
    public const int MaximoAcronimo = 20;

    /// <summary>Comprueba que el certificado exista, abra con su clave y esté vigente.</summary>
    public async Task ComprobarAsync(string acronimo, CancellationToken cancellationToken = default)
    {
        using var certificado = await AbrirAsync(acronimo, cancellationToken);
    }

    public async Task<List<byte[]>> SellarAsync(IReadOnlyList<byte[]> documentos, string acronimo, CancellationToken cancellationToken = default)
    {
        var credencial = await catalogoCredencialesQueryService.BuscarPorIdentificadorAsync(IdentificadorFirmarDocumentoQr, cancellationToken);
        var sellados = new List<byte[]>(documentos.Count);

        if (credencial is not null)
        {
            foreach (var documento in documentos)
                sellados.Add(await SellarConServicioAsync(credencial, documento, acronimo, cancellationToken));
            return sellados;
        }

        using var certificado = await AbrirAsync(acronimo, cancellationToken);
        foreach (var documento in documentos)
            sellados.Add(await FirmadorPdfP12.FirmarAsync(documento, certificado, PosicionSello, FechaEcuador.Ahora));
        return sellados;
    }

    private async Task<CertificadoFirmante> AbrirAsync(string acronimo, CancellationToken cancellationToken)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        CertificadoEntidad guardado = await db.Certificados.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Acronimo == acronimo && c.Activo && !c.EsEliminado, cancellationToken)
            ?? throw new ReglaNegocioException("El certificado de la empresa seleccionado ya no está disponible.");

        X509Certificate2Collection contenido;
        try
        {
            var almacenamiento = OperatingSystem.IsMacOS() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet;
            contenido = X509CertificateLoader.LoadPkcs12Collection(guardado.Archivo, guardado.Clave, almacenamiento);
        }
        catch (CryptographicException)
        {
            throw new ReglaNegocioException($"No se pudo abrir el certificado «{guardado.Nombre}»: revise el archivo y su contraseña.");
        }

        var certificado = contenido.FirstOrDefault(c => c.HasPrivateKey);
        var problema = certificado is null ? "no tiene clave privada"
            : DateTime.Now < certificado.NotBefore ? "todavía no está vigente"
            : DateTime.Now > certificado.NotAfter ? "está caducado"
            : null;

        if (problema is null)
            return new CertificadoFirmante(certificado, contenido);

        foreach (var c in contenido)
            c.Dispose();
        throw new ReglaNegocioException($"El certificado «{guardado.Nombre}» {problema}.");
    }

    private async Task<byte[]> SellarConServicioAsync(
        CatalogoCredencialEntidad credencial, byte[] documento, string acronimo, CancellationToken cancellationToken)
    {
        int paginas;
        using (var flujo = new MemoryStream(documento))
        using (var pdf = PdfSharp.Pdf.IO.PdfReader.Open(flujo, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
            paginas = pdf.PageCount;

        var parametros = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["nombre"] = "SOLI-M-0000.pdf",
            ["origen"] = "FirmaPoliza",
            // El nombre del campo (con la errata) es el que espera el servicio.
            ["arcvhivop12"] = acronimo,
            ["pagina"] = paginas,
            ["izquierda"] = 520,
            ["derecha"] = 620,
            ["arriba"] = 100,
            ["abajo"] = 2,
            ["base64String"] = Convert.ToBase64String(documento)
        });

        using var solicitud = new HttpRequestMessage(HttpMethod.Post, credencial.Url)
        {
            Content = new StringContent(parametros, Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrEmpty(credencial.Token))
            solicitud.Headers.TryAddWithoutValidation("Authorization", "Bearer " + credencial.Token);

        using var respuesta = await httpClientFactory.CreateClient().SendAsync(solicitud, cancellationToken);
        respuesta.EnsureSuccessStatusCode();

        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(cancellationToken));
        var base64 = json.RootElement.TryGetProperty("data", out var datos) ? datos.GetString() : null;
        return string.IsNullOrWhiteSpace(base64)
            ? throw new ReglaNegocioException("El servicio de sello no devolvió el documento.")
            : Convert.FromBase64String(base64);
    }
}
