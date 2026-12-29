using DocSigner.Core.Excepciones;
using DocSigner.Core.Seguridad;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Firmas.CatalogoCredenciales;
using DocSigner.Features.Firmas.Cliente.EditarCliente;
using DocSigner.Features.Firmas.Cliente.SincronizarClienteDesdeMicroservicio;
using DocSigner.Features.Firmas.Entidad;
using DocSigner.Features.Firmas.FirmaPublica;
using DocSigner.Features.Firmas.Solicitud;
using DocSigner.Features.Firmas.Solicitud.Crear;
using DocSigner.Features.Firmas.Solicitud.Documento;
using DocSigner.Infrastructure.AlmacenDocumentos;
using DocSigner.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PdfSharp.Pdf.IO;

namespace DocSigner.Features.Firmas.Turnos;

public sealed class FirmanteTurnoDto
{
    public string Identificacion { get; set; }
    public string Nombres { get; set; }
    public string Apellidos { get; set; }
    public string Email { get; set; }
    public string Celular { get; set; }
}

/// <summary>Cuerpo de <c>POST /api/docsigner/firma-turnos</c>. El orden de <see cref="Firmantes"/> es el orden de firma.</summary>
public sealed class CrearFirmaTurnosDto
{
    public Guid EntidadId { get; set; }
    public string Codigo { get; set; }
    public string EmailNotificantes { get; set; }
    /// <summary>PDF en Base64.</summary>
    public List<byte[]> Archivo { get; set; } = [];
    /// <summary>Acrónimo del certificado de la empresa que sella al final; vacío = sin sello.</summary>
    public string CertificadoAcronimo { get; set; }
    public List<FirmanteTurnoDto> Firmantes { get; set; } = [];
}

public sealed record FirmaTurnosCreadaDto(Guid Id);

public class CrearFirmaTurnosValidador : AbstractValidator<CrearFirmaTurnosDto>
{
    public const int MaximoFirmantes = 10;
    public const int MaximoArchivos = 10;
    public const int MaximoBytesArchivo = 20 * 1024 * 1024;

    public CrearFirmaTurnosValidador()
    {
        RuleFor(x => x.EntidadId).NotEmpty().WithMessage("Seleccione una entidad.");
        RuleFor(x => x.Codigo).MaximumLength(100).WithMessage("El código no puede superar 100 caracteres.");
        RuleFor(x => x.CertificadoAcronimo).MaximumLength(SelloEmpresaManejador.MaximoAcronimo)
            .WithMessage($"El acrónimo del certificado no puede superar {SelloEmpresaManejador.MaximoAcronimo} caracteres.");

        RuleFor(x => x.Archivo).Must(a => a is { Count: > 0 and <= MaximoArchivos })
            .WithMessage($"Adjunte entre 1 y {MaximoArchivos} documentos PDF.");
        RuleForEach(x => x.Archivo)
            .Must(a => a is { Length: > 0 and <= MaximoBytesArchivo } && a.AsSpan().StartsWith("%PDF"u8))
            .WithMessage("Cada documento debe ser un PDF de hasta 20 MB.");

        RuleFor(x => x.Firmantes).Must(f => f is { Count: > 0 and <= MaximoFirmantes })
            .WithMessage($"Agregue entre 1 y {MaximoFirmantes} firmantes.");
        RuleForEach(x => x.Firmantes).ChildRules(firmante =>
        {
            firmante.RuleFor(f => f.Identificacion).NotEmpty().MaximumLength(20).WithMessage("La identificación del firmante es obligatoria.");
            firmante.RuleFor(f => f.Nombres).NotEmpty().MaximumLength(100).WithMessage("Los nombres del firmante son obligatorios.");
            firmante.RuleFor(f => f.Apellidos).NotEmpty().MaximumLength(100).WithMessage("Los apellidos del firmante son obligatorios.");
            firmante.RuleFor(f => f.Email).NotEmpty().EmailAddress().MaximumLength(200).WithMessage("El correo del firmante no es válido.");
            firmante.RuleFor(f => f.Celular).NotEmpty().MaximumLength(20).WithMessage("El celular del firmante es obligatorio.");
        });
    }
}

/// <summary>
/// Crea en una sola operación la solicitud maestra, sus firmantes en orden y los documentos originales, y avisa al primero.
/// </summary>
public class CrearFirmaTurnosManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    IValidator<CrearFirmaTurnosDto> validador,
    IUsuarioActual usuarioActual,
    SincronizarClienteDesdeMicroservicioManejador sincronizarCliente,
    ICatalogoCredencialesQueryService catalogoCredencialesQueryService,
    SelloEmpresaManejador sello,
    AvanzarTurnoManejador avanzar,
    IAlmacenDocumentos almacenDocumentos,
    IOptions<FirmaPublicaOpciones> opcionesFirma)
{
    public async Task<FirmaTurnosCreadaDto> EjecutarAsync(CrearFirmaTurnosDto datos, CancellationToken cancellationToken = default)
    {
        var validacion = await validador.ValidateAsync(datos, cancellationToken);
        if (!validacion.IsValid)
            throw new ValidacionAppException(validacion.Errors);

        var certificado = string.IsNullOrWhiteSpace(datos.CertificadoAcronimo) ? null : datos.CertificadoAcronimo.Trim();
        if (certificado is not null)
            await sello.ComprobarAsync(certificado, cancellationToken);

        // Cada PDF gana una página en blanco al final: ahí se estampan las firmas sin tapar el contenido.
        var archivos = datos.Archivo.Select(AgregarPaginaEnBlanco).ToList();

        await using var db = await fabricaContexto.CrearDbContextDocSignerAsync();
        var entidad = await db.EntidadesFirma.FirstOrDefaultAsync(e => e.Id == datos.EntidadId && !e.EsEliminado, cancellationToken)
            ?? throw new NotFoundAppException("No se encontró la entidad.");
        if (entidad.MetodoFirma == MetodoFirma.CertificadoP12)
            throw new ReglaNegocioException("Esta entidad solo permite firmar con certificado .p12, que no admite varios firmantes.");

        var urlFirma = (await catalogoCredencialesQueryService.BuscarPorIdentificadorAsync("DOCSIGNERFIRMASIMPLE", cancellationToken))?.Url;
        if (string.IsNullOrWhiteSpace(urlFirma) && string.IsNullOrWhiteSpace(opcionesFirma.Value.UrlBasePaginaFirma))
            throw new ReglaNegocioException("No está configurada la dirección de la página de firma.");

        foreach (var firmante in datos.Firmantes)
        {
            var identificacion = firmante.Identificacion.Trim();
            await sincronizarCliente.EjecutarAsync(new SincronizarClienteDesdeMicroservicioSolicitudDto
            {
                Identificacion = identificacion,
                Cliente = new EditarClienteSolicitudDto
                {
                    Identificacion = identificacion,
                    Nombres = firmante.Nombres.Trim(),
                    ApellidoPaterno = firmante.Apellidos.Trim()
                }
            });
        }

        var ahora = FechaEcuador.Ahora;
        var maestraId = Guid.NewGuid();
        var guardadoId = await db.ObtenerEstadoIdAsync(CodigosCatalogo.Estados.Guardado, cancellationToken);
        var maestra = new SolicitudEntidad
        {
            Id = maestraId, IdDependiente = maestraId, EstadoId = guardadoId, EntidadId = entidad.Id,
            TipoId = await db.ObtenerTipoIdAsync(CodigosCatalogo.Tipos.Maestra, cancellationToken),
            Codigo = datos.Codigo?.Trim(),
            Identificacion = $"{ConstantesNegocio.Parametros.PrefijoSolicitudMaestra}{maestraId.ToString("N")[..14].ToUpperInvariant()}",
            // El correo de la maestra es el de quien envía: recibe el documento final.
            Email = usuarioActual.ObtenerEmail() ?? string.Empty,
            Celular = datos.Firmantes[0].Celular.Trim(),
            EmailNotificantes = datos.EmailNotificantes?.Trim(),
            FechaIngreso = ahora, FechaVigencia = ahora.AddMonths(entidad.MesesVigencia),
            IngresoGestorDocumental = 0, SignUuid = string.Empty, DocId = string.Empty, UrlFirma = string.Empty,
            MotivoRechazo = string.Empty, SolicitudValida = 0,
            FirmarP12 = certificado is null ? 0 : 1, FirmanteFirmarP12 = certificado
        };
        db.Solicitudes.Add(maestra);

        for (var i = 0; i < datos.Firmantes.Count; i++)
        {
            var firmante = datos.Firmantes[i];
            var id = Guid.NewGuid();
            db.SolicitudesDetalle.Add(new SolicitudDetalleEntidad
            {
                Id = id, IdDependiente = id, SolicitudId = maestraId, EstadoId = guardadoId, Orden = i + 1,
                Identificacion = firmante.Identificacion.Trim(), Email = firmante.Email.Trim(), Celular = firmante.Celular.Trim(),
                FechaIngreso = ahora, FechaVigencia = maestra.FechaVigencia, IngresoGestorDocumental = 0,
                SignUuid = string.Empty, DocId = string.Empty, MotivoRechazo = string.Empty, SolicitudValida = 0,
                UrlFirma = ConstructorUrlFirma.Construir(urlFirma, opcionesFirma.Value.UrlBasePaginaFirma, id)
            });
        }

        var rutas = new List<string>();
        try
        {
            for (var i = 0; i < archivos.Count; i++)
            {
                var documento = new DocumentoEntidad
                {
                    Id = Guid.NewGuid(), SolicitudId = maestraId,
                    Nombre = $"{maestra.Identificacion} - {entidad.Descripcion.ToUpperInvariant()} - {i + 1}",
                    Extension = ".pdf", Tipo = "application/pdf", Activo = true, FechaCreacion = ahora,
                    CreadoPor = usuarioActual.ObtenerId()
                };
                rutas.Add(await documento.GuardarContenidoAsync(almacenDocumentos, maestraId, archivos[i], cancellationToken));
                db.Documentos.Add(documento);
            }

            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception)
        {
            await almacenDocumentos.EliminarSilenciosoAsync(rutas);
            throw;
        }

        // Entrega el documento al primer firmante y le envía su enlace. Si falla, se puede reenviar desde el seguimiento.
        await avanzar.IntentarAsync(maestraId);
        return new FirmaTurnosCreadaDto(maestraId);
    }

    private static byte[] AgregarPaginaEnBlanco(byte[] pdf)
    {
        // Añadir una página reescribe el archivo y dejaría sin validez las firmas que ya tenga.
        if (pdf.AsSpan().IndexOf("/ByteRange"u8) >= 0)
            throw new ReglaNegocioException("Uno de los documentos ya tiene una firma electrónica y no puede enviarse por turnos.");

        try
        {
            using var salida = new MemoryStream();
            using (var documento = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify))
            {
                documento.AddPage();
                documento.Save(salida, false);
            }
            return salida.ToArray();
        }
        catch (Exception)
        {
            // PDFsharp lanza tipos distintos según lo que no soporte del archivo.
            throw new ReglaNegocioException("Uno de los PDF no se pudo abrir; puede estar dañado o protegido.");
        }
    }
}
