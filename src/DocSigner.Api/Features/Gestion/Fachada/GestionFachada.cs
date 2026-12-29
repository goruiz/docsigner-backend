using System.Security.Claims;
using DocSigner.Core.Excepciones;
using DocSigner.Core.Utilitarios;
using DocSigner.Features.Autenticacion;
using DocSigner.Features.Firmas.Entidad.ObtenerTodosEntidades;
using DocSigner.Features.Firmas.Estado.ObtenerTodosEstados;
using DocSigner.Features.Gestion.Entidades.Administracion;
using DocSigner.Features.Gestion.Entidades.BuscarEntidadesNoAsignadasPorGrupo;
using DocSigner.Features.Gestion.Entidades.BuscarEntidadesPorGrupo;
using DocSigner.Features.Gestion.Grupos.ActualizarGrupo;
using DocSigner.Features.Gestion.Solicitudes;
using DocSigner.Features.Gestion.Grupos.AgregarEntidadAGrupo;
using DocSigner.Features.Gestion.Grupos.AgregarUsuarioAGrupo;
using DocSigner.Features.Gestion.Grupos.BuscarGrupos;
using DocSigner.Features.Gestion.Grupos.CrearGrupo;
using DocSigner.Features.Gestion.Grupos.EliminarGrupo;
using DocSigner.Features.Gestion.Grupos.ObtenerGrupoPorId;
using DocSigner.Features.Gestion.Grupos.QuitarEntidadDeGrupo;
using DocSigner.Features.Gestion.Grupos.QuitarUsuarioDeGrupo;
using DocSigner.Features.Gestion.Solicitudes.BuscarSolicitudBasica;
using DocSigner.Features.Gestion.Solicitudes.ConsultarSolicitudes;
using DocSigner.Features.Gestion.Solicitudes.DescargarDocumentosSolicitud;
using DocSigner.Features.Gestion.UsuariosEntidad.ActualizarUsuarioEntidad;
using DocSigner.Features.Gestion.UsuariosEntidad.BuscarUsuariosEntidad;
using DocSigner.Features.Gestion.UsuariosEntidad.BuscarUsuariosNoAsignadosPorGrupo;
using DocSigner.Features.Gestion.UsuariosEntidad.BuscarUsuariosPorGrupo;
using DocSigner.Features.Gestion.UsuariosEntidad.CrearUsuarioEntidad;
using DocSigner.Features.Gestion.UsuariosEntidad.EliminarUsuarioEntidad;
using DocSigner.Features.Gestion.UsuariosEntidad.FirmasUsuario;
using DocSigner.Features.Gestion.UsuariosEntidad.ObtenerPermisosPorEmail;
using DocSigner.Features.Gestion.UsuariosEntidad.ObtenerPermisosVisualizacion;
using DocSigner.Features.Gestion.UsuariosEntidad.ObtenerUsuarioEntidadPorId;
using Microsoft.AspNetCore.Mvc;

namespace DocSigner.Features.Gestion.Fachada;

/// <summary>
/// Fachada de compatibilidad <c>/Gestion/*</c> (sin <c>/api</c>): cumple el contrato del frontend (rutas, verbos, envoltura
/// <c>{ datos, codigo, mensaje }</c>, typos incluidos) y delega cada operación en un manejador de Firmas o de Gestión.
/// Los endpoints solo enlazan la petición, invocan el manejador y mapean la respuesta (ver <see cref="Mapeadores"/>).
/// Los errores de validación/negocio los traduce el middleware global a <c>{ mensaje }</c> con 400/404.
/// </summary>
public static class GestionFachada
{
    /// <summary>Prefijo de la fachada, relativo a la raíz del sitio.</summary>
    public const string Prefijo = "/Gestion";

    /// <summary>Mapea los 25 endpoints del contrato bajo <see cref="Prefijo"/>.</summary>
    public static IEndpointRouteBuilder MapGestionFachada(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Prefijo).RequireAuthorization();

        MapSolicitudes(g.MapGroup("").WithTags("Gestion - Solicitudes"));
        MapUsuarios(g.MapGroup("/UsuarioEntidad").WithTags("Gestion - UsuarioEntidad"));
        MapGrupos(g.MapGroup("/Grupo").WithTags("Gestion - Grupo").RequireAuthorization(Sesion.PoliticaAdministrador));
        MapEntidades(g.MapGroup("/Entidad").WithTags("Gestion - Entidad"));
        return app;
    }

    private static void MapSolicitudes(RouteGroupBuilder g)
    {
        g.MapPost("/Solicitud/GetByFilters", async ([FromBody] SolicitudFiltrosContrato filtros, ClaimsPrincipal sesion, ConsultarSolicitudesManejador manejador, CancellationToken ct) =>
            {
                var consulta = (filtros ?? new()).Aplicar();
                // La visibilidad sale de la sesión, nunca de lo que envíe el navegador.
                consulta.UsuarioId = sesion.ObtenerUsuarioEntidadId();
                return RespuestasGestion.Ok((await manejador.EjecutarAsync(consulta, ct)).APagina(s => s.AItem()));
            })
            .WithName("Gestion_Solicitud_GetByFilters").WithSummary("Consulta paginada de solicitudes (solo las que creó el usuario de la sesión).");

        g.MapGet("/Solicitud/Buscar/Unico/Guid", async (string guid, ClaimsPrincipal sesion, AccesoSolicitudManejador acceso, BuscarSolicitudBasicaManejador manejador, CancellationToken ct) =>
            {
                if (!await acceso.PuedeVerAsync(sesion, guid, ct))
                    return RespuestasGestion.SinDatos(404, "Solicitud no encontrada");

                var datos = await manejador.EjecutarAsync(guid, ct);
                return datos is null
                    ? RespuestasGestion.SinDatos(404, "Solicitud no encontrada")
                    : RespuestasGestion.Ok(datos.ABasica());
            })
            .WithName("Gestion_Solicitud_BuscarUnicoGuid").WithSummary("Detalle básico de una solicitud.");

        // El usuario sale de la sesión: nadie puede pedir las firmas de otro por aquí.
        g.MapGet("/Solicitud/MisFirmas", async (ClaimsPrincipal sesion, FirmasUsuarioManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok(await manejador.ObtenerAsync(sesion.ObtenerUsuarioEntidadId(), ct)))
            .WithName("Gestion_Solicitud_MisFirmas").WithSummary("Solicitudes y firmas del usuario de la sesión.");

        g.MapGet("/Solicitud/MisFirmasDocumento", async (Guid documentoId, ClaimsPrincipal sesion, FirmasUsuarioManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Arreglo(await manejador.DocumentosAsync(sesion.ObtenerUsuarioEntidadId(), documentoId, ct)))
            .WithName("Gestion_Solicitud_MisFirmasDocumento").WithSummary("PDFs (base64) de una firma del usuario de la sesión, sin envoltura.");

        g.MapGet("/Estado/Buscar", async (ObtenerTodosEstadosManejador manejador) =>
            RespuestasGestion.Ok((await manejador.EjecutarAsync()).ACatalogo()))
            .WithName("Gestion_Estado_Buscar").WithSummary("Catálogo de estados.");

        g.MapGet("/Documento/Descargar", async (string guid, ClaimsPrincipal sesion, AccesoSolicitudManejador acceso, DescargarDocumentosSolicitudManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Arreglo(await acceso.PuedeVerAsync(sesion, guid, ct) ? await manejador.EjecutarAsync(guid) : []))
            .WithName("Gestion_Documento_Descargar").WithSummary("PDFs (base64) de una solicitud, sin envoltura.");
    }

    private static void MapUsuarios(RouteGroupBuilder usuarios)
    {
        usuarios.MapGet("/ObtenerPermisosByEmail", async (string email, ClaimsPrincipal sesion, ObtenerPermisosPorEmailManejador manejador, CancellationToken ct) =>
            {
                if (!sesion.EsAdministrador()
                    && !string.Equals(email?.Trim(), sesion.ObtenerEmailSesion(), StringComparison.OrdinalIgnoreCase))
                    return Results.Json(new { mensaje = "Solo puede consultar sus propios permisos." }, statusCode: StatusCodes.Status403Forbidden);

                var permisos = await manejador.EjecutarAsync(email, ct);
                return permisos is null
                    ? RespuestasGestion.SinDatos(404, "El usuario no tiene permisos asignados.")
                    : RespuestasGestion.Ok(permisos.AContrato());
            })
            .WithName("Gestion_UsuarioEntidad_ObtenerPermisosByEmail").WithSummary("Permiso del usuario actual por correo.");

        // El resto de la gestión de usuarios es exclusiva de administradores.
        var g = usuarios.MapGroup("").RequireAuthorization(Sesion.PoliticaAdministrador);

        g.MapPost("/GetByFilters", async ([FromBody] UsuarioFiltrosContrato filtros, BuscarUsuariosEntidadManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok((await manejador.EjecutarAsync((filtros ?? new()).Aplicar(), ct)).APagina(u => u.AContrato())))
            .WithName("Gestion_UsuarioEntidad_GetByFilters").WithSummary("Listado paginado de usuarios.");

        g.MapGet("/GetById", async (int id, ObtenerUsuarioEntidadPorIdManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok((await manejador.EjecutarAsync(id, ct)).AContrato()))
            .WithName("Gestion_UsuarioEntidad_GetById").WithSummary("Un usuario.");

        g.MapGet("/Firmas", async (int usuarioId, FirmasUsuarioManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok(await manejador.ObtenerAsync(usuarioId, ct)))
            .WithName("Gestion_UsuarioEntidad_Firmas").WithSummary("Solicitudes y firmas de un usuario.");

        g.MapGet("/FirmasDocumento", async (int usuarioId, Guid documentoId, FirmasUsuarioManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Arreglo(await manejador.DocumentosAsync(usuarioId, documentoId, ct)))
            .WithName("Gestion_UsuarioEntidad_FirmasDocumento").WithSummary("PDFs (base64) de una solicitud de un usuario, sin envoltura.");

        g.MapPost("/Crear", async ([FromBody] UsuarioCrearContrato cuerpo, CrearUsuarioEntidadManejador manejador, CancellationToken ct) =>
            {
                var usuario = await manejador.EjecutarAsync((cuerpo ?? new()).Aplicar(), ct);
                return usuario.CorreoEnviado == false
                    ? RespuestasGestion.Ok<object>(new { correoEnviado = false },
                        "Usuario creado, pero no se pudo enviar el correo con la clave temporal.")
                    : RespuestasGestion.Escritura("Usuario creado. Se envió la clave temporal a su correo.");
            })
            .WithName("Gestion_UsuarioEntidad_Crear").WithSummary("Crea un usuario.");

        g.MapPut("/Actualizar", async ([FromBody] UsuarioActualizarContrato cuerpo, ClaimsPrincipal sesion, ActualizarUsuarioEntidadManejador manejador, CancellationToken ct) =>
            {
                if (cuerpo?.Id == sesion.ObtenerUsuarioEntidadId()
                    && (cuerpo.EstaActivo == false || cuerpo.PermisoVisualizacionId is { } permiso
                        && permiso != ConstantesNegocio.PermisosDeVisualizacion.Administrador))
                    throw new ReglaNegocioException("No puede desactivar ni quitar el rol de administrador a su propia cuenta.");

                await manejador.EjecutarAsync((cuerpo ?? new()).Aplicar(), ct);
                return RespuestasGestion.Escritura("Usuario actualizado correctamente.");
            })
            .WithName("Gestion_UsuarioEntidad_Actualizar").WithSummary("Actualiza parcialmente un usuario.");

        g.MapDelete("/Eliminar", async (int id, ClaimsPrincipal sesion, EliminarUsuarioEntidadManejador manejador, CancellationToken ct) =>
            {
                if (id == sesion.ObtenerUsuarioEntidadId())
                    throw new ReglaNegocioException("No puede eliminar su propia cuenta.");

                await manejador.EjecutarAsync(id, ct);
                return RespuestasGestion.Escritura("Usuario eliminado correctamente.");
            })
            .WithName("Gestion_UsuarioEntidad_Eliminar").WithSummary("Elimina (lógicamente) un usuario.");

        g.MapGet("/PermisosVisualizacion", async (ObtenerPermisosVisualizacionManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok((await manejador.EjecutarAsync(ct)).Select(p => p.AContrato()).ToList()))
            .WithName("Gestion_UsuarioEntidad_PermisosVisualizacion").WithSummary("Catálogo de permisos de visualización.");

        g.MapGet("/BuscarPorGrupo", async (int grupoId, BuscarUsuariosPorGrupoManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok((await manejador.EjecutarAsync(grupoId, ct)).Select(u => u.AContrato()).ToList()))
            .WithName("Gestion_UsuarioEntidad_BuscarPorGrupo").WithSummary("Usuarios asignados a un grupo.");

        g.MapGet("/BuscarNoAsignadosPorGrupo", async (int grupoId, BuscarUsuariosNoAsignadosPorGrupoManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok((await manejador.EjecutarAsync(grupoId, ct)).Select(u => u.AContrato()).ToList()))
            .WithName("Gestion_UsuarioEntidad_BuscarNoAsignadosPorGrupo").WithSummary("Usuarios no asignados a un grupo.");
    }

    private static void MapGrupos(RouteGroupBuilder g)
    {
        g.MapPost("/GetByFilters", async ([FromBody] GrupoFiltrosContrato filtros, BuscarGruposManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok((await manejador.EjecutarAsync((filtros ?? new()).Aplicar(), ct)).APagina(x => x.AContrato())))
            .WithName("Gestion_Grupo_GetByFilters").WithSummary("Listado paginado de grupos.");

        g.MapGet("/GetById", async (int id, ObtenerGrupoPorIdManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok(new GrupoDetalleContrato((await manejador.EjecutarAsync(id, ct)).AContrato())))
            .WithName("Gestion_Grupo_GetById").WithSummary("Un grupo (anidado en datos.grupo).");

        g.MapPost("/Crear", async ([FromBody] GrupoCrearContrato cuerpo, CrearGrupoManejador manejador, CancellationToken ct) =>
            {
                await manejador.EjecutarAsync((cuerpo ?? new()).Aplicar(), ct);
                return RespuestasGestion.Escritura("Grupo creado correctamente.");
            })
            .WithName("Gestion_Grupo_Crear").WithSummary("Crea un grupo activo.");

        g.MapPut("/Actualizar", async ([FromBody] GrupoActualizarContrato cuerpo, ActualizarGrupoManejador manejador, CancellationToken ct) =>
            {
                await manejador.EjecutarAsync((cuerpo ?? new()).Aplicar(), ct);
                return RespuestasGestion.Escritura("Grupo actualizado correctamente.");
            })
            .WithName("Gestion_Grupo_Actualizar").WithSummary("Actualiza un grupo.");

        g.MapDelete("/Eliminar", async (int id, EliminarGrupoManejador manejador, CancellationToken ct) =>
            {
                await manejador.EjecutarAsync(id, ct);
                return RespuestasGestion.Escritura("Grupo eliminado correctamente.");
            })
            .WithName("Gestion_Grupo_Eliminar").WithSummary("Elimina (lógicamente) un grupo.");

        g.MapPost("/AgregarEntidad", async ([FromBody] GrupoEntidadContrato cuerpo, AgregarEntidadAGrupoManejador manejador, CancellationToken ct) =>
            {
                await manejador.EjecutarAsync((cuerpo ?? new()).Aplicar(), ct);
                return RespuestasGestion.Escritura("Entidad asignada al grupo correctamente.");
            })
            .WithName("Gestion_Grupo_AgregarEntidad").WithSummary("Asigna o reactiva una entidad en un grupo.");

        g.MapDelete("/QuitarEntidad", async ([FromBody] GrupoEntidadContrato cuerpo, QuitarEntidadDeGrupoManejador manejador, CancellationToken ct) =>
            {
                await manejador.EjecutarAsync((cuerpo ?? new()).Aplicar(), ct);
                return RespuestasGestion.Escritura("Entidad desactivada del grupo correctamente.");
            })
            .WithName("Gestion_Grupo_QuitarEntidad").WithSummary("Desactiva una entidad de un grupo (cuerpo JSON en DELETE).");

        g.MapPost("/AgregarUsuario", async ([FromBody] GrupoUsuarioContrato cuerpo, AgregarUsuarioAGrupoManejador manejador, CancellationToken ct) =>
            {
                await manejador.EjecutarAsync((cuerpo ?? new()).Aplicar(), ct);
                return RespuestasGestion.Escritura("Usuario asignado al grupo correctamente.");
            })
            .WithName("Gestion_Grupo_AgregarUsuario").WithSummary("Asigna o reactiva un usuario en un grupo.");

        g.MapDelete("/QuitarUsuario", async ([FromBody] GrupoUsuarioContrato cuerpo, QuitarUsuarioDeGrupoManejador manejador, CancellationToken ct) =>
            {
                await manejador.EjecutarAsync((cuerpo ?? new()).Aplicar(), ct);
                return RespuestasGestion.Escritura("Usuario desactivado del grupo correctamente.");
            })
            .WithName("Gestion_Grupo_QuitarUsuario").WithSummary("Desactiva un usuario de un grupo (cuerpo JSON en DELETE).");
    }

    private static void MapEntidades(RouteGroupBuilder g)
    {
        g.MapGet("/Buscar", async (ObtenerTodosEntidadesManejador manejador) =>
            RespuestasGestion.Ok((await manejador.EjecutarAsync()).ACatalogo()))
            .WithName("Gestion_Entidad_Buscar").WithSummary("Catálogo de entidades.");

        var admin = g.MapGroup("").RequireAuthorization(Sesion.PoliticaAdministrador);

        MapAdministracionEntidades(admin);

        admin.MapGet("/BuscarPorGrupo", async (int grupoId, BuscarEntidadesPorGrupoManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok((await manejador.EjecutarAsync(grupoId, ct)).Select(e => e.AContrato()).ToList()))
            .WithName("Gestion_Entidad_BuscarPorGrupo").WithSummary("Entidades asignadas a un grupo.");

        admin.MapGet("/BuscarNoAsignadasPorGrupo", async (int grupoId, BuscarEntidadesNoAsignadasPorGrupoManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok((await manejador.EjecutarAsync(grupoId, ct)).Select(e => e.AContrato()).ToList()))
            .WithName("Gestion_Entidad_BuscarNoAsignadasPorGrupo").WithSummary("Entidades no asignadas a un grupo.");
    }

    private static void MapAdministracionEntidades(RouteGroupBuilder g)
    {
        g.MapPost("/GetByFilters", async ([FromBody] EntidadFiltrosDto filtros, AdministrarEntidadesManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok((await manejador.BuscarAsync(filtros ?? new(), ct)).APagina(e => e)))
            .WithName("Gestion_Entidad_GetByFilters").WithSummary("Listado paginado de entidades.");

        g.MapGet("/GetById", async (Guid id, AdministrarEntidadesManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok(await manejador.ObtenerAsync(id, ct)))
            .WithName("Gestion_Entidad_GetById").WithSummary("Una entidad.");

        g.MapGet("/Aplicaciones", async (AdministrarEntidadesManejador manejador, CancellationToken ct) =>
            RespuestasGestion.Ok(await manejador.AplicacionesAsync(ct)))
            .WithName("Gestion_Entidad_Aplicaciones").WithSummary("Aplicaciones disponibles para una entidad.");

        g.MapPost("/Crear", async ([FromBody] EntidadGuardarDto cuerpo, AdministrarEntidadesManejador manejador, CancellationToken ct) =>
            {
                await manejador.CrearAsync(cuerpo ?? new(), ct);
                return RespuestasGestion.Escritura("Entidad creada correctamente.");
            })
            .WithName("Gestion_Entidad_Crear").WithSummary("Crea una entidad.");

        g.MapPut("/Actualizar", async ([FromBody] EntidadGuardarDto cuerpo, AdministrarEntidadesManejador manejador, CancellationToken ct) =>
            {
                await manejador.ActualizarAsync(cuerpo ?? new(), ct);
                return RespuestasGestion.Escritura("Entidad actualizada correctamente.");
            })
            .WithName("Gestion_Entidad_Actualizar").WithSummary("Actualiza una entidad.");

        g.MapDelete("/Eliminar", async (Guid id, AdministrarEntidadesManejador manejador, CancellationToken ct) =>
            {
                await manejador.EliminarAsync(id, ct);
                return RespuestasGestion.Escritura("Entidad eliminada correctamente.");
            })
            .WithName("Gestion_Entidad_Eliminar").WithSummary("Elimina (lógicamente) una entidad.");
    }
}
