using Microsoft.EntityFrameworkCore;

namespace DocSigner.Infrastructure.Persistence;

/// <summary>
/// Implementación de <see cref="IFabricaContextoBaseDatos"/> que construye cada contexto con la cadena de
/// conexión <c>ConnectionStrings:WebApiDatabase</c> (SQL Server).
/// </summary>
public class FabricaContextoBaseDatos(IConfiguration configuracion) : IFabricaContextoBaseDatos
{
    /// <summary>Nombre de la cadena de conexión principal en <c>ConnectionStrings</c>.</summary>
    public const string NombreCadenaConexion = "WebApiDatabase";

    /// <summary>Opciones de SQL Server comunes: la tabla de historial de migraciones vive en el mismo esquema que el resto (<c>DocSigner</c>), no en <c>dbo</c>.</summary>
    public static void ConfigurarSqlServer(Microsoft.EntityFrameworkCore.Infrastructure.SqlServerDbContextOptionsBuilder opciones) =>
        opciones.MigrationsHistoryTable("__EFMigrationsHistory", "DocSigner");

    private string ObtenerCadenaConexion() =>
        configuracion.GetConnectionString(NombreCadenaConexion)
        ?? throw new InvalidOperationException(
            $"No se ha configurado 'ConnectionStrings:{NombreCadenaConexion}'. Defínala en user-secrets o con la variable de entorno 'ConnectionStrings__{NombreCadenaConexion}'.");

    /// <inheritdoc/>
    public Task<BddDocSignerContext> CrearDbContextDocSignerAsync()
    {
        var opciones = new DbContextOptionsBuilder<BddDocSignerContext>()
            .UseSqlServer(ObtenerCadenaConexion(), ConfigurarSqlServer)
            .Options;

        return Task.FromResult(new BddDocSignerContext(opciones));
    }
}
