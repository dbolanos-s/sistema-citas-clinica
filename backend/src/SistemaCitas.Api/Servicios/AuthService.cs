using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Dtos;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Repositorios;

namespace SistemaCitas.Api.Servicios;

public interface IAuthService
{
    /// <returns>La sesión, o null si las credenciales no son válidas.</returns>
    Task<SesionDto?> IniciarSesionAsync(LoginDto datos, CancellationToken ct);
    Task<UsuarioDto> ObtenerActualAsync(CancellationToken ct);
}

public class AuthService(
    IUsuarioRepository usuarios,
    IUnidadDeTrabajo unidad,
    IPasswordHasher<Usuario> hasher,
    IOptions<OpcionesJwt> opciones,
    IOptions<OpcionesClinica> clinica,
    IUsuarioActual actual,
    TimeProvider reloj) : IAuthService
{
    // Hash de relleno: si el correo no existe, se verifica contra este para tardar lo mismo
    // y no revelar por el tiempo de respuesta qué correos están registrados.
    private static readonly Usuario UsuarioFicticio = new() { NombreCompleto = "", Correo = "" };
    private static readonly string HashFicticio =
        new PasswordHasher<Usuario>().HashPassword(UsuarioFicticio, Guid.NewGuid().ToString());

    public async Task<SesionDto?> IniciarSesionAsync(LoginDto datos, CancellationToken ct)
    {
        var usuario = await usuarios.BuscarPorCorreoAsync(NormalizarCorreo(datos.Correo), ct);
        var resultado = hasher.VerifyHashedPassword(
            usuario ?? UsuarioFicticio, usuario?.HashContrasena ?? HashFicticio, datos.Contrasena);

        if (usuario is null || !usuario.Activo || resultado == PasswordVerificationResult.Failed)
        {
            return null;
        }

        if (resultado == PasswordVerificationResult.SuccessRehashNeeded)
        {
            usuario.HashContrasena = hasher.HashPassword(usuario, datos.Contrasena);
            await unidad.GuardarAsync(ct);
        }

        return CrearSesion(usuario);
    }

    public async Task<UsuarioDto> ObtenerActualAsync(CancellationToken ct) =>
        ADto(await usuarios.ObtenerAsync(actual.Id, ct) ?? throw new NoEncontradoException("El usuario ya no existe."));

    public static string NormalizarCorreo(string correo) => correo.Trim().ToLowerInvariant();

    private SesionDto CrearSesion(Usuario usuario)
    {
        var jwt = opciones.Value;
        var ahora = reloj.GetUtcNow();
        var expira = ahora.AddMinutes(jwt.DuracionMinutos);

        // El contenido de un JWT va firmado, NO cifrado: cualquiera puede leerlo.
        // Por eso solo lleva identificadores y el rol.
        var claims = new List<Claim>
        {
            new(ClaimsJwt.Id, usuario.Id.ToString()),
            new(ClaimsJwt.Nombre, usuario.NombreCompleto),
            new(ClaimsJwt.Rol, usuario.Rol.Nombre)
        };
        if (usuario.Medico is not null)
        {
            claims.Add(new Claim(ClaimsJwt.MedicoId, usuario.Medico.Id.ToString()));
        }

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = jwt.Emisor,
            Audience = jwt.Audiencia,
            IssuedAt = ahora.UtcDateTime,
            NotBefore = ahora.UtcDateTime,
            Expires = expira.UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Clave)), SecurityAlgorithms.HmacSha256)
        });

        return new SesionDto(token, expira, ADto(usuario), clinica.Value.ZonaHoraria);
    }

    private static UsuarioDto ADto(Usuario u) => new(u.Id, u.NombreCompleto, u.Correo, u.Rol.Nombre, u.Medico?.Id);
}
