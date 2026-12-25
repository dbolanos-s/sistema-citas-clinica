using System.Net;
using System.Net.Http.Json;
using SistemaCitas.Api.Dtos;

namespace SistemaCitas.Tests.Integracion;

/// <summary>
/// Solicitudes que llegan a la vez. Solo se pueden probar contra una base real:
/// lo que las ordena es el bloqueo de SQL Server.
/// </summary>
public class ConcurrenciaTests(ServidorSql servidor) : PruebaDeApi(servidor)
{
    private static async Task<List<int>> ALaVez(IEnumerable<Task<HttpResponseMessage>> solicitudes) =>
        (await Task.WhenAll(solicitudes)).Select(r => (int)r.StatusCode).Order().ToList();

    /// <summary>
    /// Las ocho citas se solapan, pero empiezan a cuatro horas distintas. El índice único solo
    /// detecta inicios iguales: si faltara el bloqueo de la agenda, entraría más de una.
    /// </summary>
    [Fact]
    public async Task OchoReservasSolapadasALaVez_SoloEntraUna()
    {
        var (medico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        using var recepcion = await ComoRecepcionAsync();

        for (var ronda = 0; ronda < 10; ronda++)
        {
            var estados = await ALaVez(Enumerable.Range(0, 8).Select(i =>
                recepcion.PostAsJsonAsync("api/citas", DatosDeCita(medico, paciente, Lunes(9, i % 4 * 15, semanas: 3 + ronda), 60))));

            Assert.Equal([201, .. Enumerable.Repeat(409, 7)], estados);
        }
    }

    [Fact]
    public async Task DosCitasSeMuevenALaVezAlMismoHueco_SoloUnaLoConsigue()
    {
        var (medico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        using var recepcion = await ComoRecepcionAsync();

        for (var ronda = 0; ronda < 5; ronda++)
        {
            var semanas = 3 + ronda;
            var citas = new[] { await CrearCitaAsync(medico, paciente, Lunes(8, 0, semanas)), await CrearCitaAsync(medico, paciente, Lunes(9, 0, semanas)) };
            var estados = await ALaVez(citas.Select((c, i) => recepcion.PutAsJsonAsync(
                $"api/citas/{c.Id}/reprogramar", new { inicio = Lunes(11, i * 15, semanas), duracionMinutos = 30 })));

            Assert.Equal([200, 409], estados);
        }
    }

    [Fact]
    public async Task ReservasConMedicosDistintosNoSeEstorban()
    {
        var paciente = await CrearPacienteAsync();
        var medicos = new List<SistemaCitas.Api.Dominio.Medico>();
        for (var i = 0; i < 8; i++) medicos.Add(await CrearMedicoAsync());
        using var recepcion = await ComoRecepcionAsync();

        Assert.Equal(Enumerable.Repeat(201, 8), await ALaVez(medicos.Select(m => recepcion.PostAsJsonAsync("api/citas", DatosDeCita(m, paciente, Lunes(9))))));
    }

    [Fact]
    public async Task RegistrarDosVecesLaMismaAtencionALaVez_GuardaUna()
    {
        var (medico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        var cita = await CrearCitaAsync(medico, paciente, DateTimeOffset.UtcNow.AddDays(-1));
        using var cliente = await ComoAsync(medico);
        var ruta = $"api/pacientes/{paciente.Id}/historial";

        var estados = await ALaVez(Enumerable.Range(0, 4).Select(_ =>
            cliente.PostAsJsonAsync(ruta, new { citaId = cita.Id, diagnostico = "x", tratamiento = "x" })));

        Assert.Equal([201, 409, 409, 409], estados);
        Assert.Single((await cliente.GetFromJsonAsync<List<EntradaHistorialDto>>(ruta))!);
    }

    [Fact]
    public async Task CrearElMismoPacienteALaVez_GuardaUno()
    {
        using var recepcion = await ComoRecepcionAsync();
        var datos = new { cedula = $"96{Siguiente():00000000}", nombres = "A", apellidos = "B", fechaNacimiento = "1990-01-01", telefono = "0000000" };

        Assert.Equal([201, 409, 409, 409], await ALaVez(Enumerable.Range(0, 4).Select(_ => recepcion.PostAsJsonAsync("api/pacientes", datos))));
        Assert.Equal(HttpStatusCode.OK, (await recepcion.GetAsync($"api/pacientes?buscar={datos.cedula}")).StatusCode);
    }

    /// <summary>Todas parten de los mismos datos. Sin la versión entrarían las cuatro y se perderían tres cambios sin aviso.</summary>
    [Fact]
    public async Task EditarElMismoPacienteALaVez_SoloGuardaUna()
    {
        var id = (await CrearPacienteAsync()).Id;
        using var recepcion = await ComoRecepcionAsync();

        for (var ronda = 0; ronda < 5; ronda++)
        {
            var leido = (await recepcion.GetFromJsonAsync<PacienteDto>($"api/pacientes/{id}"))!;
            Assert.Equal([200, 409, 409, 409], await ALaVez(Enumerable.Range(0, 4).Select(i =>
                recepcion.PutAsJsonAsync($"api/pacientes/{id}", leido with { Nombres = $"Ronda {ronda} edición {i}" }))));
        }
    }

    [Fact]
    public async Task EditarConDatosViejos_AvisaYNoPisaElCambioDeOtraPersona()
    {
        var id = (await CrearPacienteAsync()).Id;
        using var recepcion = await ComoRecepcionAsync();
        var leido = (await recepcion.GetFromJsonAsync<PacienteDto>($"api/pacientes/{id}"))!;
        (await recepcion.PutAsJsonAsync($"api/pacientes/{id}", leido with { Telefono = "1111111" })).EnsureSuccessStatusCode();

        var tarde = await recepcion.PutAsJsonAsync($"api/pacientes/{id}", leido with { Correo = "tarde@example.com" });
        var sinVersion = await recepcion.PutAsJsonAsync($"api/pacientes/{id}", leido with { Version = null! });

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity), (tarde.StatusCode, sinVersion.StatusCode));
        Assert.Contains("Otra persona", await tarde.Content.ReadAsStringAsync());
        var guardado = (await recepcion.GetFromJsonAsync<PacienteDto>($"api/pacientes/{id}"))!;
        Assert.Equal(("1111111", leido.Correo), (guardado.Telefono, guardado.Correo));
    }
}
