using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;

namespace SistemaCitas.Api.Infraestructura;

/// <summary>
/// Escribe una línea por solicitud. Registra la PLANTILLA de la ruta ("api/pacientes/{id:int}/historial"),
/// nunca la dirección completa: "?buscar=" lleva nombres y cédulas. Tampoco cuerpos, tokens ni correos.
/// </summary>
public class RegistroDeSolicitudes(RequestDelegate siguiente, ILogger<RegistroDeSolicitudes> log)
{
    public async Task InvokeAsync(HttpContext http)
    {
        var inicio = Stopwatch.GetTimestamp();
        try
        {
            await siguiente(http);
        }
        finally
        {
            // Las comprobaciones de salud se repiten cada pocos segundos y taparían lo demás.
            if (!http.Request.Path.StartsWithSegments("/salud"))
            {
                // Si hubo una excepción, ASP.NET Core ya quitó la ruta de la solicitud y la guardó aquí.
                var destino = http.GetEndpoint() ?? http.Features.Get<IExceptionHandlerFeature>()?.Endpoint;
                var ruta = (destino as RouteEndpoint)?.RoutePattern.RawText ?? "(sin ruta)";
                log.LogInformation("{Metodo} {Ruta} respondió {Estado} en {Milisegundos} ms. Usuario {UsuarioId}",
                    http.Request.Method, ruta, http.Response.StatusCode,
                    (int)Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,
                    http.User.FindFirst(ClaimsJwt.Id)?.Value ?? "anónimo");
            }
        }
    }
}
