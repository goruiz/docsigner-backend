using DocSigner.Core.Excepciones;
using DocSigner.Features.Firmas.Solicitud.FirmarSolicitud.Infraestructura;
using PdfSharp.Pdf;

namespace DocSigner.Tests.Firmas;

/// <summary>La firma se estampa en la última página de cada documento (numeradas desde 1).</summary>
public class UltimaPaginaFirmaPruebas
{
    private static byte[] CrearPdf(int paginas)
    {
        using var documento = new PdfDocument();
        for (var i = 0; i < paginas; i++)
            documento.AddPage();
        using var salida = new MemoryStream();
        documento.Save(salida, false);
        return salida.ToArray();
    }

    [Fact]
    public void ObtenerUltimasPaginas_DevuelveLaUltimaDeCadaDocumento()
    {
        var uno = Guid.NewGuid();
        var varias = Guid.NewGuid();

        var paginas = DocumentosFirmaUtilitario.ObtenerUltimasPaginas(
            new Dictionary<Guid, byte[]> { [uno] = CrearPdf(1), [varias] = CrearPdf(4) });

        Assert.Equal("1", paginas[uno]);
        Assert.Equal("4", paginas[varias]);
    }

    [Fact]
    public void ObtenerUltimasPaginas_PdfIlegible_LanzaReglaNegocio()
        => Assert.Throws<ReglaNegocioException>(() => DocumentosFirmaUtilitario.ObtenerUltimasPaginas(
            new Dictionary<Guid, byte[]> { [Guid.NewGuid()] = "%PDF-1.4\n%%EOF\n"u8.ToArray() }));
}
