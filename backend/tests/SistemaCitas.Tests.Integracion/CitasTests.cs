using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;

namespace SistemaCitas.Tests.Integracion;

/// <summary>Reservar, reprogramar y cancelar, desde la solicitud HTTP hasta la fila en SQL Server.</summary>
public class CitasTests(ServidorSql servidor) : PruebaDeApi(servidor)
{
    [Fact]
    public async Task RecorridoCompleto_ReservarReprogramarYCancelar()
    {
        var (medico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        using var recepcion = await ComoRecepcionAsync();

        var reserva = await recepcion.PostAsJsonAsync("api/citas", DatosDeCita(medico, paciente, Lunes(9), 60));
        Assert.Equal(HttpStatusCode.Created, reserva.StatusCode);
        var cita = await recepcion.GetFromJsonAsync<CitaDto>(reserva.Headers.Location, Json); // La dirección devuelta funciona.
        Assert.Equal((Lunes(9), Lunes(10), EstadoCita.Programada), (cita!.Inicio, cita.Fin, cita.Estado));

        // Se corre 30 minutos: se solapa con su propia posición anterior, y es válido.
        var movida = await recepcion.PutAsJsonAsync($"api/citas/{cita.Id}/reprogramar", new { inicio = Lunes(9, 30), duracionMinutos = 60 });
        Assert.Equal(Lunes(9, 30), (await LeerAsync<CitaDto>(movida)).Inicio);
        Assert.DoesNotContain(Lunes(9, 30), await LibresAsync());

        var cancelada = await LeerAsync<CitaDto>(await recepcion.PostAsJsonAsync($"api/citas/{cita.Id}/cancelar", new { motivo = "Viaje" }));
        Assert.Equal((EstadoCita.Cancelada, "Viaje"), (cancelada.Estado, cancelada.MotivoCancelacion));
        Assert.Contains(Lunes(9, 30), await LibresAsync()); // El espacio vuelve a estar disponible…
        Assert.Equal(HttpStatusCode.Created, (await recepcion.PostAsJsonAsync("api/citas", DatosDeCita(medico, paciente, Lunes(9, 30), 60))).StatusCode); // …y se puede usar.

        async Task<IEnumerable<DateTimeOffset>> LibresAsync() => (await recepcion.GetFromJsonAsync<List<EspacioDto>>(
            $"api/medicos/{medico.Id}/disponibilidad?fecha={Lunes(9):yyyy-MM-dd}&duracion=60"))!.Select(e => e.Inicio);
    }

    [Fact]
    public async Task UnaReservaRechazadaExplicaElMotivoYNoGuardaNada()
    {
        var (medico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        await CrearCitaAsync(medico, paciente, Lunes(9));
        using var recepcion = await ComoRecepcionAsync();

        await Rechaza(HttpStatusCode.Conflict, "ya tiene una cita", DatosDeCita(medico, paciente, Lunes(9, 15)));
        await Rechaza(HttpStatusCode.UnprocessableEntity, "fuera del horario", DatosDeCita(medico, paciente, Lunes(11, 45)));
        await Rechaza(HttpStatusCode.UnprocessableEntity, "en el pasado", DatosDeCita(medico, paciente, Lunes(9, semanas: -3)));
        await Rechaza(HttpStatusCode.UnprocessableEntity, "múltiplo", DatosDeCita(medico, paciente, Lunes(10, 5)));
        await Rechaza(HttpStatusCode.NotFound, "paciente no existe", DatosDeCita(medico, new Paciente { Id = 999_999, Cedula = "", Nombres = "", Apellidos = "", Telefono = "" }, Lunes(10)));
        await Rechaza(HttpStatusCode.BadRequest, null, new { });

        Assert.Equal(1, await Api.ConBaseAsync(db => db.Citas.CountAsync(c => c.MedicoId == medico.Id)));

        async Task Rechaza(HttpStatusCode estado, string? texto, object datos)
        {
            var respuesta = await recepcion.PostAsJsonAsync("api/citas", datos);
            Assert.Equal(estado, respuesta.StatusCode);
            var detalle = await DetalleAsync(respuesta);
            if (texto is not null) Assert.Contains(texto, detalle);
        }
    }

    /// <summary>
    /// La regla del solape está escrita dos veces: en C# y en la consulta SQL. Las unitarias solo ven la
    /// primera. Aquí se comprueba que la segunda también acepta citas seguidas, sin huecos ni choques.
    /// </summary>
    [Fact]
    public async Task DosCitasPuedenSerConsecutivas()
    {
        var (medico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        await CrearCitaAsync(medico, paciente, Lunes(9)); // de 9:00 a 9:30
        using var recepcion = await ComoRecepcionAsync();

        foreach (var inicio in new[] { Lunes(8, 30), Lunes(9, 30) })
        {
            Assert.Equal(HttpStatusCode.Created, (await recepcion.PostAsJsonAsync("api/citas", DatosDeCita(medico, paciente, inicio))).StatusCode);
        }
    }

    [Fact]
    public async Task UnHorarioNoPuedeDejarCitasFueraNiUnMedicoConCitasDesactivarse()
    {
        var (medico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        await CrearCitaAsync(medico, paciente, Lunes(9));
        using var admin = await ComoAdministradorAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"api/medicos/{medico.Id}/horarios", new { bloques = Array.Empty<object>() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"api/medicos/{medico.Id}",
            new { nombreCompleto = "X", especialidad = "X", registroProfesional = medico.RegistroProfesional, activo = false })).StatusCode);

        // Lo rechazado no dejó cambios a medias.
        Assert.Equal((1, true), await Api.ConBaseAsync(async db =>
            (await db.HorariosAtencion.CountAsync(h => h.MedicoId == medico.Id), (await db.Usuarios.SingleAsync(u => u.Id == medico.UsuarioId)).Activo)));

        var nuevo = await admin.PutAsJsonAsync($"api/medicos/{medico.Id}/horarios",
            new { bloques = new[] { new { dia = 1, horaInicio = "09:00:00", horaFin = "10:00:00" }, new { dia = 5, horaInicio = "14:00:00", horaFin = "18:00:00" } } });
        Assert.Equal(HttpStatusCode.OK, nuevo.StatusCode);
        Assert.Equal(2, await Api.ConBaseAsync(db => db.HorariosAtencion.CountAsync(h => h.MedicoId == medico.Id))); // Reemplaza, no acumula.
    }
}

public class PacientesYMedicosTests(ServidorSql servidor) : PruebaDeApi(servidor)
{
    private static object Paciente(string cedula, string nombres = "Ana", byte[]? version = null) =>
        new { cedula, nombres, apellidos = "Prueba", fechaNacimiento = "1990-05-01", telefono = "0999999999", version };

    [Fact]
    public async Task Paciente_SeCreaSeEditaYSeBusca()
    {
        using var recepcion = await ComoRecepcionAsync();
        var cedula = $"97{Siguiente():00000000}";
        var creado = await LeerAsync<PacienteDto>(await recepcion.PostAsJsonAsync("api/pacientes", Paciente(cedula)));
        var editado = await recepcion.PutAsJsonAsync($"api/pacientes/{creado.Id}", Paciente(cedula, "Beatriz", creado.Version));
        Assert.Equal(HttpStatusCode.OK, editado.StatusCode);

        // La respuesta trae la versión nueva: se puede seguir editando sin volver a leer.
        var version = (await LeerAsync<PacienteDto>(editado)).Version;
        Assert.NotEqual(creado.Version, version);
        var otraVez = await recepcion.PutAsJsonAsync($"api/pacientes/{creado.Id}", Paciente(cedula, "Beatriz", version));
        Assert.Equal(HttpStatusCode.OK, otraVez.StatusCode);

        foreach (var texto in new[] { cedula, cedula[..9], $"{creado.Apellidos}" })
        {
            var pagina = await recepcion.GetFromJsonAsync<PaginaDto<PacienteDto>>($"api/pacientes?buscar={texto}&tamano=100");
            Assert.Contains(pagina!.Elementos, p => p.Id == creado.Id && p.Nombres == "Beatriz");
        }
        // % es un comodín en SQL: aquí debe buscarse como un carácter más.
        Assert.Equal(0, (await recepcion.GetFromJsonAsync<PaginaDto<PacienteDto>>("api/pacientes?buscar=%25"))!.Total);
    }

    [Fact]
    public async Task UnDatoDuplicadoResponde409EIndicaCual()
    {
        var (paciente, medico) = (await CrearPacienteAsync(), await CrearMedicoAsync());
        using var admin = await ComoAdministradorAsync();
        object Medico(string correo, string registro) =>
            new { nombreCompleto = "X", correo, contrasena = "0123456789", especialidad = "X", registroProfesional = registro };

        await Rechaza("cédula", "api/pacientes", Paciente(paciente.Cedula));
        await Rechaza("correo", "api/medicos", Medico(medico.Usuario.Correo, $"N-{Siguiente()}"));
        var correoLibre = $"libre{Siguiente()}@example.com";
        await Rechaza("registro profesional", "api/medicos", Medico(correoLibre, medico.RegistroProfesional));
        // Usuario y médico se guardan juntos: si falla uno, no queda un usuario suelto.
        Assert.False(await Api.ConBaseAsync(db => db.Usuarios.AnyAsync(u => u.Correo == correoLibre)));

        async Task Rechaza(string dato, string ruta, object cuerpo)
        {
            var respuesta = await admin.PostAsJsonAsync(ruta, cuerpo);
            Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
            Assert.Contains(dato, await DetalleAsync(respuesta));
        }
    }

    [Fact]
    public async Task UnMedicoNuevoPuedeIngresarYDesactivadoNoApareceParaReservar()
    {
        using var admin = await ComoAdministradorAsync();
        var correo = $"nueva{Siguiente()}@example.com";
        var medico = await LeerAsync<MedicoDto>(await admin.PostAsJsonAsync("api/medicos",
            new { nombreCompleto = "Dra. Nueva", correo, contrasena = Contrasena, especialidad = "X", registroProfesional = $"N-{Siguiente()}" }));
        Assert.NotNull(await CrearSesionAsync(new Usuario { NombreCompleto = "", Correo = correo }));

        await admin.PutAsJsonAsync($"api/medicos/{medico.Id}", new { medico.NombreCompleto, medico.Especialidad, medico.RegistroProfesional, activo = false });

        Assert.DoesNotContain(await admin.GetFromJsonAsync<List<MedicoDto>>("api/medicos") ?? [], m => m.Id == medico.Id);
        Assert.Contains(await admin.GetFromJsonAsync<List<MedicoDto>>("api/medicos?incluirInactivos=true") ?? [], m => m.Id == medico.Id);
    }

    /// <summary>Un dato absurdo es culpa de quien llama (4xx) o no devuelve nada, pero nunca es un error interno (500).</summary>
    [Theory]
    [InlineData("GET", "api/medicos/{0}/disponibilidad?fecha=9999-12-31", null)]
    [InlineData("GET", "api/medicos/{0}/disponibilidad?fecha=0001-01-01", null)]
    [InlineData("GET", "api/pacientes?pagina=100000&tamano=100", null)]
    [InlineData("GET", "api/citas?desde=0001-01-01T00:00:00Z&hasta=9999-12-31T00:00:00Z", null)]
    [InlineData("POST", "api/citas", """{"medicoId":{0},"pacienteId":1,"inicio":"9999-12-31T23:45:00Z","duracionMinutos":120,"motivo":"x"}""")]
    [InlineData("POST", "api/citas", """{"medicoId":{0},"pacienteId":1,"inicio":"no es una fecha","duracionMinutos":30,"motivo":"x"}""")]
    [InlineData("PUT", "api/medicos/{0}/horarios", """{"bloques":[null]}""")]
    [InlineData("PUT", "api/medicos/{0}/horarios", """{"bloques":null}""")]
    public async Task UnaEntradaExtremaNoProvocaUnErrorInterno(string metodo, string ruta, string? cuerpo)
    {
        var id = (await CrearMedicoAsync()).Id.ToString();
        using var admin = await ComoAdministradorAsync();
        var respuesta = await admin.SendAsync(new HttpRequestMessage(new HttpMethod(metodo), ruta.Replace("{0}", id))
        {
            Content = cuerpo is null ? null : new StringContent(cuerpo.Replace("{0}", id), System.Text.Encoding.UTF8, "application/json")
        });

        Assert.True((int)respuesta.StatusCode < 500, $"{metodo} {ruta} respondió {(int)respuesta.StatusCode}");
    }
}
