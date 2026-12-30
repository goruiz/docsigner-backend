using DocSigner.Core.Utilitarios;
using DocSigner.Features.Firmas.UsuarioPortal;

namespace DocSigner.Features.Gestion.Dominio;

/// <summary>Menús del portal y perfiles que los ven. Se siembran con la migración (ids fijos).</summary>
public static class MenusIniciales
{
    private const int Usuario = ConstantesNegocio.PermisosDeVisualizacion.Normal;
    private const int Administrador = ConstantesNegocio.PermisosDeVisualizacion.Administrador;

    private static readonly (int Numero, string Acronimo, string Descripcion, string Icono, string Ruta, int[] Perfiles)[] Opciones =
    [
        (1, "CONSULTA", "Consulta de Solicitudes", "pi pi-search", "/visualizador-solicitudes-docsigner", [Usuario, Administrador]),
        (2, "NUEVA", "Nueva solicitud", "pi pi-file-edit", "/nueva-solicitud-docsigner", [Administrador]),
        (3, "USUARIOS", "Administración de usuarios", "pi pi-users", "/gestion-usuarios", [Administrador]),
        (5, "ENTIDADES", "Entidades", "pi pi-building", "/gestion-entidades-docsigner", [Administrador]),
        (6, "TURNOS", "Firma masiva", "pi pi-sort-numeric-down", "/solicitudes-turnos-docsigner", [Usuario, Administrador]),
        (7, "CERTIFICADOS", "Certificados de la empresa", "pi pi-verified", "/gestion-certificados-docsigner", [Administrador])
    ];

    private static Guid Id(int numero) => new($"6d656e75-0000-0000-0000-{numero:D12}");

    public static IEnumerable<MenuEntidad> Menus(DateTime fechaCreacion) => Opciones.Select(o => new MenuEntidad
    {
        Id = Id(o.Numero), Acronimo = o.Acronimo, Descripcion = o.Descripcion, Icono = o.Icono, Ruta = o.Ruta,
        Orden = o.Numero, FechaCreacion = fechaCreacion
    });

    public static IEnumerable<PerfilMenu> Asignaciones() =>
        Opciones.SelectMany(o => o.Perfiles.Select(perfil => new PerfilMenu { PermisoVisualizacionId = perfil, MenuId = Id(o.Numero) }));
}
