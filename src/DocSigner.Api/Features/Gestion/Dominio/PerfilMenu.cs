using System.ComponentModel.DataAnnotations.Schema;
using DocSigner.Features.Firmas.UsuarioPortal;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.Dominio;

/// <summary>Opciones de menú que tiene cada perfil (<see cref="PermisoVisualizacion"/>).</summary>
[Table("PerfilMenu", Schema = "DocSigner")]
[PrimaryKey(nameof(PermisoVisualizacionId), nameof(MenuId))]
public class PerfilMenu
{
    [ForeignKey(nameof(PermisoVisualizacion))]
    public int PermisoVisualizacionId { get; set; }
    public PermisoVisualizacion PermisoVisualizacion { get; set; }

    [ForeignKey(nameof(Menu))]
    public Guid MenuId { get; set; }
    public MenuEntidad Menu { get; set; }
}
