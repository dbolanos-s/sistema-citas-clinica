using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Servicios;

namespace SistemaCitas.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(IAuthService auth) : ControllerBase
{
    public const string LimiteLogin = "login";

    /// <summary>Inicia sesión y devuelve un JWT.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(LimiteLogin)]
    [ProducesResponseType<SesionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<SesionDto>> Login(LoginDto datos, CancellationToken ct)
    {
        var sesion = await auth.IniciarSesionAsync(datos, ct);
        // Mismo mensaje si falla el correo o la contraseña: no se revela cuál.
        return sesion is null
            ? Problem(statusCode: 401, title: "No autenticado", detail: "Correo o contraseña incorrectos.")
            : sesion;
    }

    /// <summary>Datos del usuario autenticado.</summary>
    [HttpGet("yo")]
    public Task<UsuarioDto> Yo(CancellationToken ct) => auth.ObtenerActualAsync(ct);
}
