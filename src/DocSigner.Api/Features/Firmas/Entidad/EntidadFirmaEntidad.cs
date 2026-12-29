using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using DocSigner.Core.Dominio;

namespace DocSigner.Features.Firmas.Entidad;

/// <summary>Con qué puede firmar el cliente en la página pública.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<MetodoFirma>))]
public enum MetodoFirma
{
    /// <summary>Solo el proveedor de firma (Eclisoft).</summary>
    Proveedor = 0,
    /// <summary>Solo el certificado .p12 del propio firmante.</summary>
    CertificadoP12 = 1,
    /// <summary>El firmante elige.</summary>
    Ambos = 2
}

/// <summary>
/// Entidad (tipo de documento/proceso de firma) de firma. Define el comportamiento de firma para una Aplicacion: clase,
/// subclase, meses de vigencia, uso de OTP, posicion de firma y textos de notificacion.
/// Solo lectura desde la API.
/// </summary>
[Table("Entidad", Schema = "DocSigner")]
[Index(nameof(AplicacionId))]
[Index(nameof(Codigo), IsUnique = true)]
public class EntidadFirmaEntidad : ISoftDelete, IAuditable
{
    [Key]
    public Guid Id { get; set; }

    [ForeignKey(nameof(Aplicacion))]
    public Guid AplicacionId { get; set; }
    public Aplicacion.AplicacionEntidad? Aplicacion { get; set; }

    /// <summary>Código estable de la entidad para las que tienen reglas de negocio propias (ver <c>CodigosCatalogo.Entidades</c>); nulo en las demás.</summary>
    [MaxLength(50)]
    public string? Codigo { get; set; }

    /// <summary>Código con el que los sistemas externos (CRM) identifican a la entidad; nulo si no se integra.</summary>
    public long? CodigoIntegracion { get; set; }

    [MaxLength(250)]
    public string? Descripcion { get; set; }

    public int Clase { get; set; }

    public int SubClase { get; set; }

    public int MesesVigencia { get; set; }

    public int? Otp { get; set; }

    public MetodoFirma MetodoFirma { get; set; }

    [MaxLength(50)]
    public string? PosicionFirma { get; set; }

    public int SubirGestorDocumental { get; set; }

    [MaxLength(250)]
    public string? TipoDocumento { get; set; }

    public int TipoDocumentoEnvio { get; set; }

    public string? TextoContenido { get; set; }

    public string? TextoAceptacion { get; set; }

    public string? TextoRechazo { get; set; }

    public string? TextoExpirado { get; set; }

    public string? TextoRecordatorio { get; set; }

    public string? TramaSubidaGestorDocumental { get; set; }

    public string? TramaDescargaGestorDocumental { get; set; }

    // Auditoria (IAuditable)
    public DateTime FechaCreacion { get; set; }
    public Guid CreadoPor { get; set; }
    public DateTime? FechaModificacion { get; set; }
    public Guid? ModificadoPor { get; set; }

    // Borrado logico (ISoftDelete)
    public bool EsEliminado { get; set; }
    public DateTime? FechaEliminacion { get; set; }
    public Guid? EliminadoPor { get; set; }
}
