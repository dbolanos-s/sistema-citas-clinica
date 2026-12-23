using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using SistemaCitas.Api.Dominio;

namespace SistemaCitas.Api.Infraestructura;

/// <summary>
/// En la demo pública la contraseña del administrador es conocida. Sin esto, un visitante podría
/// desactivar a los médicos de ejemplo o borrar sus horarios y dejar la demo inservible para los demás.
/// </summary>
public class BloqueadoEnDemoAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext contexto)
    {
        if (contexto.HttpContext.RequestServices.GetRequiredService<IOptions<OpcionesDemo>>().Value.Activa)
        {
            throw new AccesoDenegadoException("En la demo pública, los médicos y sus horarios son de solo lectura.");
        }
    }
}
