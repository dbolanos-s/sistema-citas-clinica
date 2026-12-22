import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';

import { SesionService } from './sesion.service';

/** Agrega el JWT a cada llamada y cierra la sesión si la API responde 401. Como un interceptor de axios. */
export const autenticacionInterceptor: HttpInterceptorFn = (solicitud, siguiente) => {
  const sesion = inject(SesionService);
  const token = sesion.token();
  const conToken =
    token && solicitud.url.startsWith('/api/')
      ? solicitud.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
      : solicitud;

  return siguiente(conToken).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401 && sesion.token()) {
        sesion.cerrar('Tu sesión terminó. Ingresa de nuevo.');
      }
      return throwError(() => error);
    }),
  );
};
