using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DocSigner.Infrastructure.Persistence;

/// <summary>
/// Fábrica de tiempo de diseño usada por las herramientas de EF Core (<c>dotnet ef migrations add</c>,
/// <c>dotnet ef database update</c>). Resuelve la cadena de conexión <c>ConnectionStrings:WebApiDatabase</c> desde
/// appsettings, user-secrets o variables de entorno, o bien de la variable <c>DOCSIGNER_DESIGN_CONNECTION</c>.
/// Para generar migraciones no hace falta que la base exista: sólo se usa el modelo.
/// </summary>
public class BddDocSignerContextFactory : IDesignTimeDbContextFactory<BddDocSignerContext>
{
    private const string CadenaDisenoPorDefecto =
        "Server=(localdb)\\MSSQLLocalDB;Database=DocSignerDiseno;Trusted_Connection=True;TrustServerCertificate=True";

    public BddDocSignerContext CreateDbContext(string[] args)
    {
        var ambiente = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development";

        var configuracion = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile($"appsettings.{ambiente}.json", optional: true)
            .AddUserSecrets<BddDocSignerContextFactory>(optional: true)
            .AddEnvironmentVariables()
            .Build();

        var cadena = Environment.GetEnvironmentVariable("DOCSIGNER_DESIGN_CONNECTION")
            ?? configuracion.GetConnectionString(FabricaContextoBaseDatos.NombreCadenaConexion);

        if (string.IsNullOrWhiteSpace(cadena) || cadena.Contains("CAMBIAR", StringComparison.OrdinalIgnoreCase))
            cadena = CadenaDisenoPorDefecto;

        var opciones = new DbContextOptionsBuilder<BddDocSignerContext>()
            .UseSqlServer(cadena, FabricaContextoBaseDatos.ConfigurarSqlServer)
            .Options;

        return new BddDocSignerContext(opciones);
    }
}
