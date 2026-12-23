import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

import { AvisoDemo } from './compartido/aviso-demo';
import { AvisosService } from './compartido/avisos.service';
import { Simbolo } from './compartido/marca';
import { SesionService } from './core/sesion.service';

@Component({
  selector: 'app-root',
  host: { '[class.con-riel]': 'sesion.usuario() !== null' },
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Simbolo, AvisoDemo],
  template: `
    @if (sesion.usuario(); as usuario) {
      <a class="saltar" href="#contenido" (click)="irAlContenido($event)">Saltar al contenido</a>
      <header class="riel">
        <a class="marca" routerLink="/agenda"><app-simbolo />Cabida</a>
        <nav aria-label="Principal">
          <a routerLink="/agenda" routerLinkActive="activo" ariaCurrentWhenActive="page">
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 5h4v14H4zM10 5h4v5h-4zM10 14h4v5h-4zM16 5h4v14h-4z" /></svg>
            Agenda
          </a>
          <a routerLink="/pacientes" routerLinkActive="activo" ariaCurrentWhenActive="page">
            <svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="8" r="4" /><path d="M4 20c0-4 3.5-6 8-6s8 2 8 6z" /></svg>
            {{ sesion.esMedico() ? 'Mis pacientes' : 'Pacientes' }}
          </a>
          <a routerLink="/medicos" routerLinkActive="activo" ariaCurrentWhenActive="page">
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 4h6v5h5v6h-5v5H9v-5H4V9h5z" /></svg>
            Médicos
          </a>
        </nav>
        <div class="cuenta">
          <span>
            <strong>{{ usuario.nombreCompleto }}</strong>
            <small>{{ nombreRol[usuario.rol] }}</small>
          </span>
          <button type="button" (click)="sesion.cerrar()">Salir</button>
        </div>
      </header>
    }
    <main id="contenido" tabindex="-1">
      @if (sesion.usuario()) {
        <app-aviso-demo />
      }
      <router-outlet />
    </main>
    <div class="aviso" role="status">
      @if (avisos.texto(); as texto) {
        <p>{{ texto }}</p>
      }
    </div>
  `,
})
export class App {
  protected readonly sesion = inject(SesionService);
  protected readonly avisos = inject(AvisosService);
  protected readonly nombreRol = { Administrador: 'Administración', Medico: 'Médico', Recepcion: 'Recepción' };

  /** Con <base href="/">, un enlace "#contenido" llevaría a la página de inicio. */
  protected irAlContenido(evento: Event): void {
    evento.preventDefault();
    document.getElementById('contenido')?.focus();
  }
}
