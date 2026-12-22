using System.Security.Claims;
using SistemaCitas.Api.Dominio;

namespace SistemaCitas.Api.Infraestructura;

/// <summary>Quién hace la solicitud, según su JWT ya validado (como request.user en Django).</summary>
public interface IUsuarioActual
{
    int Id { get; }
    int? MedicoId { get; }
    bool EsMedico { get; }
}

public class UsuarioActual(IHttpContextAccessor acceso) : IUsuarioActual
{
    private ClaimsPrincipal Principal => acceso.HttpContext?.User
        ?? throw new InvalidOperationException("No hay una solicitud HTTP en curso.");

    public int Id => int.Parse(Principal.FindFirstValue(ClaimsJwt.Id)!);
    public int? MedicoId => int.TryParse(Principal.FindFirstValue(ClaimsJwt.MedicoId), out var id) ? id : null;
    public bool EsMedico => Principal.IsInRole(Roles.Medico);
}

public static class ClaimsJwt
{
    public const string Id = "sub";
    public const string Nombre = "name";
    public const string Rol = "role";
    public const string MedicoId = "medico_id";
}
