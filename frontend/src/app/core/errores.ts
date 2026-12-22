import { HttpErrorResponse } from '@angular/common/http';

/** Convierte cualquier error en un texto útil, a partir del ProblemDetails de la API. */
export function mensajeDeError(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) return 'Ocurrió un error inesperado. Intenta de nuevo.';
  if (error.status === 0 || error.status === 502 || error.status === 504) {
    return 'No hay conexión con el servidor. Comprueba que la API esté en marcha e intenta de nuevo.';
  }
  if (error.status === 429) return 'Demasiados intentos. Espera un minuto y vuelve a probar.';

  const problema = error.error as { detail?: string; errors?: Record<string, string[]> } | null;
  const deValidacion = Object.values(problema?.errors ?? {}).flat();
  if (deValidacion.length > 0) return deValidacion.join(' ');
  if (problema?.detail) return problema.detail;
  if (error.status === 403) return 'Tu rol no tiene permiso para esta acción.';
  return 'El servidor no pudo completar la acción. Intenta de nuevo.';
}
