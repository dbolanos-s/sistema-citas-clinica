using Microsoft.Extensions.Options;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Repositorios;

namespace SistemaCitas.Tests;

// Dobles de prueba: versiones sencillas de la base, el reloj y el usuario, para probar un
// servicio aislado. En pytest harías lo mismo con fixtures y con monkeypatch.

/// <summary>El instante que comparten las pruebas: lunes 4-ene-2027, 08:00 en Guayaquil (UTC-5).</summary>
public static class Momento
{
    public static readonly TimeSpan Guayaquil = TimeSpan.FromHours(-5);
    public static readonly DateOnly FechaLunes = new(2027, 1, 4);
    public static DateTimeOffset Lunes(int hora, int minuto = 0) => new(2027, 1, 4, hora, minuto, 0, Guayaquil);
    public static readonly IOptions<OpcionesClinica> Clinica = Options.Create(new OpcionesClinica());
}

/// <summary>Un reloj que no avanza solo. La prueba decide qué hora es.</summary>
public class RelojFijo(DateTimeOffset ahora) : TimeProvider
{
    public DateTimeOffset Ahora { get; set; } = ahora;
    public override DateTimeOffset GetUtcNow() => Ahora.ToUniversalTime();
}

public class UsuarioFalso(int id = 1, bool esMedico = false, int? medicoId = null) : IUsuarioActual
{
    public int Id => id;
    public int? MedicoId => medicoId;
    public bool EsMedico => esMedico;

    public static UsuarioFalso Recepcion => new(id: 7);
    public static UsuarioFalso Medico(int medicoId) => new(id: 100 + medicoId, esMedico: true, medicoId: medicoId);
    public static UsuarioFalso MedicoSinPerfil => new(id: 200, esMedico: true);
}

/// <summary>
/// Sustituye a la base de datos con listas. Imita las consultas de los repositorios, pero no
/// las restricciones ni el bloqueo reales: eso lo comprueban las pruebas de integración.
/// </summary>
public class BaseEnMemoria :
    ICitaRepository, IMedicoRepository, IPacienteRepository, IUsuarioRepository, IHistorialRepository, IUnidadDeTrabajo
{
    public List<Cita> Citas { get; } = [];
    public List<Medico> Medicos { get; } = [CrearMedico(1), CrearMedico(2)];
    public List<Paciente> Pacientes { get; } = [CrearPaciente(1), CrearPaciente(2)];
    public List<Usuario> Usuarios { get; } = [];
    public List<EntradaHistorial> Entradas { get; } = [];

    /// <summary>Cuántas veces se guardó: permite comprobar que una operación rechazada no guarda nada.</summary>
    public int Guardados { get; private set; }

    /// <summary>Médicos cuya agenda se bloqueó, en orden.</summary>
    public List<int> Bloqueos { get; } = [];
    private int? _agendaBloqueada;

    private static Medico CrearMedico(int id) => new()
    {
        Id = id,
        Especialidad = "General",
        RegistroProfesional = $"T-{id}",
        Usuario = new Usuario { Id = 100 + id, NombreCompleto = $"Médico {id}", Correo = $"m{id}@example.com" },
        Horarios = [new() { Dia = DayOfWeek.Monday, HoraInicio = new(8, 0), HoraFin = new(12, 0) }]
    };

    private static Paciente CrearPaciente(int id) => new()
    {
        Id = id, Cedula = $"990000000{id}", Nombres = $"Paciente {id}", Apellidos = "Prueba", Telefono = "0000000000"
    };

    /// <summary>Agrega una cita ya existente, sin pasar por las reglas del servicio.</summary>
    public Cita ConCita(
        DateTimeOffset inicio, int minutos = 30, int medicoId = 1, int pacienteId = 1, EstadoCita estado = EstadoCita.Programada)
    {
        var cita = new Cita
        {
            MedicoId = medicoId, PacienteId = pacienteId, Inicio = inicio, Fin = inicio.AddMinutes(minutos),
            Motivo = "Existente", Estado = estado
        };
        Agregar(cita);
        return cita;
    }

    // --- Unidad de trabajo ---
    public Task GuardarAsync(CancellationToken ct)
    {
        Guardados++;
        return Task.CompletedTask;
    }

    public async Task<T> ConAgendaBloqueadaAsync<T>(int medicoId, Func<Task<T>> accion, CancellationToken ct)
    {
        Bloqueos.Add(medicoId);
        _agendaBloqueada = medicoId;
        try { return await accion(); }
        finally { _agendaBloqueada = null; }
    }

    // --- Citas ---
    public void Agregar(Cita cita)
    {
        cita.Id = Citas.Count + 1;
        cita.Medico = Medicos.Single(m => m.Id == cita.MedicoId);
        cita.Paciente = Pacientes.Single(p => p.Id == cita.PacienteId);
        Citas.Add(cita);
    }

    public Task<bool> ExisteSolapeAsync(int medicoId, DateTimeOffset inicio, DateTimeOffset fin, int? excluirCitaId, CancellationToken ct)
    {
        // Consultar sin el bloqueo es justo lo que permite la doble reserva.
        Assert.Equal(medicoId, _agendaBloqueada);
        return Task.FromResult(Vigentes(medicoId).Any(c => c.Id != excluirCitaId && ReglasCita.SeSolapan(c.Inicio, c.Fin, inicio, fin)));
    }

    Task<Cita?> ICitaRepository.ObtenerAsync(int id, CancellationToken ct) => Task.FromResult(Citas.SingleOrDefault(c => c.Id == id));
    public Task<int?> ObtenerMedicoIdAsync(int citaId, CancellationToken ct) => Task.FromResult(Citas.SingleOrDefault(c => c.Id == citaId)?.MedicoId);
    public Task<CitaDto?> ObtenerDtoAsync(int id, CancellationToken ct) => Task.FromResult(Citas.Where(c => c.Id == id).Select(ADto).SingleOrDefault());

    public Task<List<CitaDto>> ListarAsync(FiltroCitas f, CancellationToken ct) => Task.FromResult(Citas
        .Where(c => c.Inicio >= f.Desde && c.Inicio < f.Hasta && (f.MedicoId is null || c.MedicoId == f.MedicoId) && (f.Estado is null || c.Estado == f.Estado))
        .Select(ADto).ToList());

    public Task<List<Cita>> VigentesEnRangoAsync(int medicoId, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct) =>
        Task.FromResult(Vigentes(medicoId).Where(c => c.Inicio < hasta && desde < c.Fin).ToList());

    public Task<List<Cita>> ProgramadasDesdeAsync(int medicoId, DateTimeOffset desde, CancellationToken ct) =>
        Task.FromResult(Citas.Where(c => c.MedicoId == medicoId && c.Estado == EstadoCita.Programada && c.Inicio > desde).ToList());

    private IEnumerable<Cita> Vigentes(int medicoId) => Citas.Where(c => c.MedicoId == medicoId && c.Estado != EstadoCita.Cancelada);

    private static CitaDto ADto(Cita c) => new(c.Id, c.MedicoId, c.Medico.Usuario.NombreCompleto, c.Medico.Especialidad, c.PacienteId,
        c.Paciente.Nombres, c.Inicio, c.Fin, c.Motivo, c.Estado, c.MotivoCancelacion);

    // --- Médicos ---
    Task<Medico?> IMedicoRepository.ObtenerAsync(int id, CancellationToken ct) => Task.FromResult(Medicos.SingleOrDefault(m => m.Id == id));
    public void Agregar(Medico medico)
    {
        medico.Id = Medicos.Count + 1;
        Medicos.Add(medico);
    }
    public Task<List<MedicoDto>> ListarAsync(bool incluirInactivos, CancellationToken ct) => throw new NotSupportedException();

    // --- Pacientes ---
    Task<Paciente?> IPacienteRepository.ObtenerAsync(int id, CancellationToken ct) => Task.FromResult(Pacientes.SingleOrDefault(p => p.Id == id));
    public Task<bool> EsPacienteDeAsync(int pacienteId, int medicoId, CancellationToken ct) =>
        Task.FromResult(Vigentes(medicoId).Any(c => c.PacienteId == pacienteId));
    /// <summary>La versión que el servicio exigió. Compararla de verdad es trabajo de SQL Server: lo prueba ConcurrenciaTests.</summary>
    public byte[]? VersionExigida { get; private set; }
    public void ExigirVersion(Paciente paciente, byte[] version) => VersionExigida = version;

    public void Agregar(Paciente paciente)
    {
        paciente.Id = Pacientes.Count + 1;
        Pacientes.Add(paciente);
    }

    /// <summary>Con qué médico se filtró la última búsqueda de pacientes.</summary>
    public int? FiltroMedico { get; private set; }
    public Task<PaginaDto<PacienteDto>> BuscarAsync(string? texto, int? medicoId, int pagina, int tamano, CancellationToken ct)
    {
        FiltroMedico = medicoId;
        return Task.FromResult(new PaginaDto<PacienteDto>([], 0, pagina, tamano));
    }

    // --- Usuarios ---
    public Task<Usuario?> BuscarPorCorreoAsync(string correo, CancellationToken ct) => Task.FromResult(Usuarios.SingleOrDefault(u => u.Correo == correo));
    Task<Usuario?> IUsuarioRepository.ObtenerAsync(int id, CancellationToken ct) => Task.FromResult(Usuarios.SingleOrDefault(u => u.Id == id));
    public Task<int> ObtenerRolIdAsync(string nombre, CancellationToken ct) => Task.FromResult(nombre == Roles.Medico ? 2 : throw new InvalidOperationException());

    // --- Historial ---
    public void Agregar(EntradaHistorial entrada)
    {
        entrada.Id = Entradas.Count + 1;
        Entradas.Add(entrada);
    }

    Task<List<EntradaHistorialDto>> IHistorialRepository.ListarAsync(int pacienteId, CancellationToken ct) => Task.FromResult(Entradas
        .Where(e => e.PacienteId == pacienteId)
        .Select(e => new EntradaHistorialDto(e.Id, e.PacienteId, "", "", e.CitaId, e.RegistradaEn, e.Diagnostico, e.Tratamiento, e.Notas)).ToList());
}
