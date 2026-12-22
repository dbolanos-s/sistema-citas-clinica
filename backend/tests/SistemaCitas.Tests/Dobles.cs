using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Repositorios;

namespace SistemaCitas.Tests;

public class RelojFijo(DateTimeOffset ahora) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => ahora.ToUniversalTime();
}

public class UsuarioRecepcion : IUsuarioActual
{
    public int Id => 1;
    public int? MedicoId => null;
    public bool EsMedico => false;
}

/// <summary>Sustituye a la base de datos. Solo implementa lo que usan las pruebas de citas.</summary>
public class BaseEnMemoria : ICitaRepository, IMedicoRepository, IPacienteRepository, IUnidadDeTrabajo
{
    public List<Cita> Citas { get; } = [];
    public List<Medico> Medicos { get; } = [CrearMedico(1), CrearMedico(2)];
    private readonly Paciente _paciente = new()
    {
        Id = 1, Cedula = "9900000001", Nombres = "Ana", Apellidos = "Prueba", Telefono = "0000000000"
    };

    private static Medico CrearMedico(int id) => new()
    {
        Id = id,
        Especialidad = "General",
        RegistroProfesional = $"T-{id}",
        Usuario = new Usuario { NombreCompleto = $"Médico {id}", Correo = $"m{id}@example.com" },
        Horarios = [new() { Dia = DayOfWeek.Monday, HoraInicio = new(8, 0), HoraFin = new(12, 0) }]
    };

    // --- Unidad de trabajo ---
    public Task GuardarAsync(CancellationToken ct) => Task.CompletedTask;
    public Task<T> ConAgendaBloqueadaAsync<T>(int medicoId, Func<Task<T>> accion, CancellationToken ct) => accion();

    // --- Citas ---
    public void Agregar(Cita cita)
    {
        cita.Id = Citas.Count + 1;
        cita.Medico = Medicos.Single(m => m.Id == cita.MedicoId);
        cita.Paciente = _paciente;
        Citas.Add(cita);
    }

    public Task<bool> ExisteSolapeAsync(int medicoId, DateTimeOffset inicio, DateTimeOffset fin, int? excluirCitaId, CancellationToken ct) =>
        Task.FromResult(Citas.Any(c => c.MedicoId == medicoId && c.Estado != EstadoCita.Cancelada && c.Id != excluirCitaId
            && ReglasCita.SeSolapan(c.Inicio, c.Fin, inicio, fin)));

    Task<Cita?> ICitaRepository.ObtenerAsync(int id, CancellationToken ct) => Task.FromResult(Citas.SingleOrDefault(c => c.Id == id));
    public Task<int?> ObtenerMedicoIdAsync(int citaId, CancellationToken ct) => Task.FromResult(Citas.SingleOrDefault(c => c.Id == citaId)?.MedicoId);

    public Task<CitaDto?> ObtenerDtoAsync(int id, CancellationToken ct) => Task.FromResult(Citas.Where(c => c.Id == id)
        .Select(c => new CitaDto(c.Id, c.MedicoId, c.Medico.Usuario.NombreCompleto, c.Medico.Especialidad, c.PacienteId,
            c.Paciente.Nombres, c.Inicio, c.Fin, c.Motivo, c.Estado, c.MotivoCancelacion)).SingleOrDefault());

    public Task<List<CitaDto>> ListarAsync(FiltroCitas filtro, CancellationToken ct) => throw new NotSupportedException();
    public Task<List<Cita>> VigentesEnRangoAsync(int medicoId, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct) => throw new NotSupportedException();
    public Task<List<Cita>> ProgramadasDesdeAsync(int medicoId, DateTimeOffset desde, CancellationToken ct) => throw new NotSupportedException();

    // --- Médicos y pacientes ---
    Task<Medico?> IMedicoRepository.ObtenerAsync(int id, CancellationToken ct) => Task.FromResult(Medicos.SingleOrDefault(m => m.Id == id));
    Task<Paciente?> IPacienteRepository.ObtenerAsync(int id, CancellationToken ct) => Task.FromResult(id == 1 ? _paciente : null);
    public Task<List<MedicoDto>> ListarAsync(bool incluirInactivos, CancellationToken ct) => throw new NotSupportedException();
    public void Agregar(Medico medico) => throw new NotSupportedException();
    public Task<PaginaDto<PacienteDto>> BuscarAsync(string? texto, int? medicoId, int pagina, int tamano, CancellationToken ct) => throw new NotSupportedException();
    public Task<bool> EsPacienteDeAsync(int pacienteId, int medicoId, CancellationToken ct) => throw new NotSupportedException();
    public void Agregar(Paciente paciente) => throw new NotSupportedException();
}
