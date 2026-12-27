using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using DocSigner.Core.Dominio;

namespace DocSigner.Features.Firmas.UsuarioPortal;

/// <summary>
/// Usuario del portal administrativo/interno de DocSigner. Referenciado por <c>UsuarioPortalMenuEntidad</c> para el
/// control de acceso a las opciones de menu. Solo lectura desde la API por ahora.
/// </summary>
[Table("UsuarioPortal", Schema = "DocSigner")]
public class UsuarioPortalEntidad : ISoftDelete, IAuditable
{
    [Key]
    public Guid Id { get; set; }

    [MaxLength(200)]
    public string? Nombre { get; set; }

    [MaxLength(200)]
    public string? Email { get; set; }

    [MaxLength(500)]
    public string? Rol { get; set; }

    public bool Activo { get; set; } = true;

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
