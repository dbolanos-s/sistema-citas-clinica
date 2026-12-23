using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Servicios;

namespace SistemaCitas.Api.Controllers;

[ApiController]
[Route("api/medicos")]
public class MedicosController(IMedicoService medicos) : ControllerBase
{
    [HttpGet]
    public Task<List<MedicoDto>> Listar([FromQuery] bool incluirInactivos = false, CancellationToken ct = default) =>
        medicos.ListarAsync(incluirInactivos, ct);

    [HttpGet("{id:int}")]
    public Task<MedicoDto> Obtener(int id, CancellationToken ct) => medicos.ObtenerAsync(id, ct);

    /// <summary>Crea el médico y su usuario de acceso.</summary>
    [HttpPost]
    [Authorize(Roles = Roles.Administrador)]
    [BloqueadoEnDemo]
    [ProducesResponseType<MedicoDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<MedicoDto>> Crear(CrearMedicoDto datos, CancellationToken ct)
    {
        var medico = await medicos.CrearAsync(datos, ct);
        return CreatedAtAction(nameof(Obtener), new { id = medico.Id }, medico);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.Administrador)]
    [BloqueadoEnDemo]
    public Task<MedicoDto> Actualizar(int id, ActualizarMedicoDto datos, CancellationToken ct) =>
        medicos.ActualizarAsync(id, datos, ct);

    [HttpGet("{id:int}/horarios")]
    public Task<List<BloqueHorarioDto>> Horarios(int id, CancellationToken ct) => medicos.ObtenerHorariosAsync(id, ct);

    /// <summary>Reemplaza el horario semanal completo. Día: 0 = domingo … 6 = sábado.</summary>
    [HttpPut("{id:int}/horarios")]
    [Authorize(Roles = Roles.Administrador)]
    [BloqueadoEnDemo]
    public Task<List<BloqueHorarioDto>> GuardarHorarios(int id, GuardarHorariosDto datos, CancellationToken ct) =>
        medicos.GuardarHorariosAsync(id, datos, ct);

    /// <summary>Espacios libres del médico en una fecha.</summary>
    [HttpGet("{id:int}/disponibilidad")]
    public Task<List<EspacioDto>> Disponibilidad(
        int id, [FromQuery] DateOnly fecha, [FromQuery] int duracion = 30, [FromQuery] int? excluirCitaId = null,
        CancellationToken ct = default) => medicos.DisponibilidadAsync(id, fecha, duracion, excluirCitaId, ct);
}
