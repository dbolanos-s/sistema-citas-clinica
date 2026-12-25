using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Infraestructura;

namespace SistemaCitas.Api.Datos;

/// <summary>
/// Tareas que se ejecutan con la misma imagen y terminan, en lugar de quedarse atendiendo solicitudes.
/// Son como los comandos de manage.py:
///   migrar            aplica las migraciones, crea el usuario limitado de la API y carga los datos ficticios si no hay
///   migrar NOMBRE     lleva la base a esa migración; si es anterior, deshace las posteriores
///   restablecer       borra todo y vuelve a cargar los datos ficticios (solo con Demo:Activa)
///
/// La API no migra al arrancar: necesitaría permiso para cambiar tablas todo el tiempo, y si hubiera
/// varias copias lo intentarían a la vez.
/// </summary>
public static class Comandos
{
    public static bool EsComando(string[] args) => args.FirstOrDefault() is "migrar" or "restablecer";

    public static async Task EjecutarAsync(IServiceProvider servicios, string[] args)
    {
        await using var alcance = servicios.CreateAsyncScope();
        var s = alcance.ServiceProvider;
        if (args[0] == "migrar") await MigrarAsync(s, args.ElementAtOrDefault(1));
        else await RestablecerAsync(s);
    }

    private static async Task MigrarAsync(IServiceProvider s, string? destino)
    {
        var db = s.GetRequiredService<ClinicaDbContext>();
        var log = s.GetRequiredService<ILogger<ClinicaDbContext>>();
        if (destino is not null)
        {
            // "0" desharía hasta la primera migración: borraría todas las tablas.
            if (!db.Database.GetMigrations().Contains(destino))
            {
                throw new ArgumentException($"No existe la migración \"{destino}\". Hay: {string.Join(", ", db.Database.GetMigrations())}");
            }
            await db.GetService<IMigrator>().MigrateAsync(destino);
            log.LogInformation("Base en la migración {Migracion}", destino);
            return;
        }

        var pendientes = (await db.Database.GetPendingMigrationsAsync()).ToList();
        await db.Database.MigrateAsync();
        log.LogInformation("Migraciones aplicadas: {Cantidad} {Migraciones}", pendientes.Count, string.Join(", ", pendientes));

        await CrearUsuarioDeLaApiAsync(db, s.GetRequiredService<IConfiguration>().GetSection("UsuarioApi"));
        await CargarDemoAsync(s);
    }

    /// <summary>Carga los datos ficticios si la base está vacía y hay una contraseña de demostración.</summary>
    public static async Task CargarDemoAsync(IServiceProvider s)
    {
        if (s.GetRequiredService<IConfiguration>()["Seed:ContrasenaDemo"] is { Length: > 0 } contrasena)
        {
            await DatosDemo.CargarAsync(
                s.GetRequiredService<ClinicaDbContext>(),
                s.GetRequiredService<IPasswordHasher<Usuario>>(),
                contrasena,
                s.GetRequiredService<IOptions<OpcionesClinica>>().Value.ObtenerZona(),
                DateTimeOffset.UtcNow);
        }
    }

    private static async Task RestablecerAsync(IServiceProvider s)
    {
        if (!s.GetRequiredService<IOptions<OpcionesDemo>>().Value.Activa)
        {
            throw new InvalidOperationException("\"restablecer\" borra todos los datos. Solo funciona con Demo:Activa=true.");
        }
        if (string.IsNullOrEmpty(s.GetRequiredService<IConfiguration>()["Seed:ContrasenaDemo"]))
        {
            throw new InvalidOperationException("Falta Seed:ContrasenaDemo: la demo quedaría vacía y sin usuarios.");
        }

        // Una transacción: si la carga falla, nada se borra. Los hijos se borran antes que los padres.
        var db = s.GetRequiredService<ClinicaDbContext>();
        await using var transaccion = await db.Database.BeginTransactionAsync();
        await db.EntradasHistorial.ExecuteDeleteAsync();
        await db.Citas.ExecuteDeleteAsync();
        await db.HorariosAtencion.ExecuteDeleteAsync();
        await db.Medicos.ExecuteDeleteAsync();
        await db.Pacientes.ExecuteDeleteAsync();
        await db.Usuarios.ExecuteDeleteAsync();
        await CargarDemoAsync(s);
        await transaccion.CommitAsync();
        s.GetRequiredService<ILogger<ClinicaDbContext>>().LogInformation("Datos de la demo restablecidos");
    }

    /// <summary>
    /// Crea el usuario con el que se conecta la API: lee y escribe datos, pero no puede cambiar tablas.
    /// En Docker usa contraseña. En Azure usa la identidad administrada de la aplicación, sin contraseña.
    /// </summary>
    private static async Task CrearUsuarioDeLaApiAsync(ClinicaDbContext db, IConfigurationSection opciones)
    {
        if (opciones["Nombre"] is not { Length: > 0 } nombre) return;

        // SQL Server no admite parámetros en CREATE USER. QUOTENAME escapa los valores para evitar inyección.
        if (Guid.TryParse(opciones["ClientId"], out var clientId))
        {
            var sid = clientId.ToByteArray(); // Para Azure SQL, una identidad ES su ClientId en binario.
            await db.Database.ExecuteSqlAsync($"""
                DECLARE @nombre sysname = {nombre}, @sid varbinary(16) = {sid}, @sql nvarchar(max);
                IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @nombre AND sid <> @sid)
                BEGIN SET @sql = N'DROP USER ' + QUOTENAME(@nombre); EXEC (@sql); END
                IF DATABASE_PRINCIPAL_ID(@nombre) IS NULL
                BEGIN SET @sql = N'CREATE USER ' + QUOTENAME(@nombre) + N' WITH SID = ' + CONVERT(nvarchar(50), @sid, 1) + N', TYPE = E'; EXEC (@sql); END
                """);
        }
        else
        {
            var contrasena = opciones["Contrasena"] ?? throw new InvalidOperationException("Falta UsuarioApi:Contrasena o UsuarioApi:ClientId.");
            await db.Database.ExecuteSqlAsync($"""
                DECLARE @nombre sysname = {nombre}, @clave nvarchar(128) = {contrasena}, @sql nvarchar(max);
                SET @sql = IIF(SUSER_ID(@nombre) IS NULL, N'CREATE', N'ALTER') + N' LOGIN ' + QUOTENAME(@nombre) + N' WITH PASSWORD = ' + QUOTENAME(@clave, '''');
                EXEC (@sql);
                IF DATABASE_PRINCIPAL_ID(@nombre) IS NULL
                BEGIN SET @sql = N'CREATE USER ' + QUOTENAME(@nombre) + N' FOR LOGIN ' + QUOTENAME(@nombre); EXEC (@sql); END
                """);
        }

        await db.Database.ExecuteSqlAsync($"""
            DECLARE @nombre sysname = {nombre}, @sql nvarchar(max);
            SET @sql = N'ALTER ROLE db_datareader ADD MEMBER ' + QUOTENAME(@nombre) + N'; ALTER ROLE db_datawriter ADD MEMBER ' + QUOTENAME(@nombre);
            EXEC (@sql);
            """);
    }
}
