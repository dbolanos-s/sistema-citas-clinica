import { Component, inject, signal } from '@angular/core';

import { ApiService } from '../../core/api.service';
import { Carga } from '../../core/carga';
import { aMinutos } from '../../core/fechas';
import { duracionTexto } from '../../core/huecos';
import { BloqueHorario, Medico } from '../../core/modelos';
import { SesionService } from '../../core/sesion.service';
import { FormularioMedico } from './formulario-medico';
import { HorarioMedico } from './horario-medico';

interface Fila {
  medico: Medico;
  minutos: number;
  semana: { nombre: string; barras: { top: number; alto: number }[] }[];
}

const [ABRE, CIERRA] = [6 * 60, 22 * 60];
const DIAS = [[1, 'Lu'], [2, 'Ma'], [3, 'Mi'], [4, 'Ju'], [5, 'Vi'], [6, 'Sá'], [0, 'Do']] as const;

/** Convierte el horario en barras: posición y alto, en porcentaje del día. */
function aFila(medico: Medico, horarios: BloqueHorario[]): Fila {
  const limitar = (m: number) => Math.min(CIERRA, Math.max(ABRE, m));
  const porcentaje = (m: number) => (m / (CIERRA - ABRE)) * 100;
  return {
    medico,
    minutos: horarios.reduce((total, h) => total + aMinutos(h.horaFin) - aMinutos(h.horaInicio), 0),
    semana: DIAS.map(([dia, nombre]) => ({
      nombre,
      barras: horarios.filter((h) => h.dia === dia).map((h) => {
        const [desde, hasta] = [limitar(aMinutos(h.horaInicio)), limitar(aMinutos(h.horaFin))];
        return { top: porcentaje(desde - ABRE), alto: porcentaje(hasta - desde) };
      }),
    })),
  };
}

@Component({
  selector: 'app-medicos',
  imports: [FormularioMedico, HorarioMedico],
  template: `
    <div class="encabezado">
      <h1>Médicos</h1>
      @if (sesion.esAdministrador()) {
        <button type="button" class="boton" (click)="editando.set('nuevo')">Agregar médico</button>
      }
    </div>

    @if (lista.error()) {
      <div class="error" role="alert">
        <p>{{ lista.error() }}</p>
        <button type="button" class="boton-claro" (click)="cargar()">Reintentar</button>
      </div>
    } @else if (!lista.datos()) {
      <p class="cargando" role="status">Cargando médicos…</p>
    } @else {
      <ul class="equipo">
        @for (f of lista.datos(); track f.medico.id) {
          <li [class.inactivo]="!f.medico.activo">
            <div>
              <h2>{{ f.medico.nombreCompleto }}</h2>
              <p>{{ f.medico.especialidad }}. Registro {{ f.medico.registroProfesional }}{{ f.medico.activo ? '' : '. Inactivo' }}</p>
            </div>
            <div class="mapa">
              <!-- Dibuja la semana de 6:00 a 22:00. El detalle en texto está en "Horario". -->
              <div class="dias" aria-hidden="true">
                @for (dia of f.semana; track dia.nombre) {
                  <span>
                    <i>
                      @for (b of dia.barras; track b.top) {
                        <b [style.top.%]="b.top" [style.height.%]="b.alto"></b>
                      }
                    </i>
                    {{ dia.nombre }}
                  </span>
                }
              </div>
              <p>{{ f.minutos ? duracionTexto(f.minutos) + ' de atención por semana' : 'Sin horario definido' }}</p>
            </div>
            <div class="acciones">
              <button type="button" class="boton-claro" (click)="horarioDe.set(f.medico)" [attr.aria-label]="'Horario de ' + f.medico.nombreCompleto">Horario</button>
              @if (sesion.esAdministrador()) {
                <button type="button" class="boton-claro" (click)="editando.set(f.medico)" [attr.aria-label]="'Editar a ' + f.medico.nombreCompleto">Editar</button>
              }
            </div>
          </li>
        } @empty {
          <li>Aún no hay médicos.</li>
        }
      </ul>
    }

    @if (editando(); as valor) {
      <app-formulario-medico [medico]="valor === 'nuevo' ? undefined : valor"
        (cerrado)="editando.set(null)" (guardado)="editando.set(null); cargar()" />
    }
    @if (horarioDe(); as medico) {
      <app-horario-medico [medico]="medico" (cerrado)="horarioDe.set(null); cargar()" />
    }
  `,
  styles: `
    .equipo { margin: 0; padding: 0; list-style: none; background: var(--papel); border-radius: 12px; }
    .equipo > li { display: grid; grid-template-columns: minmax(12rem, 1fr) auto auto; gap: 1rem 2.5rem; align-items: center; padding: 1.25rem 1.5rem; border-bottom: 1px solid var(--linea); }
    .equipo > li:last-child { border: 0; }
    .equipo h2, .equipo p { margin: 0; }
    .equipo p { color: var(--texto-suave); }
    .inactivo .dias { opacity: 0.45; }
    .dias { display: grid; grid-template-columns: repeat(7, 2rem); gap: 0.25rem; }
    .dias span { display: grid; justify-items: center; font-size: 0.8125rem; color: var(--texto-suave); }
    .dias i { position: relative; display: block; width: 100%; height: 4rem; background: var(--cerrado); border-radius: 3px; }
    .dias b { position: absolute; inset-inline: 0; background: var(--cita); border-radius: 2px; }
    .mapa p { font-size: 0.875rem; }
    @media (max-width: 900px) { .equipo > li { grid-template-columns: 1fr; padding: 1.25rem 1rem; } .equipo .acciones { justify-content: start; } }
  `,
})
export class Medicos {
  private readonly api = inject(ApiService);
  protected readonly sesion = inject(SesionService);
  protected readonly duracionTexto = duracionTexto;
  protected readonly lista = new Carga<Fila[]>();
  protected readonly editando = signal<Medico | 'nuevo' | null>(null);
  protected readonly horarioDe = signal<Medico | null>(null);

  constructor() {
    this.cargar();
  }

  protected cargar(): void {
    void this.lista.ejecutar(async () => {
      const medicos = await this.api.medicos(this.sesion.esAdministrador());
      return Promise.all(medicos.map(async (medico) => aFila(medico, await this.api.horarios(medico.id))));
    });
  }
}
