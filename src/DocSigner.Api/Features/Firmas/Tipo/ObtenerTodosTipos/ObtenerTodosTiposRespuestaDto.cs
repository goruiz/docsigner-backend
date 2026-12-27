namespace DocSigner.Features.Firmas.Tipo.ObtenerTodosTipos;

/// <summary>Representa un tipo del catalogo DocSigner.</summary>
public class ObtenerTodosTiposRespuestaDto
{
    public required Guid Id { get; set; }
    public required string Codigo { get; set; }
    public required string Descripcion { get; set; }
    public required bool Activo { get; set; }
}
