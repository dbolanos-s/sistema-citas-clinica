using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SistemaCitas.Api.Datos;
using Testcontainers.MsSql;

namespace SistemaCitas.Tests.Integracion;

/// <summary>
/// La API completa en memoria (rutas, JWT, permisos, servicios y EF Core), conectada a la base
/// que se le indique. Se parece al APIClient de Django REST Framework.
///
/// El entorno se llama "Pruebas" y no "Development" a propósito: así no lee tus user-secrets.
/// Si faltara la cadena de conexión, la API fallaría en lugar de usar tu base de desarrollo.
/// </summary>
public class ApiDePrueba(string conexion, string entorno = "Pruebas", params (string Clave, string Valor)[] ajustes)
    : WebApplicationFactory<Program>
{
    public const string ClaveJwt = "clave-solo-para-pruebas-de-integracion-0123456789";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(entorno);
        // Se agrega al final, así que gana a cualquier otra fuente de configuración.
        builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:SistemaCitas"] = conexion,
            ["Jwt:Clave"] = ClaveJwt,
            ["Logging:LogLevel:Default"] = "Critical"
        }).AddInMemoryCollection(ajustes.Select(a => KeyValuePair.Create(a.Clave, (string?)a.Valor))));
    }

    public async Task<T> ConBaseAsync<T>(Func<ClinicaDbContext, Task<T>> accion)
    {
        await using var alcance = Services.CreateAsyncScope();
        return await accion(alcance.ServiceProvider.GetRequiredService<ClinicaDbContext>());
    }
}

/// <summary>
/// Un SQL Server desechable en Docker, compartido por todas las pruebas. Testcontainers elige un puerto
/// libre, crea la contraseña y borra el contenedor al terminar, incluso si las pruebas se interrumpen.
/// Cada prueba crea sus propios médicos y pacientes, así que no hace falta limpiar entre una y otra.
/// </summary>
public class ServidorSql : IAsyncLifetime
{
    // La misma imagen que docker-compose.yml. Usarla supone aceptar la licencia de SQL Server Developer.
    private readonly MsSqlContainer _contenedor = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public ApiDePrueba Api { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _contenedor.StartAsync();
        Api = new ApiDePrueba(ConexionA("Integracion"));
        await Api.ConBaseAsync(async db => { await db.Database.MigrateAsync(); return 0; });
    }

    /// <summary>Cadena de conexión a otra base del mismo contenedor.</summary>
    public string ConexionA(string baseDeDatos) =>
        new SqlConnectionStringBuilder(_contenedor.GetConnectionString()) { InitialCatalog = baseDeDatos }.ConnectionString;

    public async Task DisposeAsync()
    {
        await Api.DisposeAsync();
        await _contenedor.DisposeAsync();
    }
}

/// <summary>Las clases con [Collection(Nombre)] comparten el contenedor, como un fixture de sesión en pytest.</summary>
[CollectionDefinition(Nombre)]
public class ColeccionSql : ICollectionFixture<ServidorSql>
{
    public const string Nombre = "SQL Server";
}
