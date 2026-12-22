using System.Net;
using System.Net.Http.Json;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;

namespace SistemaCitas.Tests.Integracion;

public class HistorialTests(ServidorSql servidor) : PruebaDeApi(servidor)
{
    private static readonly DateTimeOffset Ayer = DateTimeOffset.UtcNow.AddDays(-1);

    private static object Entrada(int? citaId = null, string diagnostico = "Gripe") =>
        new { citaId, diagnostico, tratamiento = "Reposo", notas = (string?)null };

    [Fact]
    public async Task RegistrarLaAtencionGuardaLaEntradaYMarcaLaCita()
    {
        var (medico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        var cita = await CrearCitaAsync(medico, paciente, Ayer);
        using var cliente = await ComoAsync(medico);
        var ruta = $"api/pacientes/{paciente.Id}/historial";

        Assert.Equal(HttpStatusCode.Created, (await cliente.PostAsJsonAsync(ruta, Entrada(cita.Id))).StatusCode);
        Assert.Equal(EstadoCita.Atendida, (await cliente.GetFromJsonAsync<CitaDto>($"api/citas/{cita.Id}", Json))!.Estado);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PostAsJsonAsync(ruta, Entrada(cita.Id))).StatusCode); // No se registra dos veces.

        await cliente.PostAsJsonAsync(ruta, Entrada(diagnostico: "Control"));
        var respuesta = await cliente.GetAsync(ruta);
        Assert.True(respuesta.Headers.CacheControl!.NoStore); // El navegador no debe guardar datos clínicos.
        Assert.Equal(["Control", "Gripe"], (await LeerAsync<List<EntradaHistorialDto>>(respuesta)).Select(e => e.Diagnostico)); // La más reciente, primero.
    }

    [Fact]
    public async Task UnMedicoSinCitaVigenteConElPacienteNoLeeNiEscribe()
    {
        var (tratante, otro, paciente) = (await CrearMedicoAsync(), await CrearMedicoAsync(), await CrearPacienteAsync());
        await CrearCitaAsync(tratante, paciente, Ayer);
        await CrearCitaAsync(otro, paciente, Ayer, EstadoCita.Cancelada); // Una cita cancelada no da acceso.
        using var cliente = await ComoAsync(otro);
        var ruta = $"api/pacientes/{paciente.Id}/historial";

        Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync(ruta)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cliente.PostAsJsonAsync(ruta, Entrada())).StatusCode);

        using var delTratante = await ComoAsync(tratante);
        Assert.Empty((await delTratante.GetFromJsonAsync<List<EntradaHistorialDto>>(ruta))!);
    }

    [Fact]
    public async Task NoSeRegistraLaAtencionDeUnaCitaFuturaNiDeOtroMedico()
    {
        var (medico, otro, paciente) = (await CrearMedicoAsync(), await CrearMedicoAsync(), await CrearPacienteAsync());
        var futura = await CrearCitaAsync(medico, paciente, Lunes(9));
        var ajena = await CrearCitaAsync(otro, paciente, Ayer);
        using var cliente = await ComoAsync(medico);

        foreach (var cita in new[] { futura, ajena })
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity,
                (await cliente.PostAsJsonAsync($"api/pacientes/{paciente.Id}/historial", Entrada(cita.Id))).StatusCode);
        }
    }
}
