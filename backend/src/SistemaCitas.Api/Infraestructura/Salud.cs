using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SistemaCitas.Api.Datos;

namespace SistemaCitas.Api.Infraestructura;

/// <summary>
/// Dos preguntas distintas:
///   /salud/viva  ¿el proceso responde? No consulta la base. Si falla, conviene reiniciar el contenedor.
///   /salud/lista ¿puede atender? Consulta la base y sus migraciones. Reiniciar no arregla una base caída.
/// Las dos dicen qué versión está en marcha, para comprobar un despliegue o una vuelta atrás.
/// </summary>
public static class Salud
{
    private const string EtiquetaLista = "lista";

    /// <summary>El commit con el que se construyó la imagen. Lo escribe el Dockerfile.</summary>
    public static readonly string Version = Environment.GetEnvironmentVariable("APP_VERSION") is { Length: > 0 } v ? v : "local";

    public static void AgregarSalud(this IServiceCollection servicios) =>
        servicios.AddHealthChecks().AddCheck<BaseDeDatosLista>("base", tags: [EtiquetaLista]);

    public static void MapearSalud(this IEndpointRouteBuilder rutas)
    {
        rutas.MapHealthChecks("/salud/viva", Opciones(_ => false)).AllowAnonymous();
        rutas.MapHealthChecks("/salud/lista", Opciones(c => c.Tags.Contains(EtiquetaLista))).AllowAnonymous();
    }

    // Es una ruta pública: solo dice si funciona. El motivo de un fallo va al log.
    private static HealthCheckOptions Opciones(Func<HealthCheckRegistration, bool> cuales) => new()
    {
        Predicate = cuales,
        ResponseWriter = (http, informe) => http.Response.WriteAsJsonAsync(
            new { estado = informe.Status == HealthStatus.Healthy ? "bien" : "mal", version = Version })
    };
}

/// <summary>La base responde y tiene todas las migraciones que esta versión necesita.</summary>
public class BaseDeDatosLista(ClinicaDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext contexto, CancellationToken ct = default)
    {
        // Al volver a una versión anterior la base puede tener migraciones de más: no cuentan como pendientes.
        var pendientes = (await db.Database.GetPendingMigrationsAsync(ct)).Count();
        return pendientes == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy($"Faltan {pendientes} migraciones. Ejecuta el comando \"migrar\".");
    }
}
