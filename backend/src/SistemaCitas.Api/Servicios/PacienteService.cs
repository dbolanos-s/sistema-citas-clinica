using Microsoft.Extensions.Options;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Repositorios;

namespace SistemaCitas.Api.Servicios;

public interface IPacienteService
{
    Task<PaginaDto<PacienteDto>> BuscarAsync(string? texto, int pagina, int tamano, CancellationToken ct);
    Task<PacienteDto> ObtenerAsync(int id, CancellationToken ct);
    Task<PacienteDto> CrearAsync(GuardarPacienteDto datos, CancellationToken ct);
    Task<PacienteDto> ActualizarAsync(int id, GuardarPacienteDto datos, CancellationToken ct);
}

public class PacienteService(
    IPacienteRepository pacientes,
    IUnidadDeTrabajo unidad,
    AccesoPacientes acceso,
    IUsuarioActual actual,
    IOptions<OpcionesClinica> clinica,
    TimeProvider reloj) : IPacienteService
{
    public Task<PaginaDto<PacienteDto>> BuscarAsync(string? texto, int pagina, int tamano, CancellationToken ct) =>
        pacientes.BuscarAsync(texto, actual.EsMedico ? acceso.MedicoIdObligatorio() : null, pagina, tamano, ct);

    public async Task<PacienteDto> ObtenerAsync(int id, CancellationToken ct) =>
        ADto(await acceso.ObtenerPermitidoAsync(id, ct));

    public async Task<PacienteDto> CrearAsync(GuardarPacienteDto datos, CancellationToken ct)
    {
        var paciente = new Paciente { Cedula = "", Nombres = "", Apellidos = "", Telefono = "" };
        Copiar(datos, paciente);
        pacientes.Agregar(paciente);
        await unidad.GuardarAsync(ct);
        return ADto(paciente);
    }

    public async Task<PacienteDto> ActualizarAsync(int id, GuardarPacienteDto datos, CancellationToken ct)
    {
        if (datos.Version is null)
        {
            throw new ReglaNegocioException("Falta la versión del paciente. Vuelve a cargarlo antes de guardar.");
        }

        var paciente = await acceso.ObtenerPermitidoAsync(id, ct);
        pacientes.ExigirVersion(paciente, datos.Version);
        Copiar(datos, paciente);
        await unidad.GuardarAsync(ct);
        return ADto(paciente);
    }

    private void Copiar(GuardarPacienteDto datos, Paciente p)
    {
        // "Hoy" es el día de la clínica: desde las 19:00 en Guayaquil, en UTC ya es mañana.
        var hoy = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(reloj.GetUtcNow(), clinica.Value.ObtenerZona()).DateTime);
        if (datos.FechaNacimiento > hoy || datos.FechaNacimiento < hoy.AddYears(-130))
        {
            throw new ReglaNegocioException("La fecha de nacimiento no es válida.");
        }

        p.Cedula = datos.Cedula;
        p.Nombres = datos.Nombres.Trim();
        p.Apellidos = datos.Apellidos.Trim();
        p.FechaNacimiento = datos.FechaNacimiento!.Value;
        p.Telefono = datos.Telefono.Trim();
        p.Correo = string.IsNullOrWhiteSpace(datos.Correo) ? null : datos.Correo.Trim();
    }

    private static PacienteDto ADto(Paciente p) =>
        new(p.Id, p.Cedula, p.Nombres, p.Apellidos, p.FechaNacimiento, p.Telefono, p.Correo, p.Version);
}

/// <summary>
/// Regla compartida: un médico solo accede a sus pacientes. El atributo [Authorize] sabe
/// de roles, pero no de datos concretos; esta comprobación es la que falta.
/// </summary>
public class AccesoPacientes(IPacienteRepository pacientes, IUsuarioActual actual)
{
    public async Task<Paciente> ObtenerPermitidoAsync(int pacienteId, CancellationToken ct)
    {
        // Para un médico, "no existe" y "no es tuyo" responden igual: así no puede
        // averiguar qué identificadores de pacientes existen.
        if (actual.EsMedico && !await pacientes.EsPacienteDeAsync(pacienteId, MedicoIdObligatorio(), ct))
        {
            throw new AccesoDenegadoException("Solo puedes acceder a tus pacientes.");
        }

        return await pacientes.ObtenerAsync(pacienteId, ct) ?? throw new NoEncontradoException("El paciente no existe.");
    }

    public int MedicoIdObligatorio() => actual.MedicoId
        ?? throw new AccesoDenegadoException("Tu usuario no tiene un perfil de médico.");
}
