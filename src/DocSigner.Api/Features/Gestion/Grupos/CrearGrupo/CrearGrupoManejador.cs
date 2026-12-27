using DocSigner.Core.Excepciones;
using DocSigner.Core.Seguridad;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Gestion.Dominio;
using DocSigner.Infrastructure.Persistence;
using FluentValidation;

namespace DocSigner.Features.Gestion.Grupos.CrearGrupo;

/// <summary>Datos para crear un grupo.</summary>
public class CrearGrupoSolicitudDto
{
    public string NombreGrupo { get; set; }
}

public class CrearGrupoValidador : AbstractValidator<CrearGrupoSolicitudDto>
{
    public CrearGrupoValidador()
    {
        RuleFor(x => x.NombreGrupo).NotEmpty().WithMessage("El campo NombreGrupo es obligatorio.")
            .MaximumLength(200).WithMessage("El campo NombreGrupo no puede superar 200 caracteres.");
    }
}

/// <summary>Crea un grupo, siempre activo (el frontend no envía <c>estaActivo</c> al crear).</summary>
public class CrearGrupoManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    IValidator<CrearGrupoSolicitudDto> validador,
    IUsuarioActual usuarioActual)
{
    public async Task<GrupoRespuestaDto> EjecutarAsync(CrearGrupoSolicitudDto solicitud, CancellationToken cancellationToken = default)
    {
        var resultado = await validador.ValidateAsync(solicitud, cancellationToken);
        if (!resultado.IsValid)
            throw new ValidacionAppException(resultado.Errors);

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var grupo = new Grupo
        {
            NombreGrupo = solicitud.NombreGrupo.Trim(),
            EstaActivo = true,
            FechaCreacion = FechaEcuador.Ahora,
            CreadoPor = usuarioActual.ObtenerId()
        };
        db.Grupos.Add(grupo);
        await db.SaveChangesAsync(cancellationToken);
        return GrupoRespuestaDto.Desde(grupo);
    }
}
