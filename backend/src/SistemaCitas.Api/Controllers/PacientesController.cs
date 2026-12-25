using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Servicios;

namespace SistemaCitas.Api.Controllers;

[ApiController]
[Route("api/pacientes")]
public class PacientesController(IPacienteService pacientes, IHistorialService historial) : ControllerBase
{
    /// <summary>Busca por nombre o cédula. Un médico solo recibe sus pacientes.</summary>
    [HttpGet]
    public Task<PaginaDto<PacienteDto>> Buscar(
        [FromQuery, StringLength(100)] string? buscar,
        [FromQuery, Range(1, 100_000)] int pagina = 1,
        [FromQuery, Range(1, 100)] int tamano = 20,
        CancellationToken ct = default) => pacientes.BuscarAsync(buscar, pagina, tamano, ct);

    [HttpGet("{id:int}")]
    public Task<PacienteDto> Obtener(int id, CancellationToken ct) => pacientes.ObtenerAsync(id, ct);

    [HttpPost]
    [Authorize(Roles = Roles.AdministradorORecepcion)]
    [ProducesResponseType<PacienteDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<PacienteDto>> Crear(GuardarPacienteDto datos, CancellationToken ct)
    {
        var paciente = await pacientes.CrearAsync(datos, ct);
        return CreatedAtAction(nameof(Obtener), new { id = paciente.Id }, paciente);
    }

    /// <summary>Exige la versión que se leyó. 409 si otra persona modificó al paciente desde entonces.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.AdministradorORecepcion)]
    [ProducesResponseType<PacienteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PacienteDto>> Actualizar(int id, GuardarPacienteDto datos, CancellationToken ct) =>
        await pacientes.ActualizarAsync(id, datos, ct);

    /// <summary>Historial clínico. Recepción no tiene acceso; un médico, solo al de sus pacientes.</summary>
    [HttpGet("{id:int}/historial")]
    [Authorize(Roles = Roles.AdministradorOMedico)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<List<EntradaHistorialDto>> Historial(int id, CancellationToken ct) => historial.ListarAsync(id, ct);

    /// <summary>Agrega una entrada. Si se indica citaId, esa cita pasa a Atendida.</summary>
    [HttpPost("{id:int}/historial")]
    [Authorize(Roles = Roles.Medico)]
    [ProducesResponseType<EntradaHistorialDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<EntradaHistorialDto>> AgregarHistorial(
        int id, CrearEntradaHistorialDto datos, CancellationToken ct)
    {
        var entrada = await historial.CrearAsync(id, datos, ct);
        return CreatedAtAction(nameof(Historial), new { id }, entrada);
    }
}
