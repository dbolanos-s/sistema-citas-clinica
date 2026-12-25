using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Repositorios;

namespace SistemaCitas.Api.Servicios;

public interface IMedicoService
{
    Task<List<MedicoDto>> ListarAsync(bool incluirInactivos, CancellationToken ct);
    Task<MedicoDto> ObtenerAsync(int id, CancellationToken ct);
    Task<MedicoDto> CrearAsync(CrearMedicoDto datos, CancellationToken ct);
    Task<MedicoDto> ActualizarAsync(int id, ActualizarMedicoDto datos, CancellationToken ct);
    Task<List<BloqueHorarioDto>> ObtenerHorariosAsync(int id, CancellationToken ct);
    Task<List<BloqueHorarioDto>> GuardarHorariosAsync(int id, GuardarHorariosDto datos, CancellationToken ct);
    Task<List<EspacioDto>> DisponibilidadAsync(int id, DateOnly fecha, int duracion, int? excluirCitaId, CancellationToken ct);
}

public class MedicoService(
    IMedicoRepository medicos,
    ICitaRepository citas,
    IUsuarioRepository usuarios,
    IUnidadDeTrabajo unidad,
    IPasswordHasher<Usuario> hasher,
    IOptions<OpcionesClinica> clinica,
    TimeProvider reloj) : IMedicoService
{
    public Task<List<MedicoDto>> ListarAsync(bool incluirInactivos, CancellationToken ct) =>
        medicos.ListarAsync(incluirInactivos, ct);

    public async Task<MedicoDto> ObtenerAsync(int id, CancellationToken ct) => ADto(await BuscarAsync(id, ct));

    public async Task<MedicoDto> CrearAsync(CrearMedicoDto datos, CancellationToken ct)
    {
        var usuario = new Usuario
        {
            NombreCompleto = datos.NombreCompleto.Trim(),
            Correo = AuthService.NormalizarCorreo(datos.Correo),
            RolId = await usuarios.ObtenerRolIdAsync(Roles.Medico, ct)
        };
        usuario.HashContrasena = hasher.HashPassword(usuario, datos.Contrasena);

        // EF guarda el usuario y el médico en una sola transacción.
        var medico = new Medico
        {
            Usuario = usuario,
            Especialidad = datos.Especialidad.Trim(),
            RegistroProfesional = datos.RegistroProfesional.Trim()
        };
        medicos.Agregar(medico);
        await unidad.GuardarAsync(ct);
        return ADto(medico);
    }

    public Task<MedicoDto> ActualizarAsync(int id, ActualizarMedicoDto datos, CancellationToken ct) =>
        unidad.ConAgendaBloqueadaAsync(id, async () =>
        {
            var medico = await BuscarAsync(id, ct);
            var seDesactiva = medico.Usuario.Activo && datos.Activo == false;
            if (seDesactiva && (await citas.ProgramadasDesdeAsync(id, reloj.GetUtcNow(), ct)).Count > 0)
            {
                throw new ConflictoException("El médico tiene citas futuras. Reprográmalas o cancélalas antes de desactivarlo.");
            }

            medico.Usuario.NombreCompleto = datos.NombreCompleto.Trim();
            medico.Usuario.Activo = datos.Activo!.Value;
            medico.Especialidad = datos.Especialidad.Trim();
            medico.RegistroProfesional = datos.RegistroProfesional.Trim();
            await unidad.GuardarAsync(ct);
            return ADto(medico);
        }, ct);

    public async Task<List<BloqueHorarioDto>> ObtenerHorariosAsync(int id, CancellationToken ct) =>
        ADto((await BuscarAsync(id, ct)).Horarios);

    /// <summary>Reemplaza la semana completa. No permite dejar citas futuras fuera del horario.</summary>
    public Task<List<BloqueHorarioDto>> GuardarHorariosAsync(int id, GuardarHorariosDto datos, CancellationToken ct)
    {
        // Las anotaciones validan cada bloque, pero no detectan un null dentro de la lista.
        if (datos.Bloques.Any(b => b is null))
        {
            throw new ReglaNegocioException("La lista de bloques contiene un elemento vacío.");
        }

        var nuevos = datos.Bloques.Select(b => new HorarioAtencion
        {
            Dia = (DayOfWeek)b.Dia!.Value,
            HoraInicio = b.HoraInicio!.Value,
            HoraFin = b.HoraFin!.Value
        }).ToList();
        ReglasCita.ValidarBloques(nuevos);

        return unidad.ConAgendaBloqueadaAsync(id, async () =>
        {
            var medico = await BuscarAsync(id, ct);
            var futuras = await citas.ProgramadasDesdeAsync(id, reloj.GetUtcNow(), ct);
            var fuera = futuras.Count(c => !ReglasCita.CabeEnHorario(c.Inicio, c.Fin, nuevos, clinica.Value.ObtenerZona()));
            if (fuera > 0)
            {
                throw new ConflictoException($"El nuevo horario deja {fuera} cita(s) futura(s) fuera de atención.");
            }

            medico.Horarios.Clear();
            medico.Horarios.AddRange(nuevos);
            await unidad.GuardarAsync(ct);
            return ADto(medico.Horarios);
        }, ct);
    }

    /// <summary>
    /// Espacios libres de un día. Es una ayuda para la interfaz, no una garantía:
    /// quien decide es CitaService al reservar.
    /// </summary>
    public async Task<List<EspacioDto>> DisponibilidadAsync(
        int id, DateOnly fecha, int duracion, int? excluirCitaId, CancellationToken ct)
    {
        ReglasCita.ValidarDuracion(duracion);
        ReglasCita.ValidarAnio(fecha.Year);
        var medico = await BuscarAsync(id, ct);
        if (!medico.Usuario.Activo)
        {
            return [];
        }

        var zona = clinica.Value.ObtenerZona();
        var ahora = reloj.GetUtcNow();
        var inicioDia = AUtc(fecha, TimeOnly.MinValue, zona);
        var ocupadas = (await citas.VigentesEnRangoAsync(id, inicioDia, inicioDia.AddDays(1), ct))
            .Where(c => c.Id != excluirCitaId).ToList();

        var libres = new List<EspacioDto>();
        foreach (var bloque in medico.Horarios.Where(h => h.Dia == fecha.DayOfWeek).OrderBy(h => h.HoraInicio))
        {
            var finBloque = AUtc(fecha, bloque.HoraFin, zona);
            for (var inicio = AUtc(fecha, bloque.HoraInicio, zona);
                 inicio.AddMinutes(duracion) <= finBloque;
                 inicio = inicio.AddMinutes(ReglasCita.Intervalo))
            {
                var fin = inicio.AddMinutes(duracion);
                if (inicio > ahora && !ocupadas.Any(c => ReglasCita.SeSolapan(inicio, fin, c.Inicio, c.Fin)))
                {
                    libres.Add(new EspacioDto(inicio, fin));
                }
            }
        }

        return libres;
    }

    private static DateTimeOffset AUtc(DateOnly fecha, TimeOnly hora, TimeZoneInfo zona) =>
        new(TimeZoneInfo.ConvertTimeToUtc(fecha.ToDateTime(hora), zona), TimeSpan.Zero);

    private async Task<Medico> BuscarAsync(int id, CancellationToken ct) =>
        await medicos.ObtenerAsync(id, ct) ?? throw new NoEncontradoException("El médico no existe.");

    private static MedicoDto ADto(Medico m) =>
        new(m.Id, m.Usuario.NombreCompleto, m.Usuario.Correo, m.Especialidad, m.RegistroProfesional, m.Usuario.Activo);

    private static List<BloqueHorarioDto> ADto(IEnumerable<HorarioAtencion> bloques) =>
        bloques.OrderBy(b => b.Dia).ThenBy(b => b.HoraInicio)
            .Select(b => new BloqueHorarioDto((int)b.Dia, b.HoraInicio, b.HoraFin)).ToList();
}
