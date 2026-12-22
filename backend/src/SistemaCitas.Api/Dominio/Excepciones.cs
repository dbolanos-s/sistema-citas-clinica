namespace SistemaCitas.Api.Dominio;

// Los servicios lanzan estas excepciones sin saber nada de HTTP.
// ManejadorExcepciones las traduce a un código de estado en un solo lugar.

/// <summary>El recurso no existe (404).</summary>
public class NoEncontradoException(string mensaje) : Exception(mensaje);

/// <summary>El usuario está autenticado, pero no puede acceder a este dato (403).</summary>
public class AccesoDenegadoException(string mensaje) : Exception(mensaje);

/// <summary>La operación choca con el estado actual, por ejemplo una cita solapada (409).</summary>
public class ConflictoException(string mensaje) : Exception(mensaje);

/// <summary>Los datos tienen buen formato, pero incumplen una regla (422).</summary>
public class ReglaNegocioException(string mensaje) : Exception(mensaje);
