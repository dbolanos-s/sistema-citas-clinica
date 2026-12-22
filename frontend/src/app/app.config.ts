import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';

import { routes } from './app.routes';
import { autenticacionInterceptor } from './core/autenticacion.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Los parámetros de la URL llegan a las páginas como input().
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(withInterceptors([autenticacionInterceptor])),
  ],
};
