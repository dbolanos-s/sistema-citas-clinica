using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Servicios;
using static SistemaCitas.Tests.Momento;

namespace SistemaCitas.Tests;

public class AuthServiceTests
{
    private const string Contrasena = "clave-de-prueba";
    private readonly BaseEnMemoria _base = new();
    private readonly PasswordHasher<Usuario> _hasher = new();
    private readonly AuthService _servicio;
    private readonly Usuario _usuario;

    public AuthServiceTests()
    {
        var jwt = new OpcionesJwt { Clave = new string('k', 32), Emisor = "emisor", Audiencia = "audiencia", DuracionMinutos = 60 };
        _servicio = new AuthService(_base, _base, _hasher, Options.Create(jwt),
            Options.Create(new OpcionesClinica { ZonaHoraria = "Europe/Madrid" }), new UsuarioFalso(id: 5), new RelojFijo(Lunes(8)));

        _usuario = new Usuario { Id = 5, NombreCompleto = "Ana", Correo = "ana@example.com", Rol = new Rol { Nombre = Roles.Recepcion } };
        _usuario.HashContrasena = _hasher.HashPassword(_usuario, Contrasena);
        _base.Usuarios.Add(_usuario);
    }

    private Task<SesionDto?> Ingresar(string correo = "ana@example.com", string contrasena = Contrasena) =>
        _servicio.IniciarSesionAsync(new LoginDto(correo, contrasena), default);

    [Fact]
    public async Task Ingresar_EmiteUnTokenConLoJusto()
    {
        var sesion = (await Ingresar())!;
        var token = new JsonWebToken(sesion.Token);

        Assert.Equal("5", token.Subject);
        Assert.Equal(Roles.Recepcion, token.GetClaim("role").Value);
        Assert.Equal(Lunes(9), sesion.ExpiraEn); // 60 minutos después de las 8:00
        Assert.Equal(Lunes(9).UtcDateTime, token.ValidTo);
        // El token se puede leer sin la clave: no debe llevar datos de más.
        Assert.False(token.TryGetClaim("medico_id", out _));
        Assert.DoesNotContain(token.Claims, c => c.Value.Contains("example.com") || c.Value == _usuario.HashContrasena);
    }

    /// <summary>La interfaz muestra las horas en esta zona: no debe tener otra escrita a mano.</summary>
    [Fact]
    public async Task Ingresar_InformaLaZonaHorariaConfigurada() => Assert.Equal("Europe/Madrid", (await Ingresar())!.ZonaHoraria);

    [Fact]
    public async Task Ingresar_IncluyeElPerfilDelMedico()
    {
        _usuario.Medico = _base.Medicos[1];
        var sesion = (await Ingresar())!;

        Assert.Equal(2, sesion.Usuario.MedicoId);
        Assert.Equal("2", new JsonWebToken(sesion.Token).GetClaim("medico_id").Value);
    }

    [Fact]
    public async Task Ingresar_IgnoraMayusculasYEspaciosDelCorreo() => Assert.NotNull(await Ingresar(" ANA@Example.com "));

    [Fact]
    public async Task Ingresar_RechazaCredencialesInvalidas()
    {
        Assert.Null(await Ingresar(contrasena: "otra"));
        Assert.Null(await Ingresar(contrasena: Contrasena.ToUpperInvariant()));
        Assert.Null(await Ingresar(correo: "nadie@example.com"));
    }

    [Fact]
    public async Task Ingresar_RechazaUnUsuarioInactivo()
    {
        _usuario.Activo = false;
        Assert.Null(await Ingresar());
    }

    [Fact]
    public async Task Ingresar_ActualizaUnHashAntiguo()
    {
        // Un hash creado con menos iteraciones sigue siendo válido, pero conviene renovarlo.
        var antiguo = new PasswordHasher<Usuario>(Options.Create(new PasswordHasherOptions { IterationCount = 1000 }))
            .HashPassword(_usuario, Contrasena);
        _usuario.HashContrasena = antiguo;

        Assert.NotNull(await Ingresar());
        Assert.NotEqual(antiguo, _usuario.HashContrasena);
        Assert.Equal(1, _base.Guardados);
        Assert.NotNull(await Ingresar());
        Assert.Equal(1, _base.Guardados); // La segunda vez ya no hace falta.
    }

    [Fact]
    public async Task ObtenerActual_DevuelveElUsuarioDeLaSolicitud()
    {
        Assert.Equal("ana@example.com", (await _servicio.ObtenerActualAsync(default)).Correo);
        _base.Usuarios.Clear();
        await Assert.ThrowsAsync<NoEncontradoException>(() => _servicio.ObtenerActualAsync(default));
    }
}
