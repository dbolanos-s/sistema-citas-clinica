using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using SistemaCitas.Api.Dominio;

namespace SistemaCitas.Api.Infraestructura;

/// <summary>
/// Único lugar que convierte excepciones en respuestas HTTP con formato ProblemDetails (RFC 9457).
/// Los controladores no necesitan try/catch.
/// </summary>
public class ManejadorExcepciones(IProblemDetailsService problemas, ILogger<ManejadorExcepciones> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        var (estado, titulo) = ex switch
        {
            NoEncontradoException => (StatusCodes.Status404NotFound, "No encontrado"),
            AccesoDenegadoException => (StatusCodes.Status403Forbidden, "Acceso denegado"),
            ConflictoException => (StatusCodes.Status409Conflict, "Conflicto"),
            ReglaNegocioException => (StatusCodes.Status422UnprocessableEntity, "Regla de negocio incumplida"),
            _ => (StatusCodes.Status500InternalServerError, "Error interno")
        };

        var esInterno = estado == StatusCodes.Status500InternalServerError;
        if (esInterno)
        {
            log.LogError(ex, "Error no controlado en {Metodo} {Ruta}", http.Request.Method, http.Request.Path);
        }

        http.Response.StatusCode = estado;
        return await problemas.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = new ProblemDetails
            {
                Status = estado,
                Title = titulo,
                // El detalle de un error interno solo va al log: podría revelar datos del sistema.
                Detail = esInterno ? "Ocurrió un error inesperado. Intenta de nuevo." : ex.Message
            }
        });
    }
}
