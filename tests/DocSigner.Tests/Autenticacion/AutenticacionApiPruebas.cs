using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DocSigner.Features.Autenticacion;
using DocSigner.Features.Gestion.Dominio;
using DocSigner.Tests.Infra;

namespace DocSigner.Tests.Autenticacion;

/// <summary>Inicio de sesión y protección de la API con el token JWT real.</summary>
public sealed class AutenticacionApiPruebas : IDisposable
{
    private const string Contrasena = "Clave-Segura-1";
    private const string Login = "/api/docsigner/auth/login";

    private readonly DocSignerApiFactory fabrica = new() { AutenticacionReal = true };
    private readonly HttpClient cliente;

    public AutenticacionApiPruebas() => cliente = fabrica.CreateClient();

    public void Dispose() => fabrica.Dispose();

    private async Task<UsuarioEntidad> CrearUsuarioAsync(string email, int permisoId = 2, bool activo = true, string? contrasena = Contrasena)
    {
        await using var db = await fabrica.Fabrica.CrearDbContextDocSignerAsync();
        if (!db.PermisosVisualizacion.Any())
            db.PermisosVisualizacion.AddRange(
                new PermisoVisualizacion { Id = 1, Descripcion = PermisoVisualizacion.DescripcionUsuario },
                new PermisoVisualizacion { Id = 2, Descripcion = PermisoVisualizacion.DescripcionAdministrador });
        var usuario = new UsuarioEntidad { Nombres = "Ana", Apellidos = "Paz", Email = email, PermisoVisualizacionId = permisoId, EstaActivo = activo };
        if (contrasena is not null) Contrasenas.Asignar(usuario, contrasena);
        db.UsuariosEntidad.Add(usuario);
        await db.SaveChangesAsync();
        return usuario;
    }

    private Task<HttpResponseMessage> EntrarAsync(string email, string contrasena) =>
        cliente.PostAsJsonAsync(Login, new { email, contrasena });

    private async Task AutorizarAsync(string email)
    {
        var cuerpo = await (await EntrarAsync(email, Contrasena)).Content.ReadFromJsonAsync<JsonElement>();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cuerpo.GetProperty("token").GetString());
    }

    [Fact]
    public async Task CredencialesCorrectas_DevuelvenTokenQueAbreLaApi()
    {
        await CrearUsuarioAsync("admin@test.example");

        var respuesta = await EntrarAsync(" ADMIN@test.example ".Trim(), Contrasena);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var cuerpo = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Administrador", cuerpo.GetProperty("usuario").GetProperty("rol").GetString());
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cuerpo.GetProperty("token").GetString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/docsigner/auth/perfil")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/Gestion/Estado/Buscar")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/docsigner/catalogo-credencial")).StatusCode);
    }

    [Theory]
    [InlineData("", Contrasena)]
    [InlineData("admin@test.example", "")]
    public async Task DatosIncompletos_400(string email, string contrasena) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await EntrarAsync(email, contrasena)).StatusCode);

    [Fact]
    public async Task CredencialesInvalidas_401ConElMismoMensaje()
    {
        await CrearUsuarioAsync("admin@test.example");
        await CrearUsuarioAsync("inactivo@test.example", activo: false);
        await CrearUsuarioAsync("sinclave@test.example", contrasena: null);

        var mensajes = new HashSet<string>();
        foreach (var (email, contrasena) in new[]
                 {
                     ("admin@test.example", "otra"), ("nadie@test.example", Contrasena),
                     ("inactivo@test.example", Contrasena), ("sinclave@test.example", Contrasena)
                 })
        {
            var respuesta = await EntrarAsync(email, contrasena);
            Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
            mensajes.Add(await respuesta.Content.ReadAsStringAsync());
        }

        Assert.Single(mensajes);
    }

    [Fact]
    public async Task SinLaArroba_EntraSoloSiElNombreNoEsAmbiguo()
    {
        await CrearUsuarioAsync("admin@test.example");
        Assert.Equal(HttpStatusCode.OK, (await EntrarAsync("admin", Contrasena)).StatusCode);

        await CrearUsuarioAsync("admin@otro.example");
        Assert.Equal(HttpStatusCode.Unauthorized, (await EntrarAsync("admin", Contrasena)).StatusCode);
    }

    [Fact]
    public async Task CincoFallos_BloqueanLaCuentaAunqueLuegoLaClaveSeaCorrecta()
    {
        await CrearUsuarioAsync("admin@test.example");
        for (var i = 0; i < 5; i++)
            await EntrarAsync("admin@test.example", "incorrecta");

        Assert.Equal(HttpStatusCode.Unauthorized, (await EntrarAsync("admin@test.example", Contrasena)).StatusCode);
    }

    [Theory]
    [InlineData("/Gestion/Estado/Buscar")]
    [InlineData("/Gestion/UsuarioEntidad/GetById?id=1")]
    [InlineData("/api/docsigner/catalogo-credencial")]
    [InlineData("/api/docsigner/auth/perfil")]
    public async Task SinToken_401(string url) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync(url)).StatusCode);

    [Fact]
    public async Task Visualizador_NoAccedeALoAdministrativoNiAPermisosAjenos()
    {
        await CrearUsuarioAsync("visor@test.example", permisoId: 1);
        await AutorizarAsync("visor@test.example");

        foreach (var url in new[]
                 {
                     "/Gestion/UsuarioEntidad/GetById?id=1", "/Gestion/Grupo/GetById?id=1",
                     "/api/docsigner/catalogo-credencial", "/Gestion/UsuarioEntidad/ObtenerPermisosByEmail?email=admin@test.example"
                 })
            Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync(url)).StatusCode);

        Assert.Equal(HttpStatusCode.OK,
            (await cliente.GetAsync("/Gestion/UsuarioEntidad/ObtenerPermisosByEmail?email=visor@test.example")).StatusCode);
    }

    [Theory]
    [InlineData(1, "Consulta de Solicitudes")]
    [InlineData(2, "Consulta de Solicitudes,Nueva solicitud,Administración de usuarios,Entidades")]
    public async Task Menu_DependeDelPerfil(int perfil, string esperado)
    {
        await using (var db = await fabrica.Fabrica.CrearDbContextDocSignerAsync())
            await db.Database.EnsureCreatedAsync(); // siembra perfiles y menús
        await CrearUsuarioAsync("alguien@test.example", permisoId: perfil);
        await AutorizarAsync("alguien@test.example");

        var menu = await cliente.GetFromJsonAsync<JsonElement>("/api/docsigner/auth/menu");

        Assert.Equal(esperado, string.Join(",", menu.EnumerateArray().Select(m => m.GetProperty("descripcion").GetString())));
    }

    [Fact]
    public async Task CambiarLaContrasena_InvalidaLaSesionAbierta()
    {
        var usuario = await CrearUsuarioAsync("admin@test.example");
        await AutorizarAsync("admin@test.example");

        var cambio = await cliente.PutAsJsonAsync("/Gestion/UsuarioEntidad/Actualizar", new { id = usuario.Id, contrasena = "Nueva-Clave-2" });

        Assert.Equal(HttpStatusCode.OK, cambio.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/docsigner/auth/perfil")).StatusCode);
    }

    [Fact]
    public async Task NoSePuedeEliminarLaPropiaCuentaNiCrearUsuariosConClaveDebil()
    {
        var usuario = await CrearUsuarioAsync("admin@test.example");
        await AutorizarAsync("admin@test.example");

        Assert.Equal(HttpStatusCode.BadRequest, (await cliente.DeleteAsync($"/Gestion/UsuarioEntidad/Eliminar?id={usuario.Id}")).StatusCode);
        var alta = await cliente.PostAsJsonAsync("/Gestion/UsuarioEntidad/Crear",
            new { nombres = "Luis", apellidos = "Mora", email = "luis@test.example", contrasena = "debil", permisoVisualizacionId = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, alta.StatusCode);
    }
}
