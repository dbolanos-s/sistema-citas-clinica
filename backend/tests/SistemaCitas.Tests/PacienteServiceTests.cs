using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Servicios;
using static SistemaCitas.Tests.Momento;

namespace SistemaCitas.Tests;

public class PacienteServiceTests
{
    private readonly BaseEnMemoria _base = new();
    private readonly RelojFijo _reloj = new(Lunes(8));

    private PacienteService Como(IUsuarioActual usuario) =>
        new(_base, _base, new AccesoPacientes(_base, usuario), usuario, Clinica, _reloj);

    private static GuardarPacienteDto Datos(DateOnly? nacimiento = null, string? correo = null, byte[]? version = null) =>
        new("9900000077", " Ana ", " Prueba ", nacimiento ?? new DateOnly(1990, 5, 1), " 0000000 ", correo, version);

    [Fact]
    public async Task Crear_LimpiaEspaciosYConvierteElCorreoVacioEnNulo()
    {
        var p = await Como(UsuarioFalso.Recepcion).CrearAsync(Datos(correo: "  "), default);

        Assert.Equal(("Ana", "Prueba", "0000000", null), (p.Nombres, p.Apellidos, p.Telefono, p.Correo));
        Assert.Equal(1, _base.Guardados);
    }

    [Fact]
    public async Task Nacimiento_AceptaHoyYRechazaManana()
    {
        var servicio = Como(UsuarioFalso.Recepcion);
        await servicio.CrearAsync(Datos(FechaLunes), default);
        await Assert.ThrowsAsync<ReglaNegocioException>(() => servicio.CrearAsync(Datos(FechaLunes.AddDays(1)), default));
    }

    /// <summary>A las 20:00 en Guayaquil ya es mañana en UTC. "Hoy" debe ser el día de la clínica.</summary>
    [Fact]
    public async Task Nacimiento_UsaElDiaDeLaClinicaYNoElDeUtc()
    {
        _reloj.Ahora = Lunes(20);
        await Assert.ThrowsAsync<ReglaNegocioException>(() =>
            Como(UsuarioFalso.Recepcion).CrearAsync(Datos(FechaLunes.AddDays(1)), default));
    }

    [Fact]
    public async Task Nacimiento_AdmiteHasta130Anios()
    {
        var servicio = Como(UsuarioFalso.Recepcion);
        await servicio.CrearAsync(Datos(FechaLunes.AddYears(-130)), default);
        await Assert.ThrowsAsync<ReglaNegocioException>(() => servicio.CrearAsync(Datos(FechaLunes.AddYears(-130).AddDays(-1)), default));
    }

    [Fact]
    public async Task Actualizar_CambiaLosDatosYRechazaUnoInexistente()
    {
        var servicio = Como(UsuarioFalso.Recepcion);
        Assert.Equal("9900000077", (await servicio.ActualizarAsync(1, Datos(version: [1]), default)).Cedula);
        await Assert.ThrowsAsync<NoEncontradoException>(() => servicio.ActualizarAsync(99, Datos(version: [1]), default));
    }

    [Fact]
    public async Task Actualizar_ExigeLaVersionQueSeLeyo()
    {
        var servicio = Como(UsuarioFalso.Recepcion);
        await servicio.ActualizarAsync(1, Datos(version: [7]), default);
        Assert.Equal([7], _base.VersionExigida!);

        // Sin versión no hay forma de saber si se pisa el cambio de otra persona: no se guarda nada.
        await Assert.ThrowsAsync<ReglaNegocioException>(() => servicio.ActualizarAsync(1, Datos(), default));
        Assert.Equal(1, _base.Guardados);
    }

    [Fact]
    public async Task Buscar_SoloFiltraPorMedicoCuandoBuscaUnMedico()
    {
        await Como(UsuarioFalso.Recepcion).BuscarAsync("ana", 1, 10, default);
        Assert.Null(_base.FiltroMedico);
        await Como(UsuarioFalso.Medico(2)).BuscarAsync("ana", 1, 10, default);
        Assert.Equal(2, _base.FiltroMedico);
        await Assert.ThrowsAsync<AccesoDenegadoException>(() => Como(UsuarioFalso.MedicoSinPerfil).BuscarAsync("ana", 1, 10, default));
    }

    // ---------- Un médico solo accede a sus pacientes ----------

    [Fact]
    public async Task Medico_AccedeSoloAPacientesConCitaVigente()
    {
        var medico = Como(UsuarioFalso.Medico(1));
        var cita = _base.ConCita(Lunes(9), medicoId: 1, pacienteId: 1);
        _base.ConCita(Lunes(9), medicoId: 2, pacienteId: 2);

        Assert.Equal(1, (await medico.ObtenerAsync(1, default)).Id);
        await Assert.ThrowsAsync<AccesoDenegadoException>(() => medico.ObtenerAsync(2, default));

        cita.Estado = EstadoCita.Cancelada; // Si se cancela la única cita, pierde el acceso.
        await Assert.ThrowsAsync<AccesoDenegadoException>(() => medico.ObtenerAsync(1, default));
    }

    [Fact]
    public async Task Medico_NoPuedeAveriguarQuePacientesExisten()
    {
        var medico = Como(UsuarioFalso.Medico(1));
        var ajeno = await Assert.ThrowsAsync<AccesoDenegadoException>(() => medico.ObtenerAsync(2, default));
        var inexistente = await Assert.ThrowsAsync<AccesoDenegadoException>(() => medico.ObtenerAsync(99, default));
        Assert.Equal(ajeno.Message, inexistente.Message);
    }
}
