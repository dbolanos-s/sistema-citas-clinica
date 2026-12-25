using System.Linq.Expressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SistemaCitas.Api.Datos;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;

namespace SistemaCitas.Api.Repositorios;

// Esta capa es la única que conoce EF Core. Los servicios dependen de las interfaces,
// así las pruebas pueden sustituir la base de datos por una versión en memoria.

public interface IUnidadDeTrabajo
{
    /// <summary>Guarda los cambios. Si se viola un índice único, lanza <see cref="ConflictoException"/>.</summary>
    Task GuardarAsync(CancellationToken ct);

    /// <summary>
    /// Ejecuta la acción en una transacción que bloquea la fila del médico. Dos operaciones
    /// sobre la agenda del mismo médico nunca corren a la vez; con médicos distintos, sí.
    /// </summary>
    Task<T> ConAgendaBloqueadaAsync<T>(int medicoId, Func<Task<T>> accion, CancellationToken ct);
}

public class UnidadDeTrabajo(ClinicaDbContext db) : IUnidadDeTrabajo
{
    public async Task GuardarAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        // La fila ya no tiene la versión que se leyó: otra persona la modificó.
        // Va primero porque DbUpdateConcurrencyException es un tipo de DbUpdateException.
        catch (DbUpdateConcurrencyException ex) when (ex.Entries.Any(e => e.Entity is Paciente))
        {
            throw new ConflictoException("Otra persona modificó este paciente mientras lo editabas. Tus cambios no se guardaron: vuelve a abrirlo para ver los datos actuales.");
        }
        // 2601 y 2627: SQL Server rechazó un valor duplicado en un índice único.
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 } sql)
        {
            throw new ConflictoException(MensajePorIndice(sql.Message));
        }
    }

    // El error de SQL Server incluye el nombre del índice; con él se sabe qué dato se repitió.
    private static string MensajePorIndice(string error) => error switch
    {
        _ when error.Contains(ClinicaDbContext.IndiceInicioUnico) => "El médico ya tiene una cita en ese horario.",
        _ when error.Contains("IX_Pacientes_Cedula") => "Ya existe un paciente con esa cédula.",
        _ when error.Contains("IX_Usuarios_Correo") => "Ya existe un usuario con ese correo.",
        _ when error.Contains("IX_Medicos_RegistroProfesional") => "Ya existe un médico con ese registro profesional.",
        _ when error.Contains("IX_EntradasHistorial_CitaId") => "La atención de esa cita ya está registrada.",
        _ => "Ya existe un registro con un dato que debe ser único."
    };

    public async Task<T> ConAgendaBloqueadaAsync<T>(int medicoId, Func<Task<T>> accion, CancellationToken ct)
    {
        await using var transaccion = await db.Database.BeginTransactionAsync(ct);

        // UPDLOCK = "voy a modificar esto": otra transacción que pida lo mismo espera aquí.
        // Es el equivalente de select_for_update() en Django. El parámetro {medicoId} se envía
        // como parámetro SQL, no se concatena, así que no hay inyección.
        await db.Database
            .SqlQuery<int>($"SELECT Id AS Value FROM Medicos WITH (UPDLOCK, ROWLOCK) WHERE Id = {medicoId}")
            .ToListAsync(ct);

        var resultado = await accion();
        await transaccion.CommitAsync(ct); // Si algo falla antes, la transacción se revierte sola.
        return resultado;
    }
}

public interface IUsuarioRepository
{
    Task<Usuario?> BuscarPorCorreoAsync(string correo, CancellationToken ct);
    Task<Usuario?> ObtenerAsync(int id, CancellationToken ct);
    Task<int> ObtenerRolIdAsync(string nombre, CancellationToken ct);
}

public class UsuarioRepository(ClinicaDbContext db) : IUsuarioRepository
{
    public Task<Usuario?> BuscarPorCorreoAsync(string correo, CancellationToken ct) =>
        db.Usuarios.Include(u => u.Rol).Include(u => u.Medico).FirstOrDefaultAsync(u => u.Correo == correo, ct);

    public Task<Usuario?> ObtenerAsync(int id, CancellationToken ct) =>
        db.Usuarios.AsNoTracking().Include(u => u.Rol).Include(u => u.Medico).FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<int> ObtenerRolIdAsync(string nombre, CancellationToken ct) =>
        db.Roles.Where(r => r.Nombre == nombre).Select(r => r.Id).SingleAsync(ct);
}

public interface IPacienteRepository
{
    /// <param name="medicoId">Si se indica, limita el resultado a los pacientes de ese médico.</param>
    Task<PaginaDto<PacienteDto>> BuscarAsync(string? texto, int? medicoId, int pagina, int tamano, CancellationToken ct);
    Task<Paciente?> ObtenerAsync(int id, CancellationToken ct);
    Task<bool> EsPacienteDeAsync(int pacienteId, int medicoId, CancellationToken ct);
    /// <summary>Al guardar, exige que el paciente siga en esa versión. Si no, <see cref="ConflictoException"/>.</summary>
    void ExigirVersion(Paciente paciente, byte[] version);
    void Agregar(Paciente paciente);
}

public class PacienteRepository(ClinicaDbContext db) : IPacienteRepository
{
    public async Task<PaginaDto<PacienteDto>> BuscarAsync(
        string? texto, int? medicoId, int pagina, int tamano, CancellationToken ct)
    {
        var consulta = db.Pacientes.AsNoTracking();

        if (medicoId is not null)
        {
            consulta = consulta.Where(p => db.Citas.Any(c =>
                c.PacienteId == p.Id && c.MedicoId == medicoId && c.Estado != EstadoCita.Cancelada));
        }

        if (!string.IsNullOrWhiteSpace(texto))
        {
            var t = texto.Trim();
            consulta = consulta.Where(p =>
                p.Cedula.StartsWith(t) || (p.Nombres + " " + p.Apellidos).Contains(t));
        }

        var total = await consulta.CountAsync(ct);
        var elementos = await consulta
            .OrderBy(p => p.Apellidos).ThenBy(p => p.Nombres).ThenBy(p => p.Id)
            .Skip((pagina - 1) * tamano).Take(tamano)
            .Select(p => new PacienteDto(p.Id, p.Cedula, p.Nombres, p.Apellidos, p.FechaNacimiento, p.Telefono, p.Correo, p.Version))
            .ToListAsync(ct);

        return new PaginaDto<PacienteDto>(elementos, total, pagina, tamano);
    }

    public Task<Paciente?> ObtenerAsync(int id, CancellationToken ct) =>
        db.Pacientes.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<bool> EsPacienteDeAsync(int pacienteId, int medicoId, CancellationToken ct) =>
        db.Citas.AnyAsync(c =>
            c.PacienteId == pacienteId && c.MedicoId == medicoId && c.Estado != EstadoCita.Cancelada, ct);

    // EF agrega "AND Version = @version" al UPDATE. La base compara y escribe en un solo paso: no queda
    // un instante entre las dos cosas en que alguien pueda adelantarse.
    public void ExigirVersion(Paciente paciente, byte[] version) =>
        db.Entry(paciente).Property(p => p.Version).OriginalValue = version;

    public void Agregar(Paciente paciente) => db.Pacientes.Add(paciente);
}

public interface IMedicoRepository
{
    Task<List<MedicoDto>> ListarAsync(bool incluirInactivos, CancellationToken ct);
    /// <summary>Incluye usuario y horarios.</summary>
    Task<Medico?> ObtenerAsync(int id, CancellationToken ct);
    void Agregar(Medico medico);
}

public class MedicoRepository(ClinicaDbContext db) : IMedicoRepository
{
    public Task<List<MedicoDto>> ListarAsync(bool incluirInactivos, CancellationToken ct) =>
        db.Medicos.AsNoTracking()
            .Where(m => incluirInactivos || m.Usuario.Activo)
            .OrderBy(m => m.Usuario.NombreCompleto)
            .Select(m => new MedicoDto(
                m.Id, m.Usuario.NombreCompleto, m.Usuario.Correo, m.Especialidad, m.RegistroProfesional, m.Usuario.Activo))
            .ToListAsync(ct);

    public Task<Medico?> ObtenerAsync(int id, CancellationToken ct) =>
        db.Medicos.Include(m => m.Usuario).Include(m => m.Horarios).FirstOrDefaultAsync(m => m.Id == id, ct);

    public void Agregar(Medico medico) => db.Medicos.Add(medico);
}

public record FiltroCitas(DateTimeOffset Desde, DateTimeOffset Hasta, int? MedicoId, EstadoCita? Estado);

public interface ICitaRepository
{
    Task<List<CitaDto>> ListarAsync(FiltroCitas filtro, CancellationToken ct);
    Task<CitaDto?> ObtenerDtoAsync(int id, CancellationToken ct);
    Task<Cita?> ObtenerAsync(int id, CancellationToken ct);
    /// <summary>Lee solo el médico, sin cargar la cita: se usa antes de tomar el bloqueo.</summary>
    Task<int?> ObtenerMedicoIdAsync(int citaId, CancellationToken ct);
    Task<bool> ExisteSolapeAsync(int medicoId, DateTimeOffset inicio, DateTimeOffset fin, int? excluirCitaId, CancellationToken ct);
    /// <summary>Citas no canceladas del médico que tocan el rango.</summary>
    Task<List<Cita>> VigentesEnRangoAsync(int medicoId, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct);
    Task<List<Cita>> ProgramadasDesdeAsync(int medicoId, DateTimeOffset desde, CancellationToken ct);
    void Agregar(Cita cita);
}

public class CitaRepository(ClinicaDbContext db) : ICitaRepository
{
    // Expresión, no método: EF Core la traduce a SQL y trae solo las columnas necesarias.
    private static readonly Expression<Func<Cita, CitaDto>> ADto = c => new CitaDto(
        c.Id, c.MedicoId, c.Medico.Usuario.NombreCompleto, c.Medico.Especialidad,
        c.PacienteId, c.Paciente.Nombres + " " + c.Paciente.Apellidos,
        c.Inicio, c.Fin, c.Motivo, c.Estado, c.MotivoCancelacion);

    public Task<List<CitaDto>> ListarAsync(FiltroCitas f, CancellationToken ct) =>
        db.Citas.AsNoTracking()
            .Where(c => c.Inicio >= f.Desde && c.Inicio < f.Hasta)
            .Where(c => f.MedicoId == null || c.MedicoId == f.MedicoId)
            .Where(c => f.Estado == null || c.Estado == f.Estado)
            .OrderBy(c => c.Inicio).ThenBy(c => c.Id)
            .Select(ADto).ToListAsync(ct);

    public Task<CitaDto?> ObtenerDtoAsync(int id, CancellationToken ct) =>
        db.Citas.AsNoTracking().Where(c => c.Id == id).Select(ADto).FirstOrDefaultAsync(ct);

    public Task<Cita?> ObtenerAsync(int id, CancellationToken ct) =>
        db.Citas.FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<int?> ObtenerMedicoIdAsync(int citaId, CancellationToken ct) =>
        db.Citas.Where(c => c.Id == citaId).Select(c => (int?)c.MedicoId).FirstOrDefaultAsync(ct);

    // La misma condición que ReglasCita.SeSolapan, escrita para que EF la traduzca a SQL.
    public Task<bool> ExisteSolapeAsync(
        int medicoId, DateTimeOffset inicio, DateTimeOffset fin, int? excluirCitaId, CancellationToken ct) =>
        db.Citas.AnyAsync(c =>
            c.MedicoId == medicoId && c.Estado != EstadoCita.Cancelada &&
            (excluirCitaId == null || c.Id != excluirCitaId) &&
            c.Inicio < fin && inicio < c.Fin, ct);

    public Task<List<Cita>> VigentesEnRangoAsync(
        int medicoId, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct) =>
        db.Citas.AsNoTracking()
            .Where(c => c.MedicoId == medicoId && c.Estado != EstadoCita.Cancelada && c.Inicio < hasta && desde < c.Fin)
            .ToListAsync(ct);

    public Task<List<Cita>> ProgramadasDesdeAsync(int medicoId, DateTimeOffset desde, CancellationToken ct) =>
        db.Citas.AsNoTracking()
            .Where(c => c.MedicoId == medicoId && c.Estado == EstadoCita.Programada && c.Inicio > desde)
            .ToListAsync(ct);

    public void Agregar(Cita cita) => db.Citas.Add(cita);
}

public interface IHistorialRepository
{
    Task<List<EntradaHistorialDto>> ListarAsync(int pacienteId, CancellationToken ct);
    void Agregar(EntradaHistorial entrada);
}

public class HistorialRepository(ClinicaDbContext db) : IHistorialRepository
{
    public Task<List<EntradaHistorialDto>> ListarAsync(int pacienteId, CancellationToken ct) =>
        db.EntradasHistorial.AsNoTracking()
            .Where(h => h.PacienteId == pacienteId)
            .OrderByDescending(h => h.RegistradaEn)
            .Select(h => new EntradaHistorialDto(
                h.Id, h.PacienteId, h.Medico.Usuario.NombreCompleto, h.Medico.Especialidad, h.CitaId,
                h.RegistradaEn, h.Diagnostico, h.Tratamiento, h.Notas))
            .ToListAsync(ct);

    public void Agregar(EntradaHistorial entrada) => db.EntradasHistorial.Add(entrada);
}
