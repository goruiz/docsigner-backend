using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using DocSigner.Features.Firmas.Entidad;
using DocSigner.Core.Dominio;

namespace DocSigner.Features.FirmaMasiva.Configuracion;

/// <summary>
/// Configuración persistente de las carpetas y disponibilidad de una entidad para Firma Masiva.
/// Reemplaza la configuración temporal por entidad almacenada en appsettings.
/// </summary>
[Table("ConfiguracionFirmaMasiva", Schema = "DocSigner")]
public sealed class ConfiguracionFirmaMasivaEntidad : IAuditable, ISoftDelete
{
    [Key]
    public Guid Id { get; set; }

    [ForeignKey(nameof(Entidad))]
    public Guid EntidadId { get; set; }

    public EntidadFirmaEntidad? Entidad { get; set; }

    public bool Activo { get; set; }

    [Required]
    [MaxLength(500)]
    public string RutaEntrada { get; set; } = string.Empty;

    public bool GuardarFirmadosEnSalida { get; set; }

    [MaxLength(500)]
    public string? RutaSalida { get; set; }

    public DateTime FechaCreacion { get; set; }
    public Guid CreadoPor { get; set; }
    public DateTime? FechaModificacion { get; set; }
    public Guid? ModificadoPor { get; set; }

    public bool EsEliminado { get; set; }
    public DateTime? FechaEliminacion { get; set; }
    public Guid? EliminadoPor { get; set; }
}
