using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using SistemaCitas.Api.Dominio;

namespace SistemaCitas.Api.Infraestructura;

/// <summary>
/// En la demo pública la contraseña es conocida: cualquiera entra. Aquí se rechaza toda escritura, para que
/// nadie deje datos reales ni textos ofensivos a la vista de los demás. Se aplica a TODAS las rutas: una ruta
/// nueva queda protegida sin que nadie tenga que acordarse. La excepción es el ingreso, que es anónimo.
/// Actúa después de comprobar el rol, así que los permisos se ven igual que en la versión completa.
/// </summary>
public class SoloLecturaEnDemo(IOptions<OpcionesDemo> demo) : IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext contexto)
    {
        var lee = HttpMethods.IsGet(contexto.HttpContext.Request.Method) || HttpMethods.IsHead(contexto.HttpContext.Request.Method);
        var esIngreso = contexto.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any();
        if (demo.Value.Activa && !lee && !esIngreso)
        {
            throw new AccesoDenegadoException("La demo pública es de solo lectura. Para probar los cambios, ejecuta el proyecto en tu equipo.");
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext contexto) { }
}
