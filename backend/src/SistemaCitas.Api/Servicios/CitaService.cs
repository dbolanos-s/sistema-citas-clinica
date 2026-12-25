using Microsoft.Extensions.Options;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Repositorios;

namespace SistemaCitas.Api.Servicios;

public interface ICitaService
{
    Task<List<CitaDto>> ListarAsync(DateTimeOffset desde, DateTimeOffset hasta, int? medicoId, EstadoCita? estado, CancellationToken ct);
    Task<CitaDto> ObtenerAsync(int id, CancellationToken ct);
    Task<CitaDto> ReservarAsync(ReservarCitaDto datos, CancellationToken ct);
    Task<CitaDto> ReprogramarAsync(int id, ReprogramarCitaDto datos, CancellationToken ct);
    Task<CitaDto> CancelarAsync(int id, CancelarCitaDto datos, CancellationToken ct);
}

public class CitaService(
    ICitaRepository citas,
    IMedicoRepository medicos,
    IPacienteRepository pacientes,
    IUnidadDeTrabajo unidad,
    IUsuarioActual actual,
    IOptions<OpcionesClinica> clinica,
    TimeProvider reloj) : ICitaService
{
    private const int MaximoDias = 92;

    public Task<List<CitaDto>> ListarAsync(
        DateTimeOffset desde, DateTimeOffset hasta, int? medicoId, EstadoCita? estado, CancellationToken ct)
    {
        if (hasta <= desde || hasta - desde > TimeSpan.FromDays(MaximoDias))
        {
            throw new ReglaNegocioException($"El rango de fechas debe ser positivo y de {MaximoDias} días como máximo.");
        }

        // Un médico siempre recibe SOLO su agenda, aunque pida la de otro.
        var filtroMedico = actual.EsMedico ? MedicoPropio() : medicoId;
        return citas.ListarAsync(new FiltroCitas(desde, hasta, filtroMedico, estado), ct);
    }

    public async Task<CitaDto> ObtenerAsync(int id, CancellationToken ct)
    {
        var cita = await citas.ObtenerDtoAsync(id, ct);
        if (actual.EsMedico && cita?.MedicoId != MedicoPropio())
        {
            throw new AccesoDenegadoException("Solo puedes ver tus citas.");
        }

        return cita ?? throw new NoEncontradoException("La cita no existe.");
    }

    public async Task<CitaDto> ReservarAsync(ReservarCitaDto datos, CancellationToken ct)
    {
        var (inicio, fin) = CalcularIntervalo(datos.Inicio!.Value, datos.DuracionMinutos!.Value);
        var medicoId = datos.MedicoId!.Value;

        var citaId = await unidad.ConAgendaBloqueadaAsync(medicoId, async () =>
        {
            // Desde aquí, nadie más puede cambiar la agenda de este médico hasta el commit.
            await ValidarAgendaAsync(medicoId, inicio, fin, excluirCitaId: null, ct);
            if (await pacientes.ObtenerAsync(datos.PacienteId!.Value, ct) is null)
            {
                throw new NoEncontradoException("El paciente no existe.");
            }

            var cita = new Cita
            {
                MedicoId = medicoId,
                PacienteId = datos.PacienteId.Value,
                Inicio = inicio,
                Fin = fin,
                Motivo = datos.Motivo.Trim(),
                CreadaPorId = actual.Id,
                CreadaEn = reloj.GetUtcNow()
            };
            citas.Agregar(cita);
            await unidad.GuardarAsync(ct);
            return cita.Id;
        }, ct);

        return await ObtenerAsync(citaId, ct);
    }

    public async Task<CitaDto> ReprogramarAsync(int id, ReprogramarCitaDto datos, CancellationToken ct)
    {
        var (inicio, fin) = CalcularIntervalo(datos.Inicio!.Value, datos.DuracionMinutos!.Value);

        await ModificarAsync(id, async cita =>
        {
            // La propia cita no cuenta como solape: puede moverse 15 minutos, por ejemplo.
            await ValidarAgendaAsync(cita.MedicoId, inicio, fin, excluirCitaId: id, ct);
            cita.Inicio = inicio;
            cita.Fin = fin;
        }, ct);

        return await ObtenerAsync(id, ct);
    }

    public async Task<CitaDto> CancelarAsync(int id, CancelarCitaDto datos, CancellationToken ct)
    {
        await ModificarAsync(id, cita =>
        {
            // Se cambia el estado en lugar de borrar: así queda registro de lo que pasó.
            cita.Estado = EstadoCita.Cancelada;
            cita.MotivoCancelacion = datos.Motivo.Trim();
            return Task.CompletedTask;
        }, ct);

        return await ObtenerAsync(id, ct);
    }

    private async Task ModificarAsync(int id, Func<Cita, Task> cambio, CancellationToken ct)
    {
        var medicoId = await citas.ObtenerMedicoIdAsync(id, ct) ?? throw new NoEncontradoException("La cita no existe.");

        await unidad.ConAgendaBloqueadaAsync(medicoId, async () =>
        {
            // La cita se lee DESPUÉS del bloqueo: antes podría cambiar mientras esperamos.
            var cita = await citas.ObtenerAsync(id, ct) ?? throw new NoEncontradoException("La cita no existe.");
            ReglasCita.ValidarQueSePuedeModificar(cita, reloj.GetUtcNow());
            await cambio(cita);
            await unidad.GuardarAsync(ct);
            return true;
        }, ct);
    }

    private async Task ValidarAgendaAsync(
        int medicoId, DateTimeOffset inicio, DateTimeOffset fin, int? excluirCitaId, CancellationToken ct)
    {
        var medico = await medicos.ObtenerAsync(medicoId, ct) ?? throw new NoEncontradoException("El médico no existe.");
        if (!medico.Usuario.Activo)
        {
            throw new ReglaNegocioException("El médico no está activo.");
        }

        ReglasCita.ValidarQueNoEsteEnElPasado(inicio, reloj.GetUtcNow());
        ReglasCita.ValidarDentroDelHorario(inicio, fin, medico.Horarios, clinica.Value.ObtenerZona());

        if (await citas.ExisteSolapeAsync(medicoId, inicio, fin, excluirCitaId, ct))
        {
            throw new ConflictoException("El médico ya tiene una cita en ese horario.");
        }
    }

    private static (DateTimeOffset Inicio, DateTimeOffset Fin) CalcularIntervalo(DateTimeOffset inicio, int minutos)
    {
        ReglasCita.ValidarDuracion(minutos);
        ReglasCita.ValidarAnio(inicio.Year);
        if (inicio.UtcTicks % TimeSpan.FromMinutes(ReglasCita.Intervalo).Ticks != 0)
        {
            throw new ReglaNegocioException($"La cita debe empezar en un múltiplo de {ReglasCita.Intervalo} minutos.");
        }

        var utc = inicio.ToUniversalTime();
        return (utc, utc.AddMinutes(minutos));
    }

    private int MedicoPropio() => actual.MedicoId
        ?? throw new AccesoDenegadoException("Tu usuario no tiene un perfil de médico.");
}
