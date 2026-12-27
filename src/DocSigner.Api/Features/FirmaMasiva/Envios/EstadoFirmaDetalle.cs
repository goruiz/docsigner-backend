using System.Text.Json.Serialization;

namespace DocSigner.Features.FirmaMasiva.Envios;

/// <summary>
/// Estado de firma de una fila del lote, según la última solicitud de DocSigner. Se calcula al leer; no se persiste.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EstadoFirmaDetalle
{
    SinSolicitud,
    PendienteFirma,
    EnProcesoFirma,
    Firmado,
    Rechazado,
    Vencido,
    Otro
}
