using System.Text.Json.Serialization;

namespace DocSigner.Features.FirmaMasiva.Envios;

/// <summary>
/// Estado del envío a DocSigner de una fila de un lote. Se persiste como texto.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EstadoEnvioDetalle
{
    Pendiente,
    Enviado,
    Error
}
