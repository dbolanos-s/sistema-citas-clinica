using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using SistemaCitas.Api.Datos;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Servicios;

namespace SistemaCitas.Tests.Integracion;

/// <summary>Ayudas comunes: crear datos ficticios únicos e iniciar sesión con cada rol.</summary>
[Collection(ColeccionSql.Nombre)]
public abstract class PruebaDeApi(ServidorSql servidor)
{
    protected const string Contrasena = "clave-de-prueba";
    private const int Administrador = 1, RolMedico = 2, Recepcion = 3; // Ids fijos de la migración.
    private static int _contador;

    protected ServidorSql Servidor { get; } = servidor;
    protected ApiDePrueba Api => Servidor.Api;

    protected static int Siguiente() => Interlocked.Increment(ref _contador);

    /// <summary>Hora local de Guayaquil de un lunes, a varias semanas de hoy. Cada médico de prueba atiende de 8 a 12.</summary>
    protected static DateTimeOffset Lunes(int hora, int minuto = 0, int semanas = 3)
    {
        var hoy = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)).Date;
        var lunes = hoy.AddDays(((int)DayOfWeek.Monday - (int)hoy.DayOfWeek + 7) % 7 + semanas * 7);
        return new DateTimeOffset(lunes.AddHours(hora).AddMinutes(minuto), TimeSpan.FromHours(-5));
    }

    // ---------- Datos ----------

    protected Task<T> GuardarAsync<T>(T entidad) where T : class => Api.ConBaseAsync(async db =>
    {
        db.Add(entidad);
        await db.SaveChangesAsync();
        return entidad;
    });

    protected static Usuario NuevoUsuario(int rolId)
    {
        var n = Siguiente();
        var usuario = new Usuario { NombreCompleto = $"Usuario {n}", Correo = $"usuario{n}@example.com", RolId = rolId };
        usuario.HashContrasena = new PasswordHasher<Usuario>().HashPassword(usuario, Contrasena);
        return usuario;
    }

    protected Task<Medico> CrearMedicoAsync() => GuardarAsync(new Medico
    {
        Usuario = NuevoUsuario(RolMedico),
        Especialidad = "General",
        RegistroProfesional = $"INT-{Siguiente()}",
        Horarios = [new() { Dia = DayOfWeek.Monday, HoraInicio = new(8, 0), HoraFin = new(12, 0) }]
    });

    protected Task<Paciente> CrearPacienteAsync() => GuardarAsync(new Paciente
    {
        Cedula = $"98{Siguiente():00000000}", Nombres = "Paciente", Apellidos = "De Prueba",
        FechaNacimiento = new(1990, 1, 1), Telefono = "0000000000"
    });

    /// <summary>Escribe la cita directamente en la base. Permite crear citas en el pasado, que la API no acepta.</summary>
    protected async Task<Cita> CrearCitaAsync(
        Medico medico, Paciente paciente, DateTimeOffset inicio, EstadoCita estado = EstadoCita.Programada) =>
        await GuardarAsync(new Cita
        {
            MedicoId = medico.Id, PacienteId = paciente.Id, Inicio = inicio.ToUniversalTime(), Fin = inicio.ToUniversalTime().AddMinutes(30),
            Motivo = "Prueba", Estado = estado, CreadaPorId = medico.UsuarioId, CreadaEn = DateTimeOffset.UtcNow
        });

    // ---------- Sesiones ----------

    protected async Task<HttpClient> ComoAdministradorAsync() => await ComoAsync(await GuardarAsync(NuevoUsuario(Administrador)));
    protected async Task<HttpClient> ComoRecepcionAsync() => await ComoAsync(await GuardarAsync(NuevoUsuario(Recepcion)));
    protected Task<HttpClient> ComoAsync(Medico medico) => ComoAsync(medico.Usuario);

    protected async Task<HttpClient> ComoAsync(Usuario usuario) => ConToken((await CrearSesionAsync(usuario)).Token);

    /// <summary>
    /// Usa el servicio real para emitir el token, sin pasar por la ruta HTTP: esta admite 10
    /// intentos por minuto y las pruebas harían muchos más. La ruta se prueba en AutenticacionTests.
    /// </summary>
    protected async Task<SesionDto> CrearSesionAsync(Usuario usuario)
    {
        await using var alcance = Api.Services.CreateAsyncScope();
        return (await alcance.ServiceProvider.GetRequiredService<IAuthService>()
            .IniciarSesionAsync(new LoginDto(usuario.Correo, Contrasena), default))!;
    }

    protected HttpClient ConToken(string token)
    {
        var cliente = Api.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return cliente;
    }

    // ---------- Solicitudes ----------

    protected static object DatosDeCita(Medico m, Paciente p, DateTimeOffset inicio, int minutos = 30) =>
        new { medicoId = m.Id, pacienteId = p.Id, inicio, duracionMinutos = minutos, motivo = "Prueba" };

    protected static async Task<T> LeerAsync<T>(HttpResponseMessage respuesta) =>
        (await respuesta.Content.ReadFromJsonAsync<T>(Json))!;

    /// <summary>El campo "detail" de un error con formato ProblemDetails.</summary>
    protected static async Task<string?> DetalleAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        return (await LeerAsync<JsonElement>(respuesta)).TryGetProperty("detail", out var d) ? d.GetString() : null;
    }

    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };
}
