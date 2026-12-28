using System.Globalization;
using PdfSharp.Pdf.IO;
using DocSigner.Features.Firmas.Solicitud.Documento;
using DocSigner.Infrastructure.AlmacenDocumentos;
using DocSigner.Core.Excepciones;

namespace DocSigner.Features.Firmas.Solicitud.FirmarSolicitud.Infraestructura;

/// <summary>Comprueba y carga los documentos antes de iniciar la firma externa.</summary>
public static class DocumentosFirmaUtilitario
{
    /// <summary>Lee todos los documentos y rechaza colecciones o contenidos vacios.</summary>
    public static async Task<Dictionary<Guid, byte[]>> LeerDocumentosAsync(
        IReadOnlyCollection<DocumentoEntidad> documentos,
        IAlmacenDocumentos almacen,
        CancellationToken cancellationToken = default)
    {
        if (documentos.Count == 0)
            throw new ReglaNegocioException("La solicitud no tiene documentos para firmar.");

        var contenidos = new Dictionary<Guid, byte[]>(documentos.Count);
        foreach (var documento in documentos)
        {
            var contenido = await documento.LeerContenidoAsync(almacen, cancellationToken);
            if (contenido is not { Length: > 0 })
                throw new ReglaNegocioException($"El documento '{documento.Id}' no tiene contenido para firmar.");

            contenidos.Add(documento.Id, contenido);
        }

        return contenidos;
    }

    /// <summary>
    /// Número de la última página de cada documento (la primera es la 1), que es donde se estampa la firma.
    /// </summary>
    public static Dictionary<Guid, string> ObtenerUltimasPaginas(IReadOnlyDictionary<Guid, byte[]> contenidos)
        => contenidos.ToDictionary(c => c.Key, c => ContarPaginas(c.Key, c.Value).ToString(CultureInfo.InvariantCulture));

    private static int ContarPaginas(Guid documentoId, byte[] contenido)
    {
        try
        {
            using var flujo = new MemoryStream(contenido);
            using var pdf = PdfReader.Open(flujo, PdfDocumentOpenMode.Import);
            if (pdf.PageCount > 0)
                return pdf.PageCount;
        }
        catch (Exception)
        {
            // PDFsharp lanza tipos distintos (incluido System.Exception) según cómo esté dañado el archivo.
        }

        throw new ReglaNegocioException($"No se pudo determinar la última página del documento '{documentoId}': el PDF está dañado o no tiene páginas.");
    }
}
