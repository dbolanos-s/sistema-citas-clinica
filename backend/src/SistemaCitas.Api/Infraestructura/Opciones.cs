using System.ComponentModel.DataAnnotations;

namespace SistemaCitas.Api.Infraestructura;

/// <summary>Sección "Jwt". La clave llega por user-secrets o variable de entorno, nunca en appsettings.json.</summary>
public class OpcionesJwt
{
    [Required, MinLength(32, ErrorMessage = "Jwt:Clave debe tener al menos 32 caracteres.")]
    public string Clave { get; set; } = string.Empty;
    [Required] public string Emisor { get; set; } = string.Empty;
    [Required] public string Audiencia { get; set; } = string.Empty;
    [Range(5, 1440)] public int DuracionMinutos { get; set; } = 60;
}

/// <summary>Sección "Seguridad".</summary>
public class OpcionesSeguridad
{
    /// <summary>Por dirección IP. Las pruebas de interfaz lo suben, porque ingresan muchas veces desde una sola.</summary>
    [Range(1, 10_000)] public int IntentosLoginPorMinuto { get; set; } = 10;
}

/// <summary>Sección "Clinica".</summary>
public class OpcionesClinica
{
    [Required] public string ZonaHoraria { get; set; } = "America/Guayaquil";
    /// <summary>Es un método porque la validación lee todas las propiedades, y con una zona inexistente fallaría sin explicar.</summary>
    public TimeZoneInfo ObtenerZona() => TimeZoneInfo.FindSystemTimeZoneById(ZonaHoraria);
}

/// <summary>Sección "Proxy". Cuántos servidores intermedios hay delante de la API.</summary>
public class OpcionesProxy
{
    /// <summary>
    /// 0 = nadie delante (desarrollo). 1 = Nginx (Docker Compose). 2 = la entrada de Azure y Nginx.
    /// Con un número mayor que el real, un visitante podría falsificar su dirección IP.
    /// </summary>
    [Range(0, 5)] public int Saltos { get; set; }
}

/// <summary>Sección "Demo". Protege una demostración pública, donde cualquiera puede ingresar.</summary>
public class OpcionesDemo
{
    /// <summary>Rechaza toda escritura desde la API y permite el comando "restablecer", que borra y recarga los datos.</summary>
    public bool Activa { get; set; }
}
