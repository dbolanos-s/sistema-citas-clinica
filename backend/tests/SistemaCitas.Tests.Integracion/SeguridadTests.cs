using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;

namespace SistemaCitas.Tests.Integracion;

/// <summary>¿Quién eres? Todo lo que falle aquí responde 401.</summary>
public class AutenticacionTests(ServidorSql servidor) : PruebaDeApi(servidor)
{
    private const string Mensaje = "Correo o contraseña incorrectos.";

    [Fact]
    public async Task SinToken_TodasLasRutasResponden401SalvoElIngreso()
    {
        using var cliente = Api.CreateClient();
        foreach (var (metodo, ruta) in Rutas.De(Api).Where(r => r.Ruta != "api/auth/login"))
        {
            var respuesta = await cliente.SendAsync(new HttpRequestMessage(new HttpMethod(metodo), ruta.Replace("{id:int}", "1")));
            Assert.True(respuesta.StatusCode == HttpStatusCode.Unauthorized, $"{metodo} {ruta} respondió {respuesta.StatusCode}");
            await DetalleAsync(respuesta); // También comprueba que el error sea ProblemDetails.
        }
    }

    [Fact]
    public async Task UnTokenManipuladoVencidoODeOtroEmisorNoSirve()
    {
        var usuario = await GuardarAsync(NuevoUsuario(3));
        var bueno = (await CrearSesionAsync(usuario)).Token;
        var partes = bueno.Split('.');
        var conOtroRol = Base64UrlEncoder.Encode(Base64UrlEncoder.Decode(partes[1]).Replace("Recepcion", "Administrador"));
        var sinFirma = Base64UrlEncoder.Encode("""{"alg":"none","typ":"JWT"}""");

        Assert.Equal(HttpStatusCode.OK, await Estado(bueno));
        Assert.Equal(HttpStatusCode.Unauthorized, await Estado($"{partes[0]}.{conOtroRol}.{partes[2]}"));
        Assert.Equal(HttpStatusCode.Unauthorized, await Estado($"{sinFirma}.{conOtroRol}."));

        // El mismo contenido emitido aquí sirve si todo coincide, y deja de servir al cambiar una sola cosa.
        Assert.Equal(HttpStatusCode.OK, await Estado(Emitir(usuario.Id)));
        Assert.Equal(HttpStatusCode.Unauthorized, await Estado(Emitir(usuario.Id, clave: new string('x', 40))));
        Assert.Equal(HttpStatusCode.Unauthorized, await Estado(Emitir(usuario.Id, emisor: "otro")));
        Assert.Equal(HttpStatusCode.Unauthorized, await Estado(Emitir(usuario.Id, audiencia: "otra")));
        Assert.Equal(HttpStatusCode.Unauthorized, await Estado(Emitir(usuario.Id, venceEnMinutos: -5)));
        Assert.Equal(HttpStatusCode.Unauthorized, await Estado(Emitir(usuarioId: 999_999)));

        async Task<HttpStatusCode> Estado(string token)
        {
            using var cliente = ConToken(token);
            return (await cliente.GetAsync("api/auth/yo")).StatusCode;
        }
    }

    private static string Emitir(int usuarioId, string clave = ApiDePrueba.ClaveJwt, string emisor = "sistema-citas-api",
        string audiencia = "sistema-citas-web", int venceEnMinutos = 5) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity([new Claim("sub", usuarioId.ToString()), new Claim("role", Roles.Recepcion)]),
            Issuer = emisor,
            Audience = audiencia,
            NotBefore = DateTime.UtcNow.AddMinutes(-10),
            Expires = DateTime.UtcNow.AddMinutes(venceEnMinutos),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(clave)), SecurityAlgorithms.HmacSha256)
        });

    [Fact]
    public async Task DesactivarUnUsuarioInvalidaSuTokenDeInmediato()
    {
        var usuario = await GuardarAsync(NuevoUsuario(3));
        using var cliente = await ComoAsync(usuario);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("api/auth/yo")).StatusCode);

        await Api.ConBaseAsync(db => db.Usuarios.Where(u => u.Id == usuario.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Activo, false)));

        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("api/auth/yo")).StatusCode);
    }

    [Fact]
    public async Task Ingresar_DevuelveUnTokenUtilizable()
    {
        var medico = await CrearMedicoAsync();
        using var cliente = Api.CreateClient();
        var respuesta = await cliente.PostAsJsonAsync("api/auth/login", new { correo = medico.Usuario.Correo, contrasena = Contrasena });
        var sesion = await LeerAsync<SesionDto>(respuesta);

        Assert.Equal((Roles.Medico, medico.Id), (sesion.Usuario.Rol, sesion.Usuario.MedicoId));
        using var conSesion = ConToken(sesion.Token);
        Assert.Equal(sesion.Usuario, await conSesion.GetFromJsonAsync<UsuarioDto>("api/auth/yo"));
    }

    [Fact]
    public async Task Ingresar_NoRevelaSiFalloElCorreoOLaContrasena_YLimitaLosIntentos()
    {
        var usuario = await GuardarAsync(NuevoUsuario(3));
        // Una API propia, para que su contador de intentos no afecte a las demás pruebas.
        await using var api = new ApiDePrueba(Servidor.ConexionA("Integracion"));
        using var cliente = api.CreateClient();
        Task<HttpResponseMessage> Intentar(string correo) => cliente.PostAsJsonAsync("api/auth/login", new { correo, contrasena = "incorrecta" });

        foreach (var correo in new[] { usuario.Correo, "nadie@example.com" })
        {
            var respuesta = await Intentar(correo);
            Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
            Assert.Equal(Mensaje, await DetalleAsync(respuesta));
        }

        for (var intento = 3; intento <= 10; intento++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Intentar(usuario.Correo)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Intentar(usuario.Correo)).StatusCode);
    }
}

public class ErrorInternoTests
{
    /// <summary>Los detalles (servidor, consulta, pila) van al registro. Quien llama solo ve un mensaje genérico.</summary>
    [Fact]
    public async Task UnaBaseCaidaResponde500SinRevelarDetalles()
    {
        const string sinServidor = "Server=127.0.0.1,1;Database=Secreta;User Id=sa;Password=x;Connect Timeout=1;ConnectRetryCount=0;TrustServerCertificate=True";
        await using var api = new ApiDePrueba(sinServidor);
        using var cliente = api.CreateClient();

        var respuesta = await cliente.PostAsJsonAsync("api/auth/login", new { correo = "a@example.com", contrasena = "x" });
        var cuerpo = await respuesta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
        Assert.Contains("Ocurri", cuerpo);
        Assert.DoesNotContain("Secreta", cuerpo);
        Assert.DoesNotContain("Sql", cuerpo);
        Assert.DoesNotContain("127.0.0.1", cuerpo);
    }
}

/// <summary>¿Tienes permiso? La tabla del README, comprobada con solicitudes reales.</summary>
public class PermisosPorRolTests(ServidorSql servidor) : PruebaDeApi(servidor)
{
    private const int Si = 200, No = 403;

    // Al escribir se envía un cuerpo vacío. Si el rol tiene permiso, la respuesta es 400 (faltan datos)
    // y nada cambia; si no lo tiene, es 403, porque el permiso se revisa antes que los datos.
    private const int Escribe = 400;

    // {0} = paciente del médico, {1} = médico, {2} = cita de ambos
    public static readonly TheoryData<string, string, int, int, int> Matriz = new()
    {
        // método, ruta                               administrador, recepción, médico
        { "GET",  "api/auth/yo",                          Si,      Si,      Si },
        { "GET",  "api/pacientes",                        Si,      Si,      Si },
        { "GET",  "api/pacientes/{0}",                    Si,      Si,      Si },
        { "POST", "api/pacientes",                        Escribe, Escribe, No },
        { "PUT",  "api/pacientes/{0}",                    Escribe, Escribe, No },
        { "GET",  "api/pacientes/{0}/historial",          Si,      No,      Si },
        { "POST", "api/pacientes/{0}/historial",          No,      No,      Escribe },
        { "GET",  "api/medicos",                          Si,      Si,      Si },
        { "GET",  "api/medicos/{1}",                      Si,      Si,      Si },
        { "POST", "api/medicos",                          Escribe, No,      No },
        { "PUT",  "api/medicos/{1}",                      Escribe, No,      No },
        { "GET",  "api/medicos/{1}/horarios",             Si,      Si,      Si },
        { "PUT",  "api/medicos/{1}/horarios",             Escribe, No,      No },
        { "GET",  "api/medicos/{1}/disponibilidad?fecha=2030-01-07", Si, Si, Si },
        { "GET",  "api/citas?desde=2030-01-07T00:00:00Z&hasta=2030-01-08T00:00:00Z", Si, Si, Si },
        { "GET",  "api/citas/{2}",                        Si,      Si,      Si },
        { "POST", "api/citas",                            Escribe, Escribe, No },
        { "PUT",  "api/citas/{2}/reprogramar",            Escribe, Escribe, No },
        { "POST", "api/citas/{2}/cancelar",               Escribe, Escribe, No },
    };

    [Theory]
    [MemberData(nameof(Matriz))]
    public async Task CadaRolRecibeLoQueLeCorresponde(string metodo, string ruta, int administrador, int recepcion, int medico)
    {
        var (suMedico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        var cita = await CrearCitaAsync(suMedico, paciente, Lunes(9));
        var destino = string.Format(ruta, paciente.Id, suMedico.Id, cita.Id);

        async Task<int> Pedir(HttpClient cliente)
        {
            var solicitud = new HttpRequestMessage(new HttpMethod(metodo), destino);
            if (metodo != "GET") solicitud.Content = JsonContent.Create(new { });
            return (int)(await cliente.SendAsync(solicitud)).StatusCode;
        }

        Assert.Equal((administrador, recepcion, medico), (
            await Pedir(await ComoAdministradorAsync()), await Pedir(await ComoRecepcionAsync()), await Pedir(await ComoAsync(suMedico))));
    }

    /// <summary>Si alguien agrega una ruta y olvida decidir sus permisos, esta prueba falla.</summary>
    [Fact]
    public void LaMatrizIncluyeTodasLasRutas()
    {
        var enLaMatriz = Matriz.Select(fila => (object[])fila)
            .Select(f => $"{f[0]} {((string)f[1]).Split('?')[0].Replace("{0}", "{id:int}").Replace("{1}", "{id:int}").Replace("{2}", "{id:int}")}");
        var enLaApi = Rutas.De(Api).Where(r => r.Ruta != "api/auth/login").Select(r => $"{r.Metodo} {r.Ruta}");

        Assert.Equal(enLaApi.Order(), enLaMatriz.Order());
    }

    // ---------- Permisos que dependen de los datos, no solo del rol ----------

    [Fact]
    public async Task UnMedicoSoloVeSusPacientesYSusCitas()
    {
        var (propio, ajeno) = (await CrearMedicoAsync(), await CrearMedicoAsync());
        var (suPaciente, otroPaciente) = (await CrearPacienteAsync(), await CrearPacienteAsync());
        var suCita = await CrearCitaAsync(propio, suPaciente, Lunes(9));
        var otraCita = await CrearCitaAsync(ajeno, otroPaciente, Lunes(9));
        using var cliente = await ComoAsync(propio);

        var pacientes = await cliente.GetFromJsonAsync<PaginaDto<PacienteDto>>("api/pacientes");
        Assert.Equal([suPaciente.Id], pacientes!.Elementos.Select(p => p.Id));

        var rango = $"desde={Uri.EscapeDataString(Lunes(0).ToString("o"))}&hasta={Uri.EscapeDataString(Lunes(23).ToString("o"))}";
        var citas = await cliente.GetFromJsonAsync<List<CitaDto>>($"api/citas?{rango}&medicoId={ajeno.Id}", Json);
        Assert.Equal([suCita.Id], citas!.Select(c => c.Id));

        foreach (var ruta in new[] { $"api/pacientes/{otroPaciente.Id}", $"api/pacientes/{otroPaciente.Id}/historial", $"api/citas/{otraCita.Id}", "api/pacientes/999999", "api/citas/999999" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync(ruta)).StatusCode);
        }
    }
}

/// <summary>Las rutas que la API publica de verdad, leídas de ASP.NET Core.</summary>
internal static class Rutas
{
    public static List<(string Metodo, string Ruta)> De(ApiDePrueba api) =>
        api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<ControllerActionDescriptor>() is not null)
            .Select(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Single(), e.RoutePattern.RawText!))
            .ToList();
}
