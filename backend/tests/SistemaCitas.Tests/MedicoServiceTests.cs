using Microsoft.AspNetCore.Identity;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Servicios;
using static SistemaCitas.Tests.Momento;

namespace SistemaCitas.Tests;

/// <summary>Disponibilidad, horarios y activación. Los médicos de prueba atienden el lunes de 8:00 a 12:00.</summary>
public class MedicoServiceTests
{
    private readonly BaseEnMemoria _base = new();
    private readonly RelojFijo _reloj = new(Lunes(6));
    private readonly PasswordHasher<Usuario> _hasher = new();
    private readonly MedicoService _servicio;

    public MedicoServiceTests() => _servicio = new MedicoService(_base, _base, _base, _base, _hasher, Clinica, _reloj);

    private async Task<List<string>> HorasLibres(int duracion, int? excluir = null, DateOnly? fecha = null) =>
        (await _servicio.DisponibilidadAsync(1, fecha ?? FechaLunes, duracion, excluir, default))
            .Select(e => e.Inicio.ToOffset(Guayaquil).ToString("HH:mm")).ToList();

    private Task<List<BloqueHorarioDto>> GuardarHorario(params (int Dia, string Desde, string Hasta)[] bloques) =>
        _servicio.GuardarHorariosAsync(1, new GuardarHorariosDto(bloques
            .Select(b => new BloqueHorarioDto(b.Dia, TimeOnly.Parse(b.Desde), TimeOnly.Parse(b.Hasta))).ToList()), default);

    // ---------- Disponibilidad ----------

    [Fact]
    public async Task Disponibilidad_UnDiaLibreOfreceTodoElBloque()
    {
        Assert.Equal(["08:00", "08:15", "08:30", "08:45", "09:00", "09:15", "09:30", "09:45", "10:00"], await HorasLibres(120));
        Assert.Equal(16, (await HorasLibres(15)).Count); // 4 horas en cuartos de hora
    }

    [Fact]
    public async Task Disponibilidad_QuitaLoQueSeSolapaYConservaLosBordes()
    {
        _base.ConCita(Lunes(9), 60);
        _base.ConCita(Lunes(11), 60, estado: EstadoCita.Cancelada); // No ocupa.
        _base.ConCita(Lunes(8), 60, medicoId: 2);                   // Es de otro médico.

        Assert.Equal(["08:00", "10:00", "10:15", "10:30", "10:45", "11:00"], await HorasLibres(60));
    }

    [Fact]
    public async Task Disponibilidad_AlReprogramarNoCuentaLaPropiaCita()
    {
        var cita = _base.ConCita(Lunes(8), 120);
        _base.ConCita(Lunes(10), 120);

        Assert.Empty(await HorasLibres(120));
        Assert.Equal(["08:00"], await HorasLibres(120, excluir: cita.Id));
    }

    [Fact]
    public async Task Disponibilidad_NoOfreceHorasPasadas()
    {
        _reloj.Ahora = Lunes(11, 15);
        Assert.Equal(["11:30"], await HorasLibres(30));
    }

    [Fact]
    public async Task Disponibilidad_VaciaSiNoAtiendeEseDiaOEstaInactivo()
    {
        Assert.Empty(await HorasLibres(30, fecha: FechaLunes.AddDays(1)));
        _base.Medicos[0].Usuario.Activo = false;
        Assert.Empty(await HorasLibres(30));
    }

    [Fact]
    public async Task Disponibilidad_RechazaDuracionInvalidaYMedicoInexistente()
    {
        await Assert.ThrowsAsync<ReglaNegocioException>(() => HorasLibres(20));
        await Assert.ThrowsAsync<NoEncontradoException>(() => _servicio.DisponibilidadAsync(99, FechaLunes, 30, null, default));
    }

    // ---------- Horarios ----------

    [Fact]
    public async Task GuardarHorarios_ReemplazaLaSemanaYLaDevuelveOrdenada()
    {
        var guardados = await GuardarHorario((3, "14:00", "16:00"), (3, "08:00", "10:00"), (1, "09:00", "11:00"));

        Assert.Equal([(1, "09:00"), (3, "08:00"), (3, "14:00")], guardados.Select(b => (b.Dia!.Value, b.HoraInicio!.Value.ToString("HH:mm"))));
        Assert.Equal(3, (await _servicio.ObtenerHorariosAsync(1, default)).Count);
        Assert.Equal([1], _base.Bloqueos); // Nadie puede reservar mientras cambia el horario.
    }

    [Fact]
    public async Task GuardarHorarios_NoDejaCitasFuturasFuera()
    {
        _base.ConCita(Lunes(11), 60);

        await Assert.ThrowsAsync<ConflictoException>(() => GuardarHorario((1, "08:00", "11:45")));
        Assert.Equal(new TimeOnly(12, 0), _base.Medicos[0].Horarios.Single().HoraFin);
        await GuardarHorario((1, "11:00", "12:00")); // Cabe justo.
    }

    [Fact]
    public async Task GuardarHorarios_IgnoraCitasPasadasYCanceladas()
    {
        _base.ConCita(Lunes(9).AddDays(-7));
        _base.ConCita(Lunes(9), estado: EstadoCita.Cancelada);

        Assert.Empty(await GuardarHorario());
    }

    /// <summary>
    /// Con un bloque desde las 8:10, la interfaz ofrecería las 8:10, 8:25… y al reservar
    /// la API las rechazaría, porque las citas empiezan en múltiplos de 15 minutos.
    /// </summary>
    [Theory]
    [InlineData("08:10", "12:00")]
    [InlineData("08:00", "11:50")]
    [InlineData("08:00:30", "12:00")]
    public async Task GuardarHorarios_RechazaHorasQueNoSePodrianReservar(string desde, string hasta) =>
        await Assert.ThrowsAsync<ReglaNegocioException>(() => GuardarHorario((1, desde, hasta)));

    // ---------- Crear y actualizar ----------

    [Fact]
    public async Task Crear_GuardaElHashYNormalizaLosDatos()
    {
        var creado = await _servicio.CrearAsync(
            new CrearMedicoDto(" Dra. Nueva ", " Nueva@Example.COM ", "clave-de-prueba", " Pediatría ", " R-9 "), default);

        var usuario = _base.Medicos.Single(m => m.Id == creado.Id).Usuario;
        Assert.Equal(("Dra. Nueva", "nueva@example.com", "Pediatría", "R-9"),
            (creado.NombreCompleto, creado.Correo, creado.Especialidad, creado.RegistroProfesional));
        Assert.Equal(2, usuario.RolId);
        Assert.DoesNotContain("clave-de-prueba", usuario.HashContrasena);
        Assert.NotEqual(PasswordVerificationResult.Failed, _hasher.VerifyHashedPassword(usuario, usuario.HashContrasena, "clave-de-prueba"));
    }

    private Task<MedicoDto> Actualizar(bool activo) =>
        _servicio.ActualizarAsync(1, new ActualizarMedicoDto("Otro nombre", "General", "T-1", activo), default);

    [Fact]
    public async Task Desactivar_RechazaSiTieneCitasFuturas()
    {
        var cita = _base.ConCita(Lunes(9));

        await Assert.ThrowsAsync<ConflictoException>(() => Actualizar(activo: false));
        Assert.True(_base.Medicos[0].Usuario.Activo);
        Assert.Equal("Médico 1", _base.Medicos[0].Usuario.NombreCompleto); // No guarda la mitad de los cambios.

        cita.Estado = EstadoCita.Cancelada;
        Assert.False((await Actualizar(activo: false)).Activo);
    }

    [Fact]
    public async Task Actualizar_PermiteEditarDatosAunqueTengaCitas()
    {
        _base.ConCita(Lunes(9));
        Assert.Equal("Otro nombre", (await Actualizar(activo: true)).NombreCompleto);
    }

    [Fact]
    public async Task Obtener_RechazaUnMedicoInexistente() =>
        await Assert.ThrowsAsync<NoEncontradoException>(() => _servicio.ObtenerAsync(99, default));
}
