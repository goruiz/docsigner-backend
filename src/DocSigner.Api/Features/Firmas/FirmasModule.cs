using DocSigner.Features.Firmas.Aplicacion.ObtenerTodosAplicaciones;
using DocSigner.Features.Firmas.CatalogoCredenciales;
using DocSigner.Features.Firmas.CatalogoCredenciales.Crear;
using DocSigner.Features.Firmas.CatalogoCredenciales.Editar;
using DocSigner.Features.Firmas.CatalogoCredenciales.Eliminar;
using DocSigner.Features.Firmas.CatalogoCredenciales.ObtenerCatalogoCredencialPorId;
using DocSigner.Features.Firmas.CatalogoCredenciales.ObtenerTodosCatalogoCredenciales;
using DocSigner.Features.Firmas.Diagnostico;
using DocSigner.Features.Firmas.Certificado.Crear;
using DocSigner.Features.Firmas.Certificado.Editar;
using DocSigner.Features.Firmas.Certificado.Eliminar;
using DocSigner.Features.Firmas.Certificado.ObtenerCertificadoPorAcronimo;
using DocSigner.Features.Firmas.Certificado.ObtenerCertificadoPorId;
using DocSigner.Features.Firmas.Certificado.ObtenerTodosCertificados;
using DocSigner.Features.Firmas.Cliente.EditarCliente;
using DocSigner.Features.Firmas.Cliente.Infraestructura;
using DocSigner.Features.Firmas.Cliente.ObtenerClientePorIdentificacion;
using DocSigner.Features.Firmas.Cliente.ObtenerTodosClientes;
using DocSigner.Features.Firmas.Cliente.SincronizarClienteDesdeMicroservicio;
using DocSigner.Features.Firmas.Entidad.ObtenerTodosEntidades;
using DocSigner.Features.Firmas.FirmaP12;
using DocSigner.Features.Firmas.FirmaPublica;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using DocSigner.Features.Firmas.Estado.ObtenerTodosEstados;
using DocSigner.Features.Firmas.Notificaciones.Correo;
using DocSigner.Features.Firmas.Notificaciones.EnviarNotificacionSolicitud;
using DocSigner.Features.Firmas.Solicitud.AnularSolicitud;
using DocSigner.Features.Firmas.Solicitud.BuscarSolicitudes;
using DocSigner.Features.Firmas.Solicitud.BuscarSolicitudUnica;
using DocSigner.Features.Firmas.Solicitud.BuscarSolicitudUnicaSinDocumento;
using DocSigner.Features.Firmas.Solicitud.BuscarUltimoEstadoGuidSolicitud;
using DocSigner.Features.Firmas.Solicitud.BuscarUltimoEstadoSolicitud;
using DocSigner.Features.Firmas.Solicitud.Crear;
using DocSigner.Features.Firmas.Solicitud.Crear.Infraestructura;
using DocSigner.Features.Firmas.Solicitud.CrearSolicitudAcreditada;
using DocSigner.Features.Firmas.Solicitud.CrearSolicitudesMasivas;
using DocSigner.Features.Firmas.Solicitud.CrearSolicitudMaestra;
using DocSigner.Features.Firmas.Solicitud.CrearSolicitudMasiva;
using DocSigner.Features.Firmas.Solicitud.Documento.DescargarDocumento;
using DocSigner.Features.Firmas.Solicitud.Documento.DescargarDocumento.Infraestructura;
using DocSigner.Features.Firmas.Solicitud.Documento.ObtenerDocumentosPorSolicitud;
using DocSigner.Features.Firmas.Solicitud.Documento.SubirDocumentoGestorDocumental.Infraestructura;
using DocSigner.Features.Firmas.Solicitud.Eclisoft.Autenticar;
using DocSigner.Features.Firmas.Solicitud.Eclisoft.ConsultarDocumentoFirmado;
using DocSigner.Features.Firmas.Solicitud.Eclisoft.CrearSolicitud;
using DocSigner.Features.Firmas.Solicitud.Eclisoft.Firmar;
using DocSigner.Features.Firmas.Solicitud.Eclisoft.GenerarOtp;
using DocSigner.Features.Firmas.Solicitud.Eclisoft.SubirDocumento;
using DocSigner.Features.Firmas.Solicitud.Eclisoft.SubirImagen;
using DocSigner.Features.Firmas.Solicitud.EnviarSolicitudDetalle;
using DocSigner.Features.Firmas.Solicitud.FallarSolicitud;
using DocSigner.Features.Firmas.Solicitud.FirmarSolicitud;
using DocSigner.Features.Firmas.Solicitud.FirmarSolicitud.Infraestructura;
using DocSigner.Features.Firmas.Solicitud.FirmarSolicitudDetalle;
using DocSigner.Features.Firmas.Solicitud.ObtenerSolicitudPorGuid;
using DocSigner.Features.Firmas.Solicitud.PreFirmar;
using DocSigner.Features.Firmas.Solicitud.PreFirmar.Infraestructura;
using DocSigner.Features.Firmas.Solicitud.RechazarSolicitud;
using DocSigner.Features.Firmas.Solicitud.Reenviar;
using DocSigner.Features.Firmas.Solicitud.Reproceso.EjecutarReprocesos;
using DocSigner.Features.Firmas.Solicitud.SolicitudDetalle.BuscarSolicitudDetalle;
using DocSigner.Features.Firmas.Solicitud.SolicitudDetalle.ObtenerSolicitudDetallePorGuid;
using DocSigner.Features.Firmas.Solicitud.WebhookConfirmacionFirma;
using DocSigner.Features.Firmas.SolicitudDetalle.Reenviar;
using DocSigner.Features.Firmas.Tipo.ObtenerTodosTipos;
using DocSigner.Features.Firmas.Turnos;
using DocSigner.Features.Firmas.UsuarioPortal.Menu.ObtenerTodos;
using DocSigner.Features.Firmas.UsuarioPortal.Usuario.CambiarEstadoUsuarioPortal;
using DocSigner.Features.Firmas.UsuarioPortal.Usuario.ModificarUsuarioPortal;
using DocSigner.Features.Firmas.UsuarioPortal.Usuario.ObtenerTodos;
using DocSigner.Features.Firmas.UsuarioPortal.Usuario.VerificarUsuarioPortal;
using DocSigner.Features.Firmas.UsuarioPortal.UsuarioMenu.AsignarMenuUsuarioPortal;
using DocSigner.Features.Firmas.UsuarioPortal.UsuarioMenu.DesasignarMenuUsuarioPortal;
using DocSigner.Features.Firmas.UsuarioPortal.UsuarioMenu.ObtenerPorUsuarioPortal;
using Microsoft.Extensions.Options;

namespace DocSigner.Features.Firmas;

/// <summary>
/// Registro de dependencias y de rutas del módulo Firmas (<c>/api/docsigner/...</c>).
/// </summary>
public static class FirmasModule
{
    /// <summary>Registra las opciones, los clientes de integración y los servicios del módulo Firmas.</summary>
    public static IServiceCollection AddFirmas(this IServiceCollection services, IConfiguration configuracion)
    {
        services.AddOptions<WebhookConfirmacionFirmaOpciones>()
            .Bind(configuracion.GetSection(WebhookConfirmacionFirmaOpciones.Seccion));

        services.AddOptions<FirmaPublicaOpciones>().Bind(configuracion.GetSection(FirmaPublicaOpciones.Seccion));

        // Firma con el certificado .p12 del firmante.
        services.AddOptions<FirmaP12Opciones>().Bind(configuracion.GetSection(FirmaP12Opciones.Seccion));
        services.AddSingleton<ValidadorCertificadoP12>();
        services.Configure<RateLimiterOptions>(opciones => opciones.AddPolicy(FirmaPublicaPuntoEntrada.LimiteFirmaP12,
            contexto => RateLimitPartition.GetFixedWindowLimiter(
                contexto.Connection.RemoteIpAddress?.ToString() ?? "local",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) })));

        services.AddScoped<ICatalogoCredencialesQueryService, CatalogoCredencialesQueryService>();
        services.AddScoped<DiagnosticoEclisoftManejador>(); // diagnóstico de la configuración de ECLISOFT (solo Development)

        // Conversión HTML a PDF (Gotenberg). El cliente nombrado se configura en AddInfraestructura.
        services.AddScoped<IHtmlToPdfClient, HtmlToPdfClient>();

        // Webhook de confirmación de firma: sin redirecciones, sin proxy y con bloqueo de IPs internas al conectar.
        // El timeout lo controla cada intento.
        services.AddHttpClient(ConexionWebhookSegura.NombreCliente, cliente => cliente.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(proveedor =>
                ConexionWebhookSegura.CrearManejador(proveedor.GetRequiredService<IOptions<WebhookConfirmacionFirmaOpciones>>().Value));
        services.AddScoped<IEnviadorWebhookConfirmacionFirma, EnviadorWebhookConfirmacionFirma>();
        // Al terminar Firmar, llama una sola vez al webhook del registro Guardado (si lo tiene).
        services.AddScoped<IObservadorSolicitudFirmada, ObservadorWebhookConfirmacionFirma>();

        // Clientes de integración externa
        services.AddScoped<IEclisoftClient, EclisoftClient>();                                   // firma síncrona y onboarding
        services.AddScoped<IClienteMicroservicioClient, ClienteMicroservicioClient>();           // microservicio de clientes
        services.AddScoped<IColaPreFirmaClient, ColaPreFirmaClient>();                           // Azure Service Bus
        services.AddScoped<IGestorDocumentalDescargaClient, GestorDocumentalDescargaClient>();   // gestor documental (descarga)
        services.AddScoped<IGestorDocumentalSubidaClient, GestorDocumentalSubidaClient>();       // gestor documental (subida)
        services.AddScoped<IConsultaCrmClient, ConsultaCrmClient>();                             // consulta CRM

        // Correo SMTP (MailKit): sección "Smtp" y, si no está completa, credencial ENVIOCORREOELECTRONICO del catálogo.
        services.AddOptions<CorreoOpciones>().Bind(configuracion.GetSection(CorreoOpciones.Seccion));
        services.AddScoped<IServicioCorreo, ServicioCorreoSmtp>();

        // El manejador de notificaciones se expone también por su contrato.
        services.AddScoped<IEnvioNotificacionSolicitud>(sp => sp.GetRequiredService<EnviarNotificacionSolicitudManejador>());

        return services;
    }

    /// <summary>Mapea los endpoints del módulo Firmas bajo <c>/api/docsigner</c>.</summary>
    public static IEndpointRouteBuilder MapFirmas(this RouteGroupBuilder api)
    {
        var grupoAplicacion = api.MapGroup("/docsigner/aplicacion").WithTags("DocSigner - Aplicacion");
        grupoAplicacion.MapObtenerTodosAplicacionesPuntoEntrada();

        var grupoCertificado = api.MapGroup("/docsigner/certificado").WithTags("DocSigner - Certificado");
        grupoCertificado.MapCrearCertificadoPuntoEntrada();
        grupoCertificado.MapEditarCertificadoPuntoEntrada();
        grupoCertificado.MapEliminarCertificadoPuntoEntrada();
        grupoCertificado.MapObtenerCertificadoPorIdPuntoEntrada();
        grupoCertificado.MapObtenerCertificadoPorAcronimoPuntoEntrada();
        grupoCertificado.MapObtenerTodosCertificadosPuntoEntrada();

        var grupoCatalogoCredencial = api.MapGroup("/docsigner/catalogo-credencial").WithTags("DocSigner - Catalogo de credenciales");
        grupoCatalogoCredencial.MapCrearCatalogoCredencialPuntoEntrada();
        grupoCatalogoCredencial.MapEditarCatalogoCredencialPuntoEntrada();
        grupoCatalogoCredencial.MapEliminarCatalogoCredencialPuntoEntrada();
        grupoCatalogoCredencial.MapObtenerCatalogoCredencialPorIdPuntoEntrada();
        grupoCatalogoCredencial.MapObtenerTodosCatalogoCredencialesPuntoEntrada();

        var grupoCliente = api.MapGroup("/docsigner/cliente").WithTags("DocSigner - Cliente");
        grupoCliente.MapEditarClientePuntoEntrada();
        grupoCliente.MapObtenerClientePorIdentificacionPuntoEntrada();
        grupoCliente.MapObtenerTodosClientesPuntoEntrada();
        grupoCliente.MapSincronizarClienteDesdeMicroservicioPuntoEntrada();

        var grupoEntidad = api.MapGroup("/docsigner/entidad").WithTags("DocSigner - Entidad");
        grupoEntidad.MapObtenerTodosEntidadesPuntoEntrada();

        var grupoEstado = api.MapGroup("/docsigner/estado").WithTags("DocSigner - Estado");
        grupoEstado.MapObtenerTodosEstadosPuntoEntrada();

        var grupoTipo = api.MapGroup("/docsigner/tipo").WithTags("DocSigner - Tipo");
        grupoTipo.MapObtenerTodosTiposPuntoEntrada();

        var grupoMenu = api.MapGroup("/docsigner/menu").WithTags("DocSigner - Menu");
        grupoMenu.MapObtenerTodosMenusPuntoEntrada();

        var grupoUsuarioPortal = api.MapGroup("/docsigner/usuario-portal").WithTags("DocSigner - Usuario portal");
        grupoUsuarioPortal.MapObtenerMenusPorUsuarioPortalPuntoEntrada();
        grupoUsuarioPortal.MapObtenerTodosUsuariosPortalPuntoEntrada();
        grupoUsuarioPortal.MapVerificarUsuarioPortalPuntoEntrada();
        grupoUsuarioPortal.MapModificarUsuarioPortalPuntoEntrada();
        grupoUsuarioPortal.MapCambiarEstadoUsuarioPortalPuntoEntrada();
        grupoUsuarioPortal.MapAsignarMenuUsuarioPortalPuntoEntrada();
        grupoUsuarioPortal.MapDesasignarMenuUsuarioPortalPuntoEntrada();

        var grupoDiagnostico = api.MapGroup("/docsigner/diagnostico").WithTags("DocSigner - Diagnostico (solo Development)");
        grupoDiagnostico.MapDiagnosticoEclisoftPuntoEntrada();
        grupoDiagnostico.MapDiagnosticoCorreoPuntoEntrada();

        var grupoEclisoft = api.MapGroup("/docsigner/eclisoft").WithTags("DocSigner - Eclisoft");
        grupoEclisoft.MapAutenticarEclisoftPuntoEntrada();
        grupoEclisoft.MapCrearSolicitudEclisoftPuntoEntrada();
        grupoEclisoft.MapSubirDocumentoEclisoftPuntoEntrada();
        grupoEclisoft.MapSubirImagenEclisoftPuntoEntrada();
        grupoEclisoft.MapGenerarOtpEclisoftPuntoEntrada();
        grupoEclisoft.MapFirmarEclisoftPuntoEntrada();
        grupoEclisoft.MapConsultarDocumentoFirmadoEclisoftPuntoEntrada();

        var grupoSolicitud = api.MapGroup("/docsigner/solicitud").WithTags("DocSigner - Solicitud");
        grupoSolicitud.MapCrearSolicitudPuntoEntrada();
        grupoSolicitud.MapCrearSolicitudAcreditadaPuntoEntrada();
        grupoSolicitud.MapCrearSolicitudMaestraPuntoEntrada();
        grupoSolicitud.MapCrearSolicitudMasivaPuntoEntrada();
        grupoSolicitud.MapCrearSolicitudesMasivasPuntoEntrada();
        grupoSolicitud.MapBuscarSolicitudesPuntoEntrada();
        grupoSolicitud.MapObtenerSolicitudPorGuidPuntoEntrada();
        grupoSolicitud.MapBuscarSolicitudUnicaSinDocumentoPuntoEntrada();
        grupoSolicitud.MapBuscarSolicitudUnicaPuntoEntrada();
        grupoSolicitud.MapBuscarUltimoEstadoSolicitudPuntoEntrada();
        grupoSolicitud.MapBuscarUltimoEstadoGuidSolicitudPuntoEntrada();
        grupoSolicitud.MapAnularSolicitudPuntoEntrada();
        grupoSolicitud.MapAnularSolicitudGuidPuntoEntrada();
        grupoSolicitud.MapRechazarSolicitudPuntoEntrada();
        grupoSolicitud.MapFallarSolicitudPuntoEntrada();
        grupoSolicitud.MapFirmarSolicitudPuntoEntrada();
        grupoSolicitud.MapReenviarSolicitudPuntoEntrada();
        grupoSolicitud.MapPreFirmarPuntoEntrada();
        grupoSolicitud.MapPreFirmarMasivosPuntoEntrada();
        grupoSolicitud.MapEjecutarReprocesosPuntoEntrada();

        var grupoSolicitudDetalle = api.MapGroup("/docsigner/solicitud-detalle").WithTags("DocSigner - Solicitud detalle");
        grupoSolicitudDetalle.MapObtenerSolicitudDetallePorGuidPuntoEntrada();
        grupoSolicitudDetalle.MapBuscarSolicitudDetallePuntoEntrada();
        grupoSolicitudDetalle.MapReenviarSolicitudDetallePuntoEntrada();
        grupoSolicitudDetalle.MapFirmarSolicitudDetallePuntoEntrada();
        grupoSolicitudDetalle.MapEnviarSolicitudDetallePuntoEntrada();

        var grupoFirmaTurnos = api.MapGroup("/docsigner/firma-turnos").WithTags("DocSigner - Firma por turnos");
        grupoFirmaTurnos.MapFirmaTurnosPuntoEntrada();

        var grupoFirmaPublica = api.MapGroup("/docsigner/firma-publica").WithTags("DocSigner - Firma publica");
        grupoFirmaPublica.MapFirmaPublicaPuntoEntrada();

        var grupoDocumento = api.MapGroup("/docsigner/documento").WithTags("DocSigner - Documento");
        grupoDocumento.MapObtenerDocumentosPorSolicitudPuntoEntrada();
        grupoDocumento.MapDescargarDocumentoPuntoEntrada();

        return api;
    }
}
