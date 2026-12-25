namespace SistemaCitas.Api.Dominio;

/// <summary>Nombres de los roles. Coinciden con la tabla Roles y con el claim "role" del JWT.</summary>
public static class Roles
{
    public const string Administrador = "Administrador";
    public const string Medico = "Medico";
    public const string Recepcion = "Recepcion";

    // Combinaciones para [Authorize(Roles = ...)]. La coma significa "o".
    public const string AdministradorORecepcion = Administrador + "," + Recepcion;
    public const string AdministradorOMedico = Administrador + "," + Medico;
}

public class Rol
{
    public int Id { get; set; }
    public required string Nombre { get; set; }
}

public class Usuario
{
    public int Id { get; set; }
    public required string NombreCompleto { get; set; }
    public required string Correo { get; set; }

    /// <summary>Nunca se guarda la contraseña: solo su hash con sal (PBKDF2).</summary>
    public string HashContrasena { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;

    public int RolId { get; set; }
    public Rol Rol { get; set; } = null!;
    public Medico? Medico { get; set; }
}

public class Medico
{
    public int Id { get; set; }
    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public required string Especialidad { get; set; }
    public required string RegistroProfesional { get; set; }
    public List<HorarioAtencion> Horarios { get; set; } = [];
}

/// <summary>Bloque semanal de atención, en hora local de la clínica.</summary>
public class HorarioAtencion
{
    public int Id { get; set; }
    public int MedicoId { get; set; }
    public DayOfWeek Dia { get; set; }
    public TimeOnly HoraInicio { get; set; }
    public TimeOnly HoraFin { get; set; }
}

public class Paciente
{
    public int Id { get; set; }
    public required string Cedula { get; set; }
    public required string Nombres { get; set; }
    public required string Apellidos { get; set; }
    public DateOnly FechaNacimiento { get; set; }
    public required string Telefono { get; set; }
    public string? Correo { get; set; }

    /// <summary>SQL Server la cambia en cada modificación. Sirve para detectar que otra persona guardó antes.</summary>
    public byte[] Version { get; set; } = [];
}

public enum EstadoCita
{
    Programada = 1,
    Atendida = 2,
    Cancelada = 3
}

public class Cita
{
    public int Id { get; set; }
    public int MedicoId { get; set; }
    public Medico Medico { get; set; } = null!;
    public int PacienteId { get; set; }
    public Paciente Paciente { get; set; } = null!;

    /// <summary>Siempre en UTC.</summary>
    public DateTimeOffset Inicio { get; set; }
    public DateTimeOffset Fin { get; set; }
    public required string Motivo { get; set; }
    public EstadoCita Estado { get; set; } = EstadoCita.Programada;
    public string? MotivoCancelacion { get; set; }

    public int CreadaPorId { get; set; }
    public Usuario CreadaPor { get; set; } = null!;
    public DateTimeOffset CreadaEn { get; set; }
}

/// <summary>Registro clínico. Solo se agrega: no hay operaciones para editarlo ni borrarlo.</summary>
public class EntradaHistorial
{
    public int Id { get; set; }
    public int PacienteId { get; set; }
    public Paciente Paciente { get; set; } = null!;
    public int MedicoId { get; set; }
    public Medico Medico { get; set; } = null!;
    public int? CitaId { get; set; }
    public Cita? Cita { get; set; }
    public DateTimeOffset RegistradaEn { get; set; }
    public required string Diagnostico { get; set; }
    public required string Tratamiento { get; set; }
    public string? Notas { get; set; }
}
