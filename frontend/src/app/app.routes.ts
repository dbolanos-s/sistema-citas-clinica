import { Routes } from '@angular/router';

import { requiereRol, requiereSesion } from './core/guardias';

// loadComponent descarga cada página solo cuando se visita, como React.lazy.
// Las guardias mejoran la navegación; la seguridad real está en la API.
export const routes: Routes = [
  {
    path: 'ingresar',
    title: 'Iniciar sesión | Agenda clínica',
    loadComponent: () => import('./paginas/login/login').then((m) => m.Login),
  },
  {
    path: '',
    canActivate: [requiereSesion],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'agenda' },
      {
        path: 'agenda',
        title: 'Agenda | Agenda clínica',
        loadComponent: () => import('./paginas/agenda/agenda').then((m) => m.Agenda),
      },
      {
        path: 'pacientes',
        title: 'Pacientes | Agenda clínica',
        loadComponent: () => import('./paginas/pacientes/pacientes').then((m) => m.Pacientes),
      },
      {
        path: 'pacientes/:id/historial',
        title: 'Historial clínico | Agenda clínica',
        canActivate: [requiereRol('Administrador', 'Medico')],
        loadComponent: () => import('./paginas/historial/historial').then((m) => m.Historial),
      },
      {
        path: 'medicos',
        title: 'Médicos | Agenda clínica',
        loadComponent: () => import('./paginas/medicos/medicos').then((m) => m.Medicos),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
