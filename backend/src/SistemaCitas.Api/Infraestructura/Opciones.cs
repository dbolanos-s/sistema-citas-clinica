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

/// <summary>Sección "Clinica".</summary>
public class OpcionesClinica
{
    [Required] public string ZonaHoraria { get; set; } = "America/Guayaquil";
    public TimeZoneInfo Zona => TimeZoneInfo.FindSystemTimeZoneById(ZonaHoraria);
}
