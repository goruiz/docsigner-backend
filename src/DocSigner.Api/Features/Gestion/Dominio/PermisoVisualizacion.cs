using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.Dominio;

/// <summary>
/// Catálogo de perfiles del portal interno (permiso de visualización). Los identificadores son fijos (no identidad) y se siembran con
/// <c>HasData</c>: 1 = Usuario, 2 = Administrador (ver <c>ConstantesNegocio.PermisosDeVisualizacion</c>).
/// La descripción "Administrador" es la que el frontend compara de forma exacta para conceder acceso de administración.
/// </summary>
[Table("PermisoVisualizacion", Schema = "DocSigner")]
[Index(nameof(Descripcion), IsUnique = true)]
public class PermisoVisualizacion
{
    /// <summary>Descripción del permiso con acceso de administración (comparación exacta en el frontend).</summary>
    public const string DescripcionAdministrador = "Administrador";

    /// <summary>Descripción del perfil de solo consulta de sus solicitudes.</summary>
    public const string DescripcionUsuario = "Usuario";

    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; }

    [Required]
    [MaxLength(100)]
    public required string Descripcion { get; set; }
}
