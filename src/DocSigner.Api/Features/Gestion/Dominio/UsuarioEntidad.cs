using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using DocSigner.Core.Dominio;

namespace DocSigner.Features.Gestion.Dominio;

/// <summary>Usuario del portal interno con un permiso de visualización. El correo es único entre los usuarios no eliminados.</summary>
[Table("UsuarioEntidad", Schema = "DocSigner")]
public class UsuarioEntidad : ISoftDelete, IAuditable
{
    [Key]
    public int Id { get; set; }

    [Required]
    [MaxLength(200)]
    public required string Nombres { get; set; }

    [Required]
    [MaxLength(200)]
    public required string Apellidos { get; set; }

    [Required]
    [MaxLength(200)]
    public required string Email { get; set; }

    [ForeignKey(nameof(PermisoVisualizacion))]
    public int PermisoVisualizacionId { get; set; }
    public PermisoVisualizacion PermisoVisualizacion { get; set; }

    public bool EstaActivo { get; set; } = true;

    // Acceso: sin hash, el usuario no puede iniciar sesión.
    [MaxLength(500)]
    public string? PasswordHash { get; set; }

    /// <summary>Cambia con cada contraseña nueva e invalida los tokens emitidos antes.</summary>
    public Guid SelloSeguridad { get; set; }

    /// <summary>La contraseña es temporal: hasta cambiarla no se puede usar el portal.</summary>
    public bool DebeCambiarContrasena { get; set; }

    /// <summary>Hash SHA-256 del enlace de recuperación pendiente.</summary>
    [MaxLength(64)]
    public string? TokenRestablecimientoHash { get; set; }

    /// <summary>Hora UTC en que vence el enlace de recuperación.</summary>
    public DateTime? TokenRestablecimientoExpira { get; set; }

    public int IntentosFallidos { get; set; }

    /// <summary>Hora UTC hasta la que la cuenta no admite intentos.</summary>
    public DateTime? BloqueadoHasta { get; set; }

    // Auditoría (IAuditable)
    public DateTime FechaCreacion { get; set; }
    public Guid CreadoPor { get; set; }
    public DateTime? FechaModificacion { get; set; }
    public Guid? ModificadoPor { get; set; }

    // Borrado lógico (ISoftDelete)
    public bool EsEliminado { get; set; }
    public DateTime? FechaEliminacion { get; set; }
    public Guid? EliminadoPor { get; set; }
}
