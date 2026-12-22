using Microsoft.Extensions.Options;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Servicios;

namespace SistemaCitas.Tests;

/// <summary>
/// El servicio real con repositorios en memoria y un reloj fijo: lunes 4-ene-2027, 08:00 en Guayaquil.
/// La concurrencia no se prueba aquí, porque depende del bloqueo de SQL Server:
/// la comprueba scripts/verificar-api.mjs contra la base real.
/// </summary>
public class CitaServiceTests
{
    private const int MedicoId = 1;
    private readonly BaseEnMemoria _base = new();
    private readonly CitaService _servicio;

    public CitaServiceTests()
    {
        _servicio = new CitaService(_base, _base, _base, _base, new UsuarioRecepcion(),
            Options.Create(new OpcionesClinica()), new RelojFijo(Lunes(8)));
    }

    private static DateTimeOffset Lunes(int hora, int minuto = 0) => new(2027, 1, 4, hora, minuto, 0, TimeSpan.FromHours(-5));

    private Task<CitaDto> Reservar(DateTimeOffset inicio, int minutos = 30, int medicoId = MedicoId) =>
        _servicio.ReservarAsync(new ReservarCitaDto(medicoId, 1, inicio, minutos, "Control"), default);

    [Fact]
    public async Task Reservar_GuardaLaCitaEnUtc()
    {
        var cita = await Reservar(Lunes(9));

        Assert.Equal(EstadoCita.Programada, cita.Estado);
        Assert.Equal(TimeSpan.Zero, cita.Inicio.Offset);
        Assert.Equal(Lunes(9), cita.Inicio);
        Assert.Equal(Lunes(9, 30), cita.Fin);
    }

    [Fact]
    public async Task Reservar_RechazaCitaSolapada()
    {
        await Reservar(Lunes(9), 60);

        await Assert.ThrowsAsync<ConflictoException>(() => Reservar(Lunes(9, 30)));
        Assert.Single(_base.Citas);
    }

    [Fact]
    public async Task Reservar_PermiteCitasConsecutivasYOtroMedico()
    {
        await Reservar(Lunes(9));
        await Reservar(Lunes(9, 30));
        await Reservar(Lunes(9), medicoId: 2);

        Assert.Equal(3, _base.Citas.Count);
    }

    [Fact]
    public async Task Reservar_RechazaElPasado() =>
        await Assert.ThrowsAsync<ReglaNegocioException>(() => Reservar(Lunes(8).AddDays(-7)));

    [Fact]
    public async Task Reservar_RechazaFueraDeHorario() =>
        await Assert.ThrowsAsync<ReglaNegocioException>(() => Reservar(Lunes(20)));

    [Fact]
    public async Task Reservar_RechazaMedicoInactivo()
    {
        _base.Medicos[0].Usuario.Activo = false;
        await Assert.ThrowsAsync<ReglaNegocioException>(() => Reservar(Lunes(9)));
    }

    [Fact]
    public async Task Reprogramar_NoSeSolapaConsigoMisma()
    {
        var cita = await Reservar(Lunes(9), 60);

        var movida = await _servicio.ReprogramarAsync(cita.Id, new ReprogramarCitaDto(Lunes(9, 30), 60), default);

        Assert.Equal(Lunes(9, 30), movida.Inicio);
    }

    [Fact]
    public async Task Reprogramar_RechazaUnEspacioOcupado()
    {
        await Reservar(Lunes(9));
        var segunda = await Reservar(Lunes(10));

        await Assert.ThrowsAsync<ConflictoException>(() =>
            _servicio.ReprogramarAsync(segunda.Id, new ReprogramarCitaDto(Lunes(9, 15), 30), default));
        Assert.Equal(Lunes(10), _base.Citas.Single(c => c.Id == segunda.Id).Inicio);
    }

    [Fact]
    public async Task Cancelar_LiberaElEspacio()
    {
        var cita = await Reservar(Lunes(9));

        var cancelada = await _servicio.CancelarAsync(cita.Id, new CancelarCitaDto("No puede asistir"), default);
        await Reservar(Lunes(9));

        Assert.Equal(EstadoCita.Cancelada, cancelada.Estado);
        Assert.Equal(2, _base.Citas.Count);
    }

    [Fact]
    public async Task Cancelar_NoSePuedeDosVeces()
    {
        var cita = await Reservar(Lunes(9));
        await _servicio.CancelarAsync(cita.Id, new CancelarCitaDto("Primera"), default);

        await Assert.ThrowsAsync<ConflictoException>(() =>
            _servicio.CancelarAsync(cita.Id, new CancelarCitaDto("Segunda"), default));
    }
}
