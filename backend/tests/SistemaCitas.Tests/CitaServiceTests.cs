using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Servicios;
using static SistemaCitas.Tests.Momento;

namespace SistemaCitas.Tests;

/// <summary>
/// El servicio real con repositorios en memoria y un reloj fijo. Que el bloqueo de SQL Server
/// funcione de verdad se comprueba en SistemaCitas.Tests.Integracion/ConcurrenciaTests.cs.
/// </summary>
public class CitaServiceTests
{
    private const int MedicoId = 1;
    private readonly BaseEnMemoria _base = new();
    private readonly RelojFijo _reloj = new(Lunes(8));
    private readonly CitaService _servicio;

    public CitaServiceTests() => _servicio = Como(UsuarioFalso.Recepcion);

    private CitaService Como(IUsuarioActual usuario) => new(_base, _base, _base, _base, usuario, Clinica, _reloj);

    private Task<CitaDto> Reservar(DateTimeOffset inicio, int minutos = 30, int medicoId = MedicoId, int pacienteId = 1) =>
        _servicio.ReservarAsync(new ReservarCitaDto(medicoId, pacienteId, inicio, minutos, "  Control  "), default);

    private Task<CitaDto> Reprogramar(int id, DateTimeOffset inicio, int minutos = 30) =>
        _servicio.ReprogramarAsync(id, new ReprogramarCitaDto(inicio, minutos), default);

    private Task<CitaDto> Cancelar(int id, string motivo = "No puede asistir") =>
        _servicio.CancelarAsync(id, new CancelarCitaDto(motivo), default);

    // ---------- Reservar ----------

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
    public async Task Reservar_RegistraQuienYCuandoLaCreo()
    {
        await Reservar(Lunes(9));

        var guardada = Assert.Single(_base.Citas);
        Assert.Equal(UsuarioFalso.Recepcion.Id, guardada.CreadaPorId);
        Assert.Equal(Lunes(8), guardada.CreadaEn);
        Assert.Equal("Control", guardada.Motivo);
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
    public async Task Reservar_RechazaUnaCitaQueEmpiezaEnEsteInstante()
    {
        await Assert.ThrowsAsync<ReglaNegocioException>(() => Reservar(Lunes(8)));
        await Reservar(Lunes(8, 15)); // La siguiente sí es válida.
    }

    [Fact]
    public async Task Reservar_RechazaFueraDeHorario() =>
        await Assert.ThrowsAsync<ReglaNegocioException>(() => Reservar(Lunes(20)));

    [Fact]
    public async Task Reservar_RechazaMedicoInactivo()
    {
        _base.Medicos[0].Usuario.Activo = false;
        await Assert.ThrowsAsync<ReglaNegocioException>(() => Reservar(Lunes(9)));
    }

    [Theory]
    [InlineData(9, 10, 30)] // no empieza en un múltiplo de 15
    [InlineData(9, 0, 20)]  // no dura un múltiplo de 15
    public async Task Reservar_RechazaUnIntervaloQueNoEsMultiploDe15(int hora, int minuto, int duracion) =>
        await Assert.ThrowsAsync<ReglaNegocioException>(() => Reservar(Lunes(hora, minuto), duracion));

    [Fact]
    public async Task Reservar_RechazaSegundosSueltos() =>
        await Assert.ThrowsAsync<ReglaNegocioException>(() => Reservar(Lunes(9).AddSeconds(1)));

    [Fact]
    public async Task Reservar_RechazaPacienteOMedicoInexistente()
    {
        await Assert.ThrowsAsync<NoEncontradoException>(() => Reservar(Lunes(9), pacienteId: 99));
        await Assert.ThrowsAsync<NoEncontradoException>(() => Reservar(Lunes(9), medicoId: 99));
        Assert.Empty(_base.Citas);
        Assert.Equal(0, _base.Guardados);
    }

    // ---------- Reprogramar ----------

    [Fact]
    public async Task Reprogramar_NoSeSolapaConsigoMisma()
    {
        var cita = await Reservar(Lunes(9), 60);

        var movida = await Reprogramar(cita.Id, Lunes(9, 30), 60);

        Assert.Equal(Lunes(9, 30), movida.Inicio);
        Assert.Equal(Lunes(10, 30), movida.Fin);
    }

    [Fact]
    public async Task Reprogramar_RechazaUnEspacioOcupado()
    {
        await Reservar(Lunes(9));
        var segunda = await Reservar(Lunes(10));

        await Assert.ThrowsAsync<ConflictoException>(() => Reprogramar(segunda.Id, Lunes(9, 15)));
        Assert.Equal(Lunes(10), _base.Citas.Single(c => c.Id == segunda.Id).Inicio);
    }

    [Fact]
    public async Task Reprogramar_AplicaLasMismasReglasQueReservar()
    {
        var cita = await Reservar(Lunes(9));

        await Assert.ThrowsAsync<ReglaNegocioException>(() => Reprogramar(cita.Id, Lunes(20)));              // fuera de horario
        await Assert.ThrowsAsync<ReglaNegocioException>(() => Reprogramar(cita.Id, Lunes(9).AddDays(-7)));   // pasado
        await Assert.ThrowsAsync<ReglaNegocioException>(() => Reprogramar(cita.Id, Lunes(10), 135));         // muy larga
        Assert.Equal(Lunes(9), _base.Citas.Single().Inicio);
    }

    // ---------- Cancelar ----------

    [Fact]
    public async Task Cancelar_LiberaElEspacio()
    {
        var cita = await Reservar(Lunes(9));

        var cancelada = await Cancelar(cita.Id, "  No puede asistir ");
        await Reservar(Lunes(9));

        Assert.Equal(EstadoCita.Cancelada, cancelada.Estado);
        Assert.Equal("No puede asistir", cancelada.MotivoCancelacion);
        Assert.Equal(2, _base.Citas.Count);
    }

    // ---------- Reprogramar y cancelar comparten estas reglas ----------

    [Theory]
    [InlineData(EstadoCita.Cancelada)]
    [InlineData(EstadoCita.Atendida)]
    public async Task Modificar_RechazaUnaCitaCerrada(EstadoCita estado)
    {
        var cita = _base.ConCita(Lunes(9), estado: estado);

        await Assert.ThrowsAsync<ConflictoException>(() => Cancelar(cita.Id));
        await Assert.ThrowsAsync<ConflictoException>(() => Reprogramar(cita.Id, Lunes(10)));
        Assert.Equal(0, _base.Guardados);
    }

    [Fact]
    public async Task Modificar_RechazaUnaCitaQueYaEmpezo()
    {
        var cita = _base.ConCita(Lunes(9));
        _reloj.Ahora = Lunes(9); // El límite: empieza justo ahora.

        await Assert.ThrowsAsync<ConflictoException>(() => Cancelar(cita.Id));
        await Assert.ThrowsAsync<ConflictoException>(() => Reprogramar(cita.Id, Lunes(10)));
    }

    [Fact]
    public async Task Modificar_RechazaUnaCitaInexistente()
    {
        await Assert.ThrowsAsync<NoEncontradoException>(() => Cancelar(99));
        await Assert.ThrowsAsync<NoEncontradoException>(() => Reprogramar(99, Lunes(9)));
    }

    [Fact]
    public async Task TodaModificacionBloqueaLaAgendaDelMedico()
    {
        var cita = await Reservar(Lunes(9), medicoId: 2);
        await Reprogramar(cita.Id, Lunes(10));
        await Cancelar(cita.Id);

        Assert.Equal([2, 2, 2], _base.Bloqueos);
    }

    // ---------- Consultar ----------

    [Fact]
    public async Task Listar_UnMedicoSoloRecibeSuAgendaAunquePidaOtra()
    {
        _base.ConCita(Lunes(9), medicoId: 1);
        _base.ConCita(Lunes(9), medicoId: 2);

        var lista = await Como(UsuarioFalso.Medico(1)).ListarAsync(Lunes(0), Lunes(23), medicoId: 2, null, default);

        Assert.Equal([1], lista.Select(c => c.MedicoId));
    }

    [Fact]
    public async Task Listar_RecepcionVeTodasOFiltra()
    {
        _base.ConCita(Lunes(9), medicoId: 1);
        _base.ConCita(Lunes(9), medicoId: 2);
        _base.ConCita(Lunes(10), medicoId: 2, estado: EstadoCita.Cancelada);

        Assert.Equal(3, (await _servicio.ListarAsync(Lunes(0), Lunes(23), null, null, default)).Count);
        Assert.Equal(2, (await _servicio.ListarAsync(Lunes(0), Lunes(23), 2, null, default)).Count);
        Assert.Single(await _servicio.ListarAsync(Lunes(0), Lunes(23), 2, EstadoCita.Cancelada, default));
    }

    [Fact]
    public async Task Listar_LimitaElRangoA92Dias()
    {
        await _servicio.ListarAsync(Lunes(0), Lunes(0).AddDays(92), null, null, default);

        await Assert.ThrowsAsync<ReglaNegocioException>(() => _servicio.ListarAsync(Lunes(0), Lunes(0).AddDays(92).AddTicks(1), null, null, default));
        await Assert.ThrowsAsync<ReglaNegocioException>(() => _servicio.ListarAsync(Lunes(0), Lunes(0), null, null, default));
    }

    [Fact]
    public async Task Obtener_UnMedicoNoDistingueUnaCitaAjenaDeUnaInexistente()
    {
        var ajena = _base.ConCita(Lunes(9), medicoId: 2);
        var medico1 = Como(UsuarioFalso.Medico(1));

        var errorAjena = await Assert.ThrowsAsync<AccesoDenegadoException>(() => medico1.ObtenerAsync(ajena.Id, default));
        var errorInexistente = await Assert.ThrowsAsync<AccesoDenegadoException>(() => medico1.ObtenerAsync(99, default));
        Assert.Equal(errorAjena.Message, errorInexistente.Message);
    }

    [Fact]
    public async Task Obtener_RecepcionRecibeNoEncontrado() =>
        await Assert.ThrowsAsync<NoEncontradoException>(() => _servicio.ObtenerAsync(99, default));

    [Fact]
    public async Task UnUsuarioConRolMedicoPeroSinPerfilNoVeNada()
    {
        _base.ConCita(Lunes(9));
        var sinPerfil = Como(UsuarioFalso.MedicoSinPerfil);

        await Assert.ThrowsAsync<AccesoDenegadoException>(() => sinPerfil.ListarAsync(Lunes(0), Lunes(23), null, null, default));
        await Assert.ThrowsAsync<AccesoDenegadoException>(() => sinPerfil.ObtenerAsync(1, default));
    }
}
