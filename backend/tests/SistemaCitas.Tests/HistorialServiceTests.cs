using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Servicios;
using static SistemaCitas.Tests.Momento;

namespace SistemaCitas.Tests;

/// <summary>Son las 10:00 del lunes. El paciente 1 tiene una cita a las 9:00 con el médico 1.</summary>
public class HistorialServiceTests
{
    private readonly BaseEnMemoria _base = new();
    private readonly Cita _cita;

    public HistorialServiceTests() => _cita = _base.ConCita(Lunes(9));

    private HistorialService Como(IUsuarioActual usuario) =>
        new(_base, _base, _base, _base, new AccesoPacientes(_base, usuario), new RelojFijo(Lunes(10)));

    private Task<EntradaHistorialDto> Registrar(int? citaId, int medicoId = 1, int pacienteId = 1, string? notas = null) =>
        Como(UsuarioFalso.Medico(medicoId)).CrearAsync(pacienteId, new CrearEntradaHistorialDto(citaId, " Gripe ", " Reposo ", notas), default);

    [Fact]
    public async Task Crear_ConCitaLaMarcaComoAtendida()
    {
        var entrada = await Registrar(_cita.Id, notas: "  ");

        Assert.Equal(EstadoCita.Atendida, _cita.Estado);
        Assert.Equal(("Gripe", "Reposo", null, "Médico 1"), (entrada.Diagnostico, entrada.Tratamiento, entrada.Notas, entrada.Medico));
        Assert.Equal(Lunes(10), entrada.RegistradaEn);
        Assert.Equal(1, _base.Guardados); // Entrada y estado, en el mismo guardado.
    }

    [Fact]
    public async Task Crear_SinCitaNoCambiaLaAgenda()
    {
        await Registrar(citaId: null);

        Assert.Equal(EstadoCita.Programada, _cita.Estado);
        Assert.Null(Assert.Single(_base.Entradas).CitaId);
    }

    [Theory]
    [InlineData(EstadoCita.Atendida)]
    [InlineData(EstadoCita.Cancelada)]
    public async Task Crear_RechazaUnaCitaCerrada(EstadoCita estado)
    {
        _base.ConCita(Lunes(8)); // Mantiene al paciente como suyo aunque la otra se cancele.
        _cita.Estado = estado;

        await Assert.ThrowsAsync<ConflictoException>(() => Registrar(_cita.Id));
        Assert.Empty(_base.Entradas);
    }

    [Fact]
    public async Task Crear_RechazaUnaCitaQueAunNoEmpieza()
    {
        var futura = _base.ConCita(Lunes(10, 15));

        await Assert.ThrowsAsync<ReglaNegocioException>(() => Registrar(futura.Id));
        Assert.Equal(EstadoCita.Programada, futura.Estado);
        await Registrar(_base.ConCita(Lunes(10)).Id); // El límite: empieza justo ahora.
    }

    [Fact]
    public async Task Crear_RechazaUnaCitaDeOtroPacienteOMedicoOInexistente()
    {
        var deOtroPaciente = _base.ConCita(Lunes(8), pacienteId: 2);
        var deOtroMedico = _base.ConCita(Lunes(8), medicoId: 2);

        await Assert.ThrowsAsync<ReglaNegocioException>(() => Registrar(deOtroPaciente.Id));
        await Assert.ThrowsAsync<ReglaNegocioException>(() => Registrar(deOtroMedico.Id));
        await Assert.ThrowsAsync<ReglaNegocioException>(() => Registrar(citaId: 99));
        Assert.Empty(_base.Entradas);
    }

    [Fact]
    public async Task UnMedicoNoLeeNiEscribeElHistorialDeUnPacienteAjeno()
    {
        await Assert.ThrowsAsync<AccesoDenegadoException>(() => Registrar(null, medicoId: 2));
        await Assert.ThrowsAsync<AccesoDenegadoException>(() => Como(UsuarioFalso.Medico(2)).ListarAsync(1, default));
        Assert.Empty(_base.Entradas);
    }

    [Fact]
    public async Task Listar_DevuelveSoloLasEntradasDelPaciente()
    {
        _base.ConCita(Lunes(8), pacienteId: 2);
        await Registrar(null);
        await Registrar(null, pacienteId: 2);

        Assert.Equal([1], (await Como(UsuarioFalso.Medico(1)).ListarAsync(1, default)).Select(e => e.PacienteId));
    }

    [Fact]
    public async Task Listar_RechazaUnPacienteInexistente() =>
        await Assert.ThrowsAsync<NoEncontradoException>(() => Como(new UsuarioFalso()).ListarAsync(99, default));
}
