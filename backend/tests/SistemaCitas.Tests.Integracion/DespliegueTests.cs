using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SistemaCitas.Api.Datos;
using SistemaCitas.Api.Dominio;

namespace SistemaCitas.Tests.Integracion;

/// <summary>Lo que un despliegue necesita: salud, comandos de la base y datos personales fuera de los logs.</summary>
public class DespliegueTests(ServidorSql servidor) : PruebaDeApi(servidor)
{
    private const string ClaveUsuario = "Clave-De-Prueba-0123'";

    // ---------- Salud ----------

    [Fact]
    public async Task LaSaludEsPublicaYDistingueLaApiDeLaBase()
    {
        Assert.Equal((200, 200), await SaludAsync(Api));

        // Sin base, el proceso sigue vivo: reiniciarlo no arreglaría nada.
        await using var sinBase = new ApiDePrueba("Server=127.0.0.1,1;Database=x;User Id=sa;Password=x;Connect Timeout=1;ConnectRetryCount=0;TrustServerCertificate=True");
        Assert.Equal((200, 503), await SaludAsync(sinBase));
    }

    /// <summary>Un nombre mal escrito debe fallar al arrancar, no cuando alguien abra la agenda.</summary>
    [Theory]
    [InlineData("America/Guayakil")]
    [InlineData("SA Pacific Standard Time")] // Nombre de Windows: el navegador no lo entiende.
    public async Task NoArrancaConUnaZonaHorariaQueElNavegadorNoEntienda(string zona)
    {
        await using var api = new ApiDePrueba(Servidor.ConexionA("Integracion"), "Pruebas", ("Clinica:ZonaHoraria", zona));
        var error = Assert.Throws<OptionsValidationException>(() => api.CreateClient());
        Assert.Contains("IANA", error.Message);
    }

    [Fact]
    public async Task NoEstaListaSiFaltanMigraciones_YElComandoMigrarLoArregla()
    {
        await using var api = new ApiDePrueba(Servidor.ConexionA("SinMigrar"), "Pruebas", ("Seed:ContrasenaDemo", Contrasena));
        await Api.ConBaseAsync(db => db.Database.ExecuteSqlRawAsync("CREATE DATABASE SinMigrar"));
        Assert.Equal((200, 503), await SaludAsync(api));

        await Comandos.EjecutarAsync(api.Services, ["migrar"]);
        await Comandos.EjecutarAsync(api.Services, ["migrar"]); // Repetirlo no duplica nada.

        Assert.Equal((200, 200), await SaludAsync(api));
        Assert.Equal(5, await api.ConBaseAsync(db => db.Usuarios.CountAsync()));
    }

    private static async Task<(int Viva, int Lista)> SaludAsync(ApiDePrueba api)
    {
        using var cliente = api.CreateClient();
        var viva = await cliente.GetAsync("/salud/viva");
        var lista = await cliente.GetAsync("/salud/lista");
        Assert.Equal(["estado", "version"], (await LeerAsync<JsonElement>(lista)).EnumerateObject().Select(p => p.Name));
        return ((int)viva.StatusCode, (int)lista.StatusCode);
    }

    // ---------- Usuario con permisos mínimos ----------

    [Fact]
    public async Task ElUsuarioDeLaApiLeeYEscribePeroNoCambiaTablas()
    {
        await using (var migrador = new ApiDePrueba(Servidor.ConexionA("Permisos"), "Pruebas",
            ("Seed:ContrasenaDemo", Contrasena), ("UsuarioApi:Nombre", "api_prueba"), ("UsuarioApi:Contrasena", ClaveUsuario)))
        {
            await Comandos.EjecutarAsync(migrador.Services, ["migrar"]);
            await Comandos.EjecutarAsync(migrador.Services, ["migrar"]);
        }

        var conexion = new SqlConnectionStringBuilder(Servidor.ConexionA("Permisos")) { UserID = "api_prueba", Password = ClaveUsuario };
        await using var api = new ApiDePrueba(conexion.ConnectionString);
        Assert.Equal((200, 200), await SaludAsync(api));
        Assert.Equal(1, await api.ConBaseAsync(db => db.Pacientes.Where(p => p.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(p => p.Telefono, "1"))));

        var error = await Assert.ThrowsAsync<SqlException>(() => api.ConBaseAsync(db => db.Database.ExecuteSqlRawAsync("DROP TABLE EntradasHistorial")));
        Assert.Equal(3701, error.Number); // "No existe o no tienes permiso".
    }

    [Fact]
    public async Task NoSeMigraAUnaVersionQueNoExisteNiAntesDeLaPrimera()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Comandos.EjecutarAsync(Api.Services, ["migrar", "0"]));
        await Assert.ThrowsAsync<ArgumentException>(() => Comandos.EjecutarAsync(Api.Services, ["migrar", "Inventada"]));
    }

    // ---------- Demo pública ----------

    [Fact]
    public async Task Restablecer_DejaLosDatosDeFabrica_YSoloFuncionaEnUnaDemo()
    {
        var conexion = Servidor.ConexionA("Demo");
        await using var normal = new ApiDePrueba(conexion, "Pruebas", ("Seed:ContrasenaDemo", Contrasena));
        await Comandos.EjecutarAsync(normal.Services, ["migrar"]);
        await normal.ConBaseAsync(db => db.Pacientes.ExecuteUpdateAsync(s => s.SetProperty(p => p.Nombres, "Vandalizado")));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Comandos.EjecutarAsync(normal.Services, ["restablecer"]));

        // Sin contraseña no debe borrar: la demo quedaría sin usuarios.
        await using var incompleta = new ApiDePrueba(conexion, "Pruebas", ("Demo:Activa", "true"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Comandos.EjecutarAsync(incompleta.Services, ["restablecer"]));
        Assert.Equal(8, await normal.ConBaseAsync(db => db.Pacientes.CountAsync(p => p.Nombres == "Vandalizado")));

        await using var demo = new ApiDePrueba(conexion, "Pruebas", ("Demo:Activa", "true"), ("Seed:ContrasenaDemo", Contrasena));
        await Comandos.EjecutarAsync(demo.Services, ["restablecer"]);
        Assert.Equal((5, 8, 12, 0), await demo.ConBaseAsync(async db => (await db.Usuarios.CountAsync(), await db.Pacientes.CountAsync(),
            await db.Citas.CountAsync(), await db.Pacientes.CountAsync(p => p.Nombres == "Vandalizado"))));
    }

    /// <summary>Recorre las rutas reales de la API: si mañana se agrega una que escribe, también se comprueba.</summary>
    [Fact]
    public async Task EnLaDemo_SePuedeIngresarYMirarPeroNadieEscribe()
    {
        await using var demo = new ApiDePrueba(Servidor.ConexionA("Integracion"), "Pruebas", ("Demo:Activa", "true"));
        var medico = await CrearMedicoAsync();
        var administrador = await GuardarAsync(NuevoUsuario(1));
        var escrituras = Rutas.De(demo).Where(r => r.Metodo != "GET" && r.Ruta != "api/auth/login").ToList();
        Assert.NotEmpty(escrituras);

        using var anonimo = demo.CreateClient();
        var ingreso = await anonimo.PostAsJsonAsync("api/auth/login", new { correo = administrador.Correo, contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.OK, ingreso.StatusCode);

        foreach (var usuario in new[] { administrador, medico.Usuario }) // Entre los dos tienen permiso para todas.
        {
            using var cliente = demo.CreateClient();
            cliente.DefaultRequestHeaders.Authorization = new("Bearer", (await CrearSesionAsync(usuario)).Token);
            Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("api/medicos")).StatusCode);
            foreach (var (metodo, ruta) in escrituras)
            {
                var solicitud = new HttpRequestMessage(new HttpMethod(metodo), ruta.Replace("{id:int}", medico.Id.ToString())) { Content = JsonContent.Create(new { }) };
                var respuesta = await cliente.SendAsync(solicitud);
                Assert.True(respuesta.StatusCode == HttpStatusCode.Forbidden, $"{metodo} {ruta} respondió {respuesta.StatusCode}");
            }
        }
    }

    // ---------- Detrás de un proxy ----------

    [Fact]
    public async Task ElLimiteDeIngresoCuentaPorVisitante_YNoSeEsquivaInventandoUnaDireccion()
    {
        await using var api = new ApiDePrueba(Servidor.ConexionA("Integracion"), "Pruebas", ("Proxy:Saltos", "1"));
        await using var trasProxy = api.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddTransient<IStartupFilter, VieneDelProxy>()));
        using var cliente = trasProxy.CreateClient();

        // El proxy agrega la dirección real al final; lo anterior lo escribió el visitante.
        async Task<HttpStatusCode> IntentarAsync(string direcciones)
        {
            var solicitud = new HttpRequestMessage(HttpMethod.Post, "api/auth/login")
            {
                Content = JsonContent.Create(new { correo = "nadie@example.com", contrasena = "x" })
            };
            solicitud.Headers.Add("X-Forwarded-For", direcciones);
            return (await cliente.SendAsync(solicitud)).StatusCode;
        }

        for (var i = 1; i <= 10; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await IntentarAsync($"198.51.100.{i}, 203.0.113.7"));
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, await IntentarAsync("198.51.100.99, 203.0.113.7"));
        Assert.Equal(HttpStatusCode.Unauthorized, await IntentarAsync("203.0.113.8")); // Otro visitante no paga por él.
    }

    /// <summary>En las pruebas no hay red. Esto simula que la solicitud llega desde un contenedor vecino.</summary>
    private sealed class VieneDelProxy : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> siguiente) => app =>
        {
            app.Use((http, seguir) => { http.Connection.RemoteIpAddress = IPAddress.Parse("172.18.0.5"); return seguir(http); });
            siguiente(app);
        };
    }

    // ---------- Logs sin datos personales ----------

    [Fact]
    public async Task LosLogsNoContienenDatosPersonalesNiCredenciales()
    {
        var registro = new RegistroEnMemoria();
        await using var api = new ApiDePrueba(Servidor.ConexionA("Integracion"), "Pruebas", ("Logging:LogLevel:Default", "Information"));
        await using var conRegistro = api.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<ILoggerProvider>(registro)));
        using var cliente = conRegistro.CreateClient();
        var existente = await CrearPacienteAsync();
        using var admin = await ComoAdministradorAsync();
        var token = admin.DefaultRequestHeaders.Authorization!.Parameter!;

        await cliente.PostAsJsonAsync("api/auth/login", new { correo = "persona-privada@example.com", contrasena = "secreto-escrito" });
        cliente.DefaultRequestHeaders.Authorization = admin.DefaultRequestHeaders.Authorization;
        await cliente.GetAsync("api/pacientes?buscar=ApellidoBuscado");
        // SQL Server incluye el valor repetido en su error: es la fuga más fácil de pasar por alto.
        var duplicado = await cliente.PostAsJsonAsync("api/pacientes", new
        {
            cedula = existente.Cedula, nombres = "NombrePrivado", apellidos = "X", fechaNacimiento = "1990-01-01", telefono = "0000000000"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicado.StatusCode);

        var todo = string.Join('\n', registro.Lineas);
        Assert.Contains("POST api/pacientes respondió 409", todo); // Se registra lo necesario…
        Assert.Contains("POST api/auth/login respondió 401", todo);
        foreach (var privado in new[] { existente.Cedula, "ApellidoBuscado", "NombrePrivado", "persona-privada", "secreto-escrito", token })
        {
            Assert.DoesNotContain(privado, todo); // …y nada más.
        }
    }

    private sealed class RegistroEnMemoria : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lineas { get; } = new();
        public ILogger CreateLogger(string categoria) => this;
        public IDisposable? BeginScope<T>(T estado) where T : notnull => null;
        public bool IsEnabled(LogLevel nivel) => true;
        public void Log<T>(LogLevel nivel, EventId id, T estado, Exception? ex, Func<T, Exception?, string> formato) =>
            Lineas.Enqueue(formato(estado, ex) + ex);
        public void Dispose() { }
    }
}
