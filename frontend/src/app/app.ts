import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

import { AvisoDemo } from './compartido/aviso-demo';
import { AvisosService } from './compartido/avisos.service';
import { SesionService } from './core/sesion.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, AvisoDemo],
  template: `
    @if (sesion.usuario(); as usuario) {
      <a class="saltar" href="#contenido" (click)="irAlContenido($event)">Saltar al contenido</a>
      <header class="cabecera">
        <a class="marca" routerLink="/agenda">Agenda clínica</a>
        <nav aria-label="Principal">
          <a routerLink="/agenda" routerLinkActive="activo" ariaCurrentWhenActive="page">Agenda</a>
          <a routerLink="/pacientes" routerLinkActive="activo" ariaCurrentWhenActive="page">
            {{ sesion.esMedico() ? 'Mis pacientes' : 'Pacientes' }}
          </a>
          <a routerLink="/medicos" routerLinkActive="activo" ariaCurrentWhenActive="page">Médicos</a>
        </nav>
        <div class="cuenta">
          <span>
            <strong>{{ usuario.nombreCompleto }}</strong>
            <small>{{ nombreRol[usuario.rol] }}</small>
          </span>
          <button type="button" class="boton-claro" (click)="sesion.cerrar()">Salir</button>
        </div>
      </header>
    }
    <app-aviso-demo />
    <main id="contenido" tabindex="-1"><router-outlet /></main>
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
