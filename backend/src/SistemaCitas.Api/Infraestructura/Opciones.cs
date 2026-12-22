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
    public TimeZoneInfo Zona => TimeZoneInfo.FindSystemTimeZoneById(ZonaHoraria);
}
