using System.ComponentModel.DataAnnotations;
using SistemaCitas.Api.Dominio;

namespace SistemaCitas.Api.Dtos;

// Los DTO son el contrato de la API, como los serializers de Django REST Framework.
// Las anotaciones se validan antes de entrar al controlador; si fallan, la respuesta es 400.
// Los números y fechas obligatorios se declaran anulables con [Required] para distinguir
// "no lo enviaron" de "enviaron 0".

// ---------- Autenticación ----------
public record LoginDto(
    [Required, EmailAddress, StringLength(200)] string Correo,
    [Required, StringLength(100)] string Contrasena);

public record UsuarioDto(int Id, string NombreCompleto, string Correo, string Rol, int? MedicoId);

/// <param name="ZonaHoraria">La de la clínica, por ejemplo America/Guayaquil. La interfaz muestra las horas en ella.</param>
public record SesionDto(string Token, DateTimeOffset ExpiraEn, UsuarioDto Usuario, string ZonaHoraria);

// ---------- Pacientes ----------
/// <param name="Version">Solo al actualizar: la que devolvió la API al leer el paciente.</param>
public record GuardarPacienteDto(
    [Required, RegularExpression(@"^[0-9]{10}$", ErrorMessage = "La cédula debe tener 10 dígitos.")] string Cedula,
    [Required, StringLength(100)] string Nombres,
    [Required, StringLength(100)] string Apellidos,
    [Required] DateOnly? FechaNacimiento,
    [Required, RegularExpression(@"^[0-9+ ()-]{7,20}$", ErrorMessage = "El teléfono no es válido.")] string Telefono,
    [EmailAddress, StringLength(200)] string? Correo,
    byte[]? Version = null);

public record PacienteDto(
    int Id, string Cedula, string Nombres, string Apellidos, DateOnly FechaNacimiento, string Telefono, string? Correo,
    byte[] Version);

public record PaginaDto<T>(IReadOnlyList<T> Elementos, int Total, int Pagina, int Tamano);

// ---------- Médicos y horarios ----------
public record CrearMedicoDto(
    [Required, StringLength(150)] string NombreCompleto,
    [Required, EmailAddress, StringLength(200)] string Correo,
    [Required, StringLength(100, MinimumLength = 10)] string Contrasena,
    [Required, StringLength(100)] string Especialidad,
    [Required, StringLength(30)] string RegistroProfesional);

public record ActualizarMedicoDto(
    [Required, StringLength(150)] string NombreCompleto,
    [Required, StringLength(100)] string Especialidad,
    [Required, StringLength(30)] string RegistroProfesional,
    [Required] bool? Activo);

public record MedicoDto(
    int Id, string NombreCompleto, string Correo, string Especialidad, string RegistroProfesional, bool Activo);

/// <param name="Dia">0 = domingo, 1 = lunes … 6 = sábado.</param>
public record BloqueHorarioDto(
    [Required, Range(0, 6)] int? Dia,
    [Required] TimeOnly? HoraInicio,
    [Required] TimeOnly? HoraFin);

public record GuardarHorariosDto([Required, MaxLength(28)] List<BloqueHorarioDto> Bloques);

public record EspacioDto(DateTimeOffset Inicio, DateTimeOffset Fin);

// ---------- Citas ----------
public record ReservarCitaDto(
    [Required, Range(1, int.MaxValue)] int? MedicoId,
    [Required, Range(1, int.MaxValue)] int? PacienteId,
    [Required] DateTimeOffset? Inicio,
    [Required] int? DuracionMinutos,
    [Required, StringLength(300)] string Motivo);

public record ReprogramarCitaDto(
    [Required] DateTimeOffset? Inicio,
    [Required] int? DuracionMinutos);

public record CancelarCitaDto([Required, StringLength(300)] string Motivo);

public record CitaDto(
    int Id, int MedicoId, string Medico, string Especialidad, int PacienteId, string Paciente,
    DateTimeOffset Inicio, DateTimeOffset Fin, string Motivo, EstadoCita Estado, string? MotivoCancelacion);

// ---------- Historial clínico ----------
public record CrearEntradaHistorialDto(
    [Range(1, int.MaxValue)] int? CitaId,
    [Required, StringLength(500)] string Diagnostico,
    [Required, StringLength(1000)] string Tratamiento,
    [StringLength(2000)] string? Notas);

public record EntradaHistorialDto(
    int Id, int PacienteId, string Medico, string Especialidad, int? CitaId, DateTimeOffset RegistradaEn,
    string Diagnostico, string Tratamiento, string? Notas);
