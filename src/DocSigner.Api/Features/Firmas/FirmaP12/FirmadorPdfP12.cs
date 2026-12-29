using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using DocSigner.Core.Excepciones;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf.Annotations;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Signatures;
using QRCoder;

namespace DocSigner.Features.Firmas.FirmaP12;

/// <summary>Firma un PDF con el certificado del firmante y estampa un sello visible en la última página.</summary>
public static class FirmadorPdfP12
{
    private const string PosicionPorDefecto = "10, 10, 150, 59";

    static FirmadorPdfP12() => GlobalFontSettings.FontResolver ??= new FuenteSello();

    /// <param name="pdf">PDF sin firmas previas.</param>
    /// <param name="firmante">Certificado ya validado.</param>
    /// <param name="posicion">Posición del sello: <c>x, y, ancho, alto</c> desde la esquina inferior izquierda.</param>
    /// <param name="fecha">Fecha que muestra el sello.</param>
    public static async Task<byte[]> FirmarAsync(byte[] pdf, CertificadoFirmante firmante, string? posicion, DateTime fecha)
    {
        // Firmar reescribe el archivo, lo que invalidaría las firmas que ya tenga. El diccionario de una firma nunca va comprimido.
        if (pdf.AsSpan().IndexOf("/ByteRange"u8) >= 0)
            throw new ReglaNegocioException("El documento ya contiene una firma electrónica y no puede volver a firmarse con certificado .p12.");

        var rectangulo = LeerPosicion(posicion);
        using var entrada = new MemoryStream(pdf);
        using var salida = new MemoryStream();
        try
        {
            var documento = PdfReader.Open(entrada, PdfDocumentOpenMode.Modify);
            DigitalSignatureHandler.ForDocument(documento, new FirmanteCms(firmante), new DigitalSignatureOptions
            {
                Reason = "Firma electrónica",
                PageIndex = documento.PageCount - 1,
                Rectangle = rectangulo,
                AppearanceHandler = new Sello(firmante.Nombre, fecha)
            });
            await documento.SaveAsync(salida);
        }
        catch (CryptographicException)
        {
            throw new ReglaNegocioException("No se pudo firmar con este certificado.");
        }
        catch (Exception excepcion) when (excepcion is not ReglaNegocioException)
        {
            // PDFsharp lanza tipos distintos (incluido System.Exception) según lo que no soporte del archivo.
            throw new ReglaNegocioException("El PDF no se pudo procesar para firmarlo; puede estar dañado o protegido.");
        }

        return salida.ToArray();
    }

    /// <summary>
    /// Comprueba un PDF ya firmado: que la firma corresponda a sus bytes y que cubra el archivo completo.
    /// No juzga quién emitió el certificado (eso lo hace <see cref="ValidadorCertificadoP12"/> antes de firmar).
    /// </summary>
    public static (bool Valida, string Detalle) Verificar(byte[] pdf)
    {
        var texto = Encoding.Latin1.GetString(pdf);
        var rango = Regex.Match(texto, @"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)");
        if (!rango.Success)
            return (false, "el PDF no contiene ninguna firma");

        try
        {
            var v = Enumerable.Range(1, 4).Select(i => int.Parse(rango.Groups[i].Value, CultureInfo.InvariantCulture)).ToArray();
            if (v[0] != 0 || v[2] + v[3] != pdf.Length)
                return (false, "la firma no cubre el archivo completo");

            byte[] firmado = [.. pdf.AsSpan(v[0], v[1]), .. pdf.AsSpan(v[2], v[3])];
            var cms = new SignedCms(new ContentInfo(firmado), detached: true);
            cms.Decode(Convert.FromHexString(texto.AsSpan(v[1] + 1, v[2] - v[1] - 2)));
            cms.CheckSignature(verifySignatureOnly: true);

            var firmante = cms.SignerInfos[0].Certificate;
            return (true, $"cubre los {pdf.Length} bytes | firmante: {firmante?.GetNameInfo(X509NameType.SimpleName, false)} | huella: {firmante?.Thumbprint}");
        }
        catch (Exception excepcion) when (excepcion is CryptographicException or FormatException or ArgumentException or OverflowException)
        {
            return (false, excepcion.Message);
        }
    }

    private static XRect LeerPosicion(string? posicion)
    {
        var valores = (string.IsNullOrWhiteSpace(posicion) ? PosicionPorDefecto : posicion)
            .Split(',', StringSplitOptions.TrimEntries)
            .Select(v => double.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var numero) ? numero : -1)
            .ToArray();

        return valores is [>= 0, >= 0, > 0, > 0]
            ? new XRect(valores[0], valores[1], valores[2], valores[3])
            : throw new ReglaNegocioException("La posición de firma de la entidad no es válida.");
    }

    /// <summary>Firma CMS separada (SHA-256) con los intermedios incluidos.</summary>
    private sealed class FirmanteCms(CertificadoFirmante firmante) : IDigitalSigner
    {
        // Las firmas de curva elíptica varían de tamaño: se reserva margen en el PDF.
        private const int Margen = 512;

        public string CertificateName => firmante.Nombre;

        public Task<int> GetSignatureSizeAsync() => Task.FromResult(Firmar([1, 2, 3]).Length + Margen);

        public async Task<byte[]> GetSignatureAsync(Stream contenido)
        {
            // El flujo de PDFsharp no permite CopyTo ni mover la posición: solo lectura secuencial.
            var datos = new byte[contenido.Length];
            var leidos = 0;
            int bloque;
            while (leidos < datos.Length && (bloque = await contenido.ReadAsync(datos.AsMemory(leidos))) > 0)
                leidos += bloque;

            return Firmar(datos);
        }

        private byte[] Firmar(byte[] datos)
        {
            var cms = new SignedCms(new ContentInfo(datos), detached: true);
            var firma = new CmsSigner(firmante.Certificado)
            {
                IncludeOption = X509IncludeOption.EndCertOnly,
                DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1") // SHA-256
            };
            firma.Certificates.AddRange(firmante.Intermedios.ToArray());
            firma.SignedAttributes.Add(new Pkcs9SigningTime());
            cms.ComputeSignature(firma, silent: true);
            return cms.Encode();
        }
    }

    private sealed class Sello(string nombre, DateTime fecha) : IAnnotationAppearanceHandler
    {
        public void DrawAppearance(XGraphics grafico, XRect posicion)
        {
            // El sello se dibuja en su propio lienzo, que empieza en (0, 0): de la posición solo interesa el tamaño.
            var area = new XRect(0, 0, posicion.Width, posicion.Height);
            var lado = Math.Min(area.Height, area.Width / 2);
            DibujarQr(grafico, $"FIRMADO POR: {nombre}\nFECHA: {fecha:yyyy-MM-dd HH:mm:ss}", area.X, area.Y + (area.Height - lado) / 2, lado);

            var x = area.X + lado + 2;
            var ancho = area.Width - lado - 2;
            var alto = area.Height / 4;
            var normal = new XFont(FuenteSello.Familia, Math.Min(6, alto * 0.6));
            var negrita = new XFont(FuenteSello.Familia, Math.Min(8, alto * 0.7), XFontStyleEx.Bold);

            void Linea(int numero, string texto, XFont fuente)
            {
                // Los nombres largos se encogen para no salirse del sello.
                var medida = grafico.MeasureString(texto, fuente).Width;
                if (medida > ancho)
                    fuente = new XFont(FuenteSello.Familia, fuente.Size * ancho / medida, fuente.Style);
                grafico.DrawString(texto, fuente, XBrushes.Black, new XRect(x, area.Y + numero * alto, ancho, alto), XStringFormats.CenterLeft);
            }

            Linea(0, "Firmado electrónicamente por:", normal);
            Linea(1, nombre, negrita);
            Linea(3, $"Fecha: {fecha:dd/MM/yyyy HH:mm}", normal);
        }

        /// <summary>El QR se dibuja como vectores: PDFsharp no admite el PNG de un bit que genera la librería.</summary>
        private static void DibujarQr(XGraphics grafico, string texto, double x, double y, double lado)
        {
            using var generador = new QRCodeGenerator();
            using var datos = generador.CreateQrCode(texto, QRCodeGenerator.ECCLevel.M, forceUtf8: true);
            var matriz = datos.ModuleMatrix;
            var modulo = lado / matriz.Count;
            for (var fila = 0; fila < matriz.Count; fila++)
                for (var columna = 0; columna < matriz.Count; columna++)
                    if (matriz[fila][columna])
                        grafico.DrawRectangle(XBrushes.Black, x + columna * modulo, y + fila * modulo, modulo, modulo);
        }
    }

    /// <summary>Fuente incluida en PDFsharp, para no depender de las instaladas en el servidor.</summary>
    private sealed class FuenteSello : IFontResolver
    {
        public const string Familia = "DocSignerSello";

        public FontResolverInfo? ResolveTypeface(string familia, bool negrita, bool cursiva) =>
            familia == Familia ? new FontResolverInfo(negrita ? "sello-negrita" : "sello") : PlatformFontResolver.ResolveTypeface(familia, negrita, cursiva);

        public byte[] GetFont(string nombre) =>
            nombre == "sello-negrita" ? PdfSharp.WPFonts.FontDataHelper.SegoeWPBold : PdfSharp.WPFonts.FontDataHelper.SegoeWP;
    }
}
