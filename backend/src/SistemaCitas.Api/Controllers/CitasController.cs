using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Servicios;

namespace SistemaCitas.Api.Controllers;

[ApiController]
[Route("api/citas")]
public class CitasController(ICitaService citas) : ControllerBase
{
    /// <summary>Citas que empiezan en [desde, hasta). Un médico solo recibe las suyas.</summary>
    [HttpGet]
    public Task<List<CitaDto>> Listar(
        [FromQuery] DateTimeOffset desde, [FromQuery] DateTimeOffset hasta,
        [FromQuery] int? medicoId, [FromQuery] EstadoCita? estado, CancellationToken ct) =>
        citas.ListarAsync(desde, hasta, medicoId, estado, ct);

    [HttpGet("{id:int}")]
    public Task<CitaDto> Obtener(int id, CancellationToken ct) => citas.ObtenerAsync(id, ct);

    /// <summary>Reserva una cita. 409 si se solapa; 422 si está en el pasado o fuera de horario.</summary>
    [HttpPost]
    [Authorize(Roles = Roles.AdministradorORecepcion)]
    [ProducesResponseType<CitaDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<CitaDto>> Reservar(ReservarCitaDto datos, CancellationToken ct)
    {
        var cita = await citas.ReservarAsync(datos, ct);
        return CreatedAtAction(nameof(Obtener), new { id = cita.Id }, cita);
    }

    /// <summary>Cambia fecha y duración. El médico y el paciente se mantienen.</summary>
    [HttpPut("{id:int}/reprogramar")]
    [Authorize(Roles = Roles.AdministradorORecepcion)]
    [ProducesResponseType<CitaDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<CitaDto>> Reprogramar(int id, ReprogramarCitaDto datos, CancellationToken ct) =>
        await citas.ReprogramarAsync(id, datos, ct);

    [HttpPost("{id:int}/cancelar")]
    [Authorize(Roles = Roles.AdministradorORecepcion)]
    [ProducesResponseType<CitaDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CitaDto>> Cancelar(int id, CancelarCitaDto datos, CancellationToken ct) =>
        await citas.CancelarAsync(id, datos, ct);
}
