using DocSigner.Core.Excepciones;
using DocSigner.Core.Seguridad;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Firmas.Entidad;
using DocSigner.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace DocSigner.Features.Gestion.Entidades.Administracion;

public class EntidadFiltrosDto
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public string Descripcion { get; set; }
}

/// <summary>Datos editables de una entidad. El código y las tramas del gestor documental no se administran desde el portal.</summary>
public class EntidadGuardarDto
{
    /// <summary>Solo al actualizar.</summary>
    public Guid Id { get; set; }
    public Guid AplicacionId { get; set; }
    public string Descripcion { get; set; }
    public int MesesVigencia { get; set; }
    public bool RequiereOtp { get; set; }
    public MetodoFirma MetodoFirma { get; set; }
    public string PosicionFirma { get; set; }
    public int Clase { get; set; }
    public int SubClase { get; set; }
    public bool SubirGestorDocumental { get; set; }
    public string TipoDocumento { get; set; }
    public int TipoDocumentoEnvio { get; set; }
    public string TextoContenido { get; set; }
    public string TextoAceptacion { get; set; }
    public string TextoRechazo { get; set; }
    public string TextoExpirado { get; set; }
    public string TextoRecordatorio { get; set; }
}

public sealed class EntidadRespuestaDto : EntidadGuardarDto
{
    public string Aplicacion { get; set; }

    /// <summary>Las entidades con código tienen reglas propias en el sistema y no se pueden eliminar.</summary>
    public bool EsDelSistema { get; set; }

    public static EntidadRespuestaDto Desde(EntidadFirmaEntidad e) => new()
    {
        Id = e.Id, AplicacionId = e.AplicacionId, Aplicacion = e.Aplicacion?.Descripcion, Descripcion = e.Descripcion,
        MesesVigencia = e.MesesVigencia, RequiereOtp = e.Otp == 1, MetodoFirma = e.MetodoFirma, PosicionFirma = e.PosicionFirma, Clase = e.Clase,
        SubClase = e.SubClase, SubirGestorDocumental = e.SubirGestorDocumental == 1, TipoDocumento = e.TipoDocumento,
        TipoDocumentoEnvio = e.TipoDocumentoEnvio, TextoContenido = e.TextoContenido, TextoAceptacion = e.TextoAceptacion,
        TextoRechazo = e.TextoRechazo, TextoExpirado = e.TextoExpirado, TextoRecordatorio = e.TextoRecordatorio,
        EsDelSistema = e.Codigo != null
    };
}

public class EntidadGuardarValidador : AbstractValidator<EntidadGuardarDto>
{
    /// <summary>Cuatro números separados por comas: x, y, ancho, alto.</summary>
    private const string PatronPosicion = @"^\s*\d+(\s*,\s*\d+){3}\s*$";

    public EntidadGuardarValidador()
    {
        RuleFor(x => x.Descripcion).NotEmpty().WithMessage("El nombre es obligatorio.")
            .MaximumLength(250).WithMessage("El nombre no puede superar 250 caracteres.");
        RuleFor(x => x.AplicacionId).NotEmpty().WithMessage("La aplicación es obligatoria.");
        RuleFor(x => x.MesesVigencia).InclusiveBetween(1, 120).WithMessage("La vigencia debe estar entre 1 y 120 meses.");
        RuleFor(x => x.PosicionFirma).MaximumLength(50).WithMessage("La posición de firma no puede superar 50 caracteres.")
            .Matches(PatronPosicion).WithMessage("La posición de firma son cuatro números: x, y, ancho, alto.")
            .When(x => !string.IsNullOrWhiteSpace(x.PosicionFirma), ApplyConditionTo.CurrentValidator);
        RuleFor(x => x.MetodoFirma).IsInEnum().WithMessage("El método de firma no es válido.");
        RuleFor(x => x.TipoDocumento).MaximumLength(250).WithMessage("El tipo de documento no puede superar 250 caracteres.");
    }
}

/// <summary>Alta, consulta, edición y borrado lógico de entidades de firma (solo administradores).</summary>
public class AdministrarEntidadesManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    IValidator<EntidadGuardarDto> validador,
    IUsuarioActual usuarioActual)
{
    public async Task<ResultadoPaginado<EntidadRespuestaDto>> BuscarAsync(EntidadFiltrosDto filtros, CancellationToken cancellationToken)
    {
        var (pagina, tamano) = ResultadoPaginado<int>.Normalizar(filtros.Page, filtros.PageSize);
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();

        var consulta = db.EntidadesFirma.AsNoTracking().Include(e => e.Aplicacion).Where(e => !e.EsEliminado);
        if (!string.IsNullOrWhiteSpace(filtros.Descripcion))
        {
            var texto = filtros.Descripcion.Trim().ToLower();
            consulta = consulta.Where(e => e.Descripcion.ToLower().Contains(texto));
        }

        var total = await consulta.CountAsync(cancellationToken);
        var entidades = await consulta.OrderBy(e => e.Descripcion).ThenBy(e => e.Id)
            .ApplyPaging(pagina, tamano).ToListAsync(cancellationToken);
        return new ResultadoPaginado<EntidadRespuestaDto>(total, pagina, tamano, entidades.Select(EntidadRespuestaDto.Desde).ToList());
    }

    public async Task<EntidadRespuestaDto> ObtenerAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        return EntidadRespuestaDto.Desde(await BuscarPorIdAsync(db, id, cancellationToken));
    }

    public async Task<List<CatalogoAplicacionDto>> AplicacionesAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        return await db.Aplicaciones.AsNoTracking().Where(a => !a.EsEliminado && a.Activo)
            .OrderBy(a => a.Descripcion)
            .Select(a => new CatalogoAplicacionDto(a.Id, a.Descripcion))
            .ToListAsync(cancellationToken);
    }

    public async Task CrearAsync(EntidadGuardarDto datos, CancellationToken cancellationToken)
    {
        await ValidarAsync(datos, cancellationToken);
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var entidad = new EntidadFirmaEntidad
        {
            Id = Guid.NewGuid(), FechaCreacion = FechaEcuador.Ahora, CreadoPor = usuarioActual.ObtenerId()
        };
        await AplicarAsync(db, entidad, datos, cancellationToken);
        db.EntidadesFirma.Add(entidad);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ActualizarAsync(EntidadGuardarDto datos, CancellationToken cancellationToken)
    {
        await ValidarAsync(datos, cancellationToken);
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var entidad = await BuscarPorIdAsync(db, datos.Id, cancellationToken);
        await AplicarAsync(db, entidad, datos, cancellationToken);
        entidad.FechaModificacion = FechaEcuador.Ahora;
        entidad.ModificadoPor = usuarioActual.ObtenerId();
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Borrado lógico: las solicitudes ya emitidas conservan su entidad.</summary>
    public async Task EliminarAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var entidad = await BuscarPorIdAsync(db, id, cancellationToken);
        if (entidad.Codigo is not null)
            throw new ReglaNegocioException("Esta entidad tiene reglas propias en el sistema y no se puede eliminar.");

        entidad.EsEliminado = true;
        entidad.FechaEliminacion = FechaEcuador.Ahora;
        entidad.EliminadoPor = usuarioActual.ObtenerId();
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task ValidarAsync(EntidadGuardarDto datos, CancellationToken cancellationToken)
    {
        var resultado = await validador.ValidateAsync(datos, cancellationToken);
        if (!resultado.IsValid)
            throw new ValidacionAppException(resultado.Errors);
    }

    private static async Task<EntidadFirmaEntidad> BuscarPorIdAsync(BddDocSignerContext db, Guid id, CancellationToken cancellationToken) =>
        await db.EntidadesFirma.Include(e => e.Aplicacion).FirstOrDefaultAsync(e => e.Id == id && !e.EsEliminado, cancellationToken)
        ?? throw new NotFoundAppException("No se encontró la entidad.");

    private static async Task AplicarAsync(BddDocSignerContext db, EntidadFirmaEntidad e, EntidadGuardarDto d, CancellationToken cancellationToken)
    {
        var nombre = d.Descripcion.Trim();
        var normalizado = nombre.ToLower();
        if (await db.EntidadesFirma.AnyAsync(x => x.Id != e.Id && !x.EsEliminado && x.Descripcion.ToLower() == normalizado, cancellationToken))
            throw new ReglaNegocioException("Ya existe una entidad con ese nombre.");
        if (!await db.Aplicaciones.AnyAsync(a => a.Id == d.AplicacionId && !a.EsEliminado, cancellationToken))
            throw new ReglaNegocioException("La aplicación indicada no existe.");

        e.Descripcion = nombre;
        e.AplicacionId = d.AplicacionId;
        e.MesesVigencia = d.MesesVigencia;
        e.Otp = d.RequiereOtp ? 1 : 0;
        e.MetodoFirma = d.MetodoFirma;
        e.PosicionFirma = Texto(d.PosicionFirma);
        e.Clase = d.Clase;
        e.SubClase = d.SubClase;
        e.SubirGestorDocumental = d.SubirGestorDocumental ? 1 : 0;
        e.TipoDocumento = Texto(d.TipoDocumento);
        e.TipoDocumentoEnvio = d.TipoDocumentoEnvio;
        e.TextoContenido = Texto(d.TextoContenido);
        e.TextoAceptacion = Texto(d.TextoAceptacion);
        e.TextoRechazo = Texto(d.TextoRechazo);
        e.TextoExpirado = Texto(d.TextoExpirado);
        e.TextoRecordatorio = Texto(d.TextoRecordatorio);
    }

    private static string Texto(string valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}

public sealed record CatalogoAplicacionDto(Guid Id, string Descripcion);
