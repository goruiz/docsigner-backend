using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Autenticacion;
using DocSigner.Features.Firmas.Aplicacion;
using DocSigner.Features.Firmas.CatalogoCredenciales;
using DocSigner.Features.Firmas.Certificado;
using DocSigner.Features.Firmas.Entidad;
using DocSigner.Features.Firmas.Estado;
using DocSigner.Features.Firmas.FirmaP12;
using DocSigner.Features.Firmas.Solicitud;
using DocSigner.Features.Firmas.Solicitud.Documento;
using DocSigner.Features.Firmas.Tipo;
using DocSigner.Features.Firmas.Turnos;
using DocSigner.Features.Gestion.Dominio;
using DocSigner.Infrastructure.AlmacenDocumentos;
using DocSigner.Tests.Infra;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PdfSharp.Pdf.IO;

namespace DocSigner.Tests.Integracion;

/// <summary>
/// Firma por turnos: creación, entrega al siguiente, cierre con sello de la empresa y rechazo. La firma de un firmante usa un
/// bloqueo propio de SQL Server, así que aquí su resultado se simula agregando la fila firmada con sus documentos.
/// </summary>
public sealed class FirmaTurnosApiPruebas : IDisposable
{
    private const string Base = "/api/docsigner/firma-turnos";

    private readonly DocSignerApiFactory fabrica = new();
    private readonly HttpClient cliente;
    private readonly Dictionary<string, EstadoEntidad> estados = [];
    private readonly Guid entidad = Guid.NewGuid();
    private readonly Guid entidadP12 = Guid.NewGuid();
    private const int Administrador = AutenticacionDePrueba.IdAdministrador;
    private const int Visor = 2000;
    private const string CorreoVisor = "visor@ejemplo.test";

    public FirmaTurnosApiPruebas() => cliente = fabrica.CreateClient();

    public void Dispose()
    {
        cliente.Dispose();
        fabrica.Dispose();
    }

    private async Task SembrarAsync()
    {
        await using var db = await fabrica.Fabrica.CrearDbContextDocSignerAsync();
        foreach (var codigo in new[] { CodigosCatalogo.Estados.Guardado, CodigosCatalogo.Estados.Firmado, CodigosCatalogo.Estados.Rechazado, CodigosCatalogo.Estados.Cancelado })
        {
            var estado = new EstadoEntidad { Id = Guid.NewGuid(), Codigo = codigo, Descripcion = $"Estado {codigo}" };
            estados[codigo] = estado;
            db.Estados.Add(estado);
        }

        db.Tipos.Add(new TipoEntidad { Id = Guid.NewGuid(), Codigo = CodigosCatalogo.Tipos.Maestra, Descripcion = "Maestra" });
        var aplicacion = new AplicacionEntidad { Id = Guid.NewGuid(), CodigoIntegracion = 7, Descripcion = "App" };
        db.Aplicaciones.Add(aplicacion);
        db.EntidadesFirma.Add(new EntidadFirmaEntidad { Id = entidad, AplicacionId = aplicacion.Id, Codigo = "CONTRATO", Descripcion = "Contrato", MesesVigencia = 1 });
        db.EntidadesFirma.Add(new EntidadFirmaEntidad { Id = entidadP12, AplicacionId = aplicacion.Id, Codigo = "SOLO_P12", Descripcion = "Solo P12", MesesVigencia = 1, MetodoFirma = MetodoFirma.CertificadoP12 });
        foreach (var nombre in new[] { "SOLICITUD", "FIRMADO", "RECHAZADO" })
            db.CatalogoCredenciales.Add(new CatalogoCredencialEntidad
            {
                Id = Guid.NewGuid(), Identificador = "PLANTILLACORREOELECTRONICO" + nombre, PlantillaHtml = "<p>[ENTIDAD]<br />Referencia: [USUARIO]</p><p>[LINK]</p>", Activo = true
            });
        db.Certificados.Add(new CertificadoEntidad
        {
            Id = Guid.NewGuid(), Nombre = "Empresa", Acronimo = "EMPRESA", Clave = CertificadosDePrueba.Clave,
            Archivo = CertificadosDePrueba.CrearP12(), Activo = true
        });
        db.PermisosVisualizacion.AddRange(
            new PermisoVisualizacion { Id = 1, Descripcion = PermisoVisualizacion.DescripcionUsuario },
            new PermisoVisualizacion { Id = 2, Descripcion = PermisoVisualizacion.DescripcionAdministrador });
        db.UsuariosEntidad.AddRange(
            new UsuarioEntidad { Id = Administrador, Nombres = "Ada", Apellidos = "Admin", Email = "admin@docsigner.example", PermisoVisualizacionId = 2 },
            new UsuarioEntidad { Id = Visor, Nombres = "Vera", Apellidos = "Visor", Email = CorreoVisor, PermisoVisualizacionId = 1 });
        await db.SaveChangesAsync();
    }

    private object Cuerpo(int firmantes = 3, Guid? entidadId = null, string? certificado = null, byte[]? pdf = null) => new
    {
        entidadId = entidadId ?? entidad,
        codigo = "CTR-9",
        certificadoAcronimo = certificado,
        archivo = new[] { pdf ?? CertificadosDePrueba.CrearPdf() },
        firmantes = Enumerable.Range(1, firmantes).Select(i => new
        {
            identificacion = $"091234567{i % 10}", nombres = $"Firmante{i}", apellidos = "Prueba",
            email = $"f{i}@ejemplo.test", celular = "0991234567"
        }).ToArray()
    };

    private async Task<Guid> CrearAsync(int firmantes = 3, string? certificado = null)
    {
        var respuesta = await cliente.PostAsJsonAsync(Base, Cuerpo(firmantes, certificado: certificado));
        Assert.True(respuesta.StatusCode == HttpStatusCode.Created, await respuesta.Content.ReadAsStringAsync());
        return (await respuesta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<List<SolicitudDetalleEntidad>> FirmantesAsync(Guid maestraId)
    {
        await using var db = await fabrica.Fabrica.CrearDbContextDocSignerAsync();
        return await db.SolicitudesDetalle.Where(d => d.SolicitudId == maestraId && d.Id == d.IdDependiente)
            .OrderBy(d => d.Orden).ToListAsync();
    }

    private async Task<List<byte[]>> DocumentosAsync(Guid solicitudId, bool detalle = true)
    {
        await using var db = await fabrica.Fabrica.CrearDbContextDocSignerAsync();
        var documentos = await db.Documentos.Where(d => detalle ? d.SolicitudDetalleId == solicitudId : d.SolicitudId == solicitudId).ToListAsync();
        var contenidos = new List<byte[]>();
        foreach (var documento in documentos.OrderBy(d => d.Nombre))
            contenidos.Add((await documento.LeerContenidoAsync(fabrica.Almacen))!);
        return contenidos;
    }

    /// <summary>Lo que deja la firma de un firmante: una fila firmada hija de la suya, con el PDF resultante.</summary>
    private async Task<byte[]> SimularFirmaAsync(Guid maestraId, int orden)
    {
        var original = (await FirmantesAsync(maestraId))[orden - 1];
        var firmado = (await DocumentosAsync(original.Id))[0].Concat(System.Text.Encoding.ASCII.GetBytes($"\n%firma-{orden}\n")).ToArray();
        var fila = new SolicitudDetalleEntidad
        {
            Id = Guid.NewGuid(), IdDependiente = original.Id, SolicitudId = maestraId, EstadoId = estados[CodigosCatalogo.Estados.Firmado].Id,
            Orden = orden, Identificacion = original.Identificacion, Email = original.Email, FechaIngreso = FechaEcuador.Ahora,
            FechaVigencia = original.FechaVigencia
        };
        var documento = new DocumentoEntidad
        {
            Id = Guid.NewGuid(), SolicitudDetalleId = fila.Id, Nombre = "firmado", Extension = ".pdf", Tipo = "application/pdf",
            Activo = true, FechaCreacion = FechaEcuador.Ahora
        };
        await documento.GuardarContenidoAsync(fabrica.Almacen, fila.Id, firmado);

        await using var db = await fabrica.Fabrica.CrearDbContextDocSignerAsync();
        db.SolicitudesDetalle.Add(fila);
        db.Documentos.Add(documento);
        await db.SaveChangesAsync();
        return firmado;
    }

    private async Task AvanzarAsync(Guid maestraId)
    {
        using var ambito = fabrica.Services.CreateScope();
        await ambito.ServiceProvider.GetRequiredService<AvanzarTurnoManejador>().EjecutarAsync(maestraId, false, CancellationToken.None);
    }

    private async Task<JsonElement> ListaAsync(string consulta = "") => await cliente.GetFromJsonAsync<JsonElement>(Base + consulta);

    private async Task<JsonElement> DetalleAsync(Guid id) => await cliente.GetFromJsonAsync<JsonElement>($"{Base}/{id}");

    /// <summary>El detalle de cada envío de la lista del usuario de la sesión.</summary>
    private async Task<List<JsonElement>> SeguimientoAsync()
    {
        var detalles = new List<JsonElement>();
        foreach (var envio in (await ListaAsync()).GetProperty("elementos").EnumerateArray())
            detalles.Add(await DetalleAsync(envio.GetProperty("id").GetGuid()));
        return detalles;
    }

    private async Task<JsonElement> EnlaceAsync(Guid id) =>
        await cliente.GetFromJsonAsync<JsonElement>($"/api/docsigner/firma-publica/{id}");

    private IEnumerable<string> Destinatarios => fabrica.Correo.Enviados.Select(c => c.Destinatarios);

    [Fact]
    public async Task Crear_AvisaSoloAlPrimeroYLeEntregaElDocumentoConUnaPaginaMas()
    {
        await SembrarAsync();

        var id = await CrearAsync();

        var firmantes = await FirmantesAsync(id);
        Assert.Equal([1, 2, 3], firmantes.Select(f => f.Orden!.Value));
        Assert.Equal(["f1@ejemplo.test"], Destinatarios);
        var cuerpo = fabrica.Correo.Enviados.Single().CuerpoHtml;
        Assert.Contains(firmantes[0].Id.ToString(), cuerpo);
        Assert.DoesNotContain("CTR-9", cuerpo);
        Assert.DoesNotContain("Referencia", cuerpo);
        var documento = Assert.Single(await DocumentosAsync(firmantes[0].Id));
        using var pdf = PdfReader.Open(new MemoryStream(documento), PdfDocumentOpenMode.Import);
        Assert.Equal(2, pdf.PageCount);
        Assert.Empty(await DocumentosAsync(firmantes[1].Id));

        var envio = Assert.Single((await SeguimientoAsync()));
        Assert.Equal("EnCurso", envio.GetProperty("estado").GetString());
        Assert.Equal(["EnTurno", "EnEspera", "EnEspera"],
            envio.GetProperty("firmantes").EnumerateArray().Select(f => f.GetProperty("estado").GetString()));
        Assert.Equal("Firmante1 Prueba", envio.GetProperty("firmantes")[0].GetProperty("nombre").GetString());
    }

    [Fact]
    public async Task Crear_RechazaDatosQueNoSirvenParaFirmarPorTurnos()
    {
        await SembrarAsync();

        var cuerpos = new[]
        {
            Cuerpo(firmantes: 0), Cuerpo(firmantes: 11), Cuerpo(pdf: "no es pdf"u8.ToArray()),
            Cuerpo(entidadId: entidadP12), Cuerpo(certificado: "NO_EXISTE")
        };

        foreach (var cuerpo in cuerpos)
            Assert.Equal(HttpStatusCode.BadRequest, (await cliente.PostAsJsonAsync(Base, cuerpo)).StatusCode);
        Assert.Empty((await SeguimientoAsync()));
        Assert.Empty(fabrica.Correo.Enviados);
    }

    [Fact]
    public async Task Enlace_DeQuienTodaviaNoTieneElTurno_NoMuestraDocumentosNiPermiteFirmar()
    {
        await SembrarAsync();
        var firmantes = await FirmantesAsync(await CrearAsync());

        var primero = await EnlaceAsync(firmantes[0].Id);
        var segundo = await EnlaceAsync(firmantes[1].Id);
        var firmar = await cliente.PostAsJsonAsync($"/api/docsigner/firma-publica/{firmantes[1].Id}/firmar", new { aceptaTerminos = true });
        var rechazar = await cliente.PostAsJsonAsync($"/api/docsigner/firma-publica/{firmantes[1].Id}/rechazar", new { motivo = "No" });

        Assert.Equal("Pendiente", primero.GetProperty("estado").GetString());
        Assert.Equal(1, primero.GetProperty("turno").GetInt32());
        Assert.Equal(3, primero.GetProperty("totalFirmantes").GetInt32());
        Assert.False(primero.GetProperty("permiteFirmaP12").GetBoolean());
        Assert.Equal("EnEspera", segundo.GetProperty("estado").GetString());
        Assert.Empty(segundo.GetProperty("documentos").EnumerateArray());
        Assert.Equal(HttpStatusCode.BadRequest, firmar.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, rechazar.StatusCode);

        var documentoId = primero.GetProperty("documentos")[0].GetProperty("id").GetGuid();
        var propio = await cliente.GetAsync($"/api/docsigner/firma-publica/{firmantes[0].Id}/documentos/{documentoId}");
        var ajeno = await cliente.GetAsync($"/api/docsigner/firma-publica/{firmantes[1].Id}/documentos/{documentoId}");
        Assert.Equal(HttpStatusCode.OK, propio.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
    }

    [Fact]
    public async Task Avanzar_EntregaAlSiguienteElPdfYaFirmadoUnaSolaVez()
    {
        await SembrarAsync();
        var id = await CrearAsync();
        var firmado = await SimularFirmaAsync(id, 1);

        await AvanzarAsync(id);
        await AvanzarAsync(id);

        var firmantes = await FirmantesAsync(id);
        Assert.Equal(firmado, Assert.Single(await DocumentosAsync(firmantes[1].Id)));
        Assert.Empty(await DocumentosAsync(firmantes[2].Id));
        Assert.Equal(["f1@ejemplo.test", "f2@ejemplo.test"], Destinatarios);

        var reenvio = await cliente.PostAsync($"{Base}/{id}/reenviar", null);
        Assert.Equal(HttpStatusCode.NoContent, reenvio.StatusCode);
        Assert.Equal(["f1@ejemplo.test", "f2@ejemplo.test", "f2@ejemplo.test"], Destinatarios);
    }

    [Fact]
    public async Task Avanzar_CuandoFirmanTodos_PublicaElDocumentoFinalConElSelloDeLaEmpresa()
    {
        await SembrarAsync();
        var id = await CrearAsync(firmantes: 2, certificado: "EMPRESA");
        await SimularFirmaAsync(id, 1);
        await AvanzarAsync(id);
        var ultimo = await SimularFirmaAsync(id, 2);

        await AvanzarAsync(id);
        await AvanzarAsync(id);

        var envio = Assert.Single((await SeguimientoAsync()));
        Assert.Equal("Completada", envio.GetProperty("estado").GetString());
        var final = Assert.Single(await DocumentosAsync(envio.GetProperty("documentoFinalId").GetGuid(), detalle: false));
        Assert.NotEqual(ultimo, final);
        using (var pdf = PdfReader.Open(new MemoryStream(final), PdfDocumentOpenMode.Import))
            Assert.Equal(2, pdf.PageCount);
        Assert.True(FirmadorPdfP12.Verificar(final).Valida);
        // Con sello, los dos firmantes y quien envió reciben la versión final una sola vez.
        Assert.Equal(["admin@docsigner.example", "f1@ejemplo.test", "f2@ejemplo.test"],
            fabrica.Correo.Enviados.Where(c => c.Adjuntos is not null).Select(c => c.Destinatarios).Order());

        var descarga = await cliente.GetFromJsonAsync<List<string>>($"{Base}/{id}/documentos");
        Assert.Equal(final, Convert.FromBase64String(Assert.Single(descarga!)));
    }

    [Fact]
    public async Task Cerrar_SiElSelloFalla_QuedaPorCerrarYSeCompletaAlReintentar()
    {
        await SembrarAsync();
        var id = await CrearAsync(firmantes: 1, certificado: "EMPRESA");
        await SimularFirmaAsync(id, 1);
        await CambiarCertificadoAsync(activo: false);

        var fallido = await cliente.PostAsync($"{Base}/{id}/reenviar", null);
        var pendiente = Assert.Single((await SeguimientoAsync()));

        Assert.Equal(HttpStatusCode.BadRequest, fallido.StatusCode);
        Assert.Equal("PorCerrar", pendiente.GetProperty("estado").GetString());

        await CambiarCertificadoAsync(activo: true);
        Assert.Equal(HttpStatusCode.NoContent, (await cliente.PostAsync($"{Base}/{id}/reenviar", null)).StatusCode);
        Assert.Equal("Completada", Assert.Single((await SeguimientoAsync())).GetProperty("estado").GetString());
    }

    private async Task CambiarCertificadoAsync(bool activo)
    {
        await using var db = await fabrica.Fabrica.CrearDbContextDocSignerAsync();
        (await db.Certificados.SingleAsync()).Activo = activo;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Rechazar_DetieneLaCadenaYDejaElMotivoEnElSeguimiento()
    {
        await SembrarAsync();
        var id = await CrearAsync();
        await SimularFirmaAsync(id, 1);
        await AvanzarAsync(id);
        var firmantes = await FirmantesAsync(id);

        var respuesta = await cliente.PostAsJsonAsync($"/api/docsigner/firma-publica/{firmantes[1].Id}/rechazar", new { motivo = "Monto errado" });

        Assert.True(respuesta.StatusCode == HttpStatusCode.OK, await respuesta.Content.ReadAsStringAsync());
        var envio = Assert.Single((await SeguimientoAsync()));
        Assert.Equal("Rechazada", envio.GetProperty("estado").GetString());
        Assert.Equal("Monto errado", envio.GetProperty("firmantes")[1].GetProperty("motivoRechazo").GetString());
        Assert.Equal("Rechazada", (await EnlaceAsync(firmantes[1].Id)).GetProperty("estado").GetString());
        Assert.Equal("NoDisponible", (await EnlaceAsync(firmantes[2].Id)).GetProperty("estado").GetString());
        Assert.Equal("Firmada", (await EnlaceAsync(firmantes[0].Id)).GetProperty("estado").GetString());
        Assert.Contains("admin@docsigner.example", Destinatarios);

        await AvanzarAsync(id);
        Assert.Empty(await DocumentosAsync(firmantes[2].Id));
    }

    [Fact]
    public async Task UnUsuario_CreaYConsultaSoloSusEnvios()
    {
        await SembrarAsync();
        var delAdministrador = await CrearAsync();
        AutenticacionDePrueba.ComoVisualizador(cliente, Visor, CorreoVisor);
        var propio = await CrearAsync();

        var lista = await ListaAsync();
        Assert.Equal(1, lista.GetProperty("total").GetInt32());
        Assert.Equal(propio, lista.GetProperty("elementos")[0].GetProperty("id").GetGuid());
        Assert.NotNull((await DetalleAsync(propio)).GetProperty("firmantes")[0].GetProperty("urlFirma").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await cliente.PostAsync($"{Base}/{propio}/reenviar", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{Base}/{delAdministrador}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{Base}/{delAdministrador}/documentos")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PostAsync($"{Base}/{delAdministrador}/reenviar", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync($"{Base}?usuarioId={Administrador}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync($"{Base}/usuarios")).StatusCode);
    }

    [Fact]
    public async Task UnUsuario_NoPuedeUsarLaFirmaDeLaEmpresa()
    {
        await SembrarAsync();
        AutenticacionDePrueba.ComoVisualizador(cliente, Visor, CorreoVisor);

        var respuesta = await cliente.PostAsJsonAsync(Base, Cuerpo(certificado: "EMPRESA"));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Empty(fabrica.Correo.Enviados);
    }

    [Fact]
    public async Task ElAdministrador_VeLosEnviosDeTodosSinElEnlaceAjeno()
    {
        await SembrarAsync();
        AutenticacionDePrueba.ComoVisualizador(cliente, Visor, CorreoVisor);
        var id = await CrearAsync();
        AutenticacionDePrueba.ComoAdministrador(cliente);

        var usuarios = (await cliente.GetFromJsonAsync<JsonElement>($"{Base}/usuarios")).GetProperty("elementos");
        Assert.Equal([Visor, Administrador], usuarios.EnumerateArray().Select(u => u.GetProperty("usuarioId").GetInt32()));
        Assert.Equal(1, usuarios[0].GetProperty("total").GetInt32());
        Assert.Equal(1, usuarios[0].GetProperty("pendientes").GetInt32());
        Assert.Equal(0, usuarios[1].GetProperty("total").GetInt32());

        var lista = await ListaAsync($"?usuarioId={Visor}");
        Assert.Equal("Vera Visor", lista.GetProperty("usuario").GetString());
        Assert.Equal(3, lista.GetProperty("elementos")[0].GetProperty("totalFirmantes").GetInt32());

        var detalle = await DetalleAsync(id);
        Assert.Equal(Visor, detalle.GetProperty("usuarioId").GetInt32());
        // Los nulos no viajan en el JSON.
        Assert.False(detalle.GetProperty("firmantes")[0].TryGetProperty("urlFirma", out _));
        Assert.Equal(HttpStatusCode.NoContent, (await cliente.PostAsync($"{Base}/{id}/reenviar", null)).StatusCode);
    }

    [Fact]
    public async Task Listas_EstanPaginadas()
    {
        await SembrarAsync();
        var primero = await CrearAsync(firmantes: 1);
        var segundo = await CrearAsync(firmantes: 1);

        var envios = await ListaAsync("?pagina=2&tamanoPagina=1");
        Assert.Equal(2, envios.GetProperty("total").GetInt32());
        Assert.Equal(primero, Assert.Single(envios.GetProperty("elementos").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.NotEqual(primero, segundo);

        var usuarios = await cliente.GetFromJsonAsync<JsonElement>($"{Base}/usuarios?pagina=2&tamanoPagina=1");
        Assert.Equal(2, usuarios.GetProperty("total").GetInt32());
        Assert.Equal(Visor, Assert.Single(usuarios.GetProperty("elementos").EnumerateArray()).GetProperty("usuarioId").GetInt32());
    }
}
