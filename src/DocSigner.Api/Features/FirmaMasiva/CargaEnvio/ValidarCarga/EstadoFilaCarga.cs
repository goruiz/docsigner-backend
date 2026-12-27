using System.Text.Json.Serialization;

namespace DocSigner.Features.FirmaMasiva.CargaEnvio.ValidarCarga;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EstadoFilaCarga
{
    Listo,
    SinPdf,
    PdfAmbiguo,
    Duplicado,
    DatosInvalidos
}
