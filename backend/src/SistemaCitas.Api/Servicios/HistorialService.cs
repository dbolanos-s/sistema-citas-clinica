using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Repositorios;

namespace SistemaCitas.Api.Servicios;

public interface IHistorialService
{
    Task<List<EntradaHistorialDto>> ListarAsync(int pacienteId, CancellationToken ct);
    Task<EntradaHistorialDto> CrearAsync(int pacienteId, CrearEntradaHistorialDto datos, CancellationToken ct);
}

public class HistorialService(
    IHistorialRepository historial,
    ICitaRepository citas,
    IMedicoRepository medicos,
    IUnidadDeTrabajo unidad,
    AccesoPacientes acceso,
    TimeProvider reloj) : IHistorialService
{
    public async Task<List<EntradaHistorialDto>> ListarAsync(int pacienteId, CancellationToken ct)
    {
        await acceso.ObtenerPermitidoAsync(pacienteId, ct);
        return await historial.ListarAsync(pacienteId, ct);
    }

    public async Task<EntradaHistorialDto> CrearAsync(int pacienteId, CrearEntradaHistorialDto datos, CancellationToken ct)
    {
        await acceso.ObtenerPermitidoAsync(pacienteId, ct);
        var medicoId = acceso.MedicoIdObligatorio();
        var ahora = reloj.GetUtcNow();

        if (datos.CitaId is int citaId)
        {
            await MarcarAtendidaAsync(citaId, pacienteId, medicoId, ahora, ct);
        }

        var entrada = new EntradaHistorial
        {
            PacienteId = pacienteId,
            MedicoId = medicoId,
            CitaId = datos.CitaId,
            RegistradaEn = ahora,
            Diagnostico = datos.Diagnostico.Trim(),
            Tratamiento = datos.Tratamiento.Trim(),
            Notas = string.IsNullOrWhiteSpace(datos.Notas) ? null : datos.Notas.Trim()
        };
        historial.Agregar(entrada);
        await unidad.GuardarAsync(ct); // La entrada y el estado de la cita se guardan juntos.

        var medico = (await medicos.ObtenerAsync(medicoId, ct))!;
        return new EntradaHistorialDto(
            entrada.Id, pacienteId, medico.Usuario.NombreCompleto, medico.Especialidad, entrada.CitaId,
            entrada.RegistradaEn, entrada.Diagnostico, entrada.Tratamiento, entrada.Notas);
    }

    private async Task MarcarAtendidaAsync(
        int citaId, int pacienteId, int medicoId, DateTimeOffset ahora, CancellationToken ct)
    {
        var cita = await citas.ObtenerAsync(citaId, ct);
        if (cita is null || cita.PacienteId != pacienteId || cita.MedicoId != medicoId)
        {
            throw new ReglaNegocioException("La cita indicada no corresponde a este paciente y médico.");
        }

        if (cita.Estado != EstadoCita.Programada)
        {
            throw new ConflictoException("La cita ya fue atendida o cancelada.");
        }

        if (cita.Inicio > ahora)
        {
            throw new ReglaNegocioException("No se puede registrar la atención de una cita que aún no empieza.");
        }

        cita.Estado = EstadoCita.Atendida;
    }
}
