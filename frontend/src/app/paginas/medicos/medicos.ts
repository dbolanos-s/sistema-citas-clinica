import { Component, inject, signal } from '@angular/core';

import { ApiService } from '../../core/api.service';
import { Carga } from '../../core/carga';
import { Medico } from '../../core/modelos';
import { SesionService } from '../../core/sesion.service';
import { FormularioMedico } from './formulario-medico';
import { HorarioMedico } from './horario-medico';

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
      <table>
        <thead>
          <tr>
            <th scope="col">Médico</th>
            <th scope="col">Especialidad</th>
            <th scope="col">Registro</th>
            <th scope="col">Estado</th>
            <th scope="col"><span class="solo-lector">Acciones</span></th>
          </tr>
        </thead>
        <tbody>
          @for (m of lista.datos(); track m.id) {
            <tr>
              <th scope="row">{{ m.nombreCompleto }}</th>
              <td data-titulo="Especialidad">{{ m.especialidad }}</td>
              <td data-titulo="Registro">{{ m.registroProfesional }}</td>
              <td data-titulo="Estado">{{ m.activo ? 'Activo' : 'Inactivo' }}</td>
              <td class="acciones">
                <button type="button" class="boton-claro" (click)="horarioDe.set(m)" [attr.aria-label]="'Horario de ' + m.nombreCompleto">Horario</button>
                @if (sesion.esAdministrador()) {
                  <button type="button" class="boton-claro" (click)="editando.set(m)" [attr.aria-label]="'Editar a ' + m.nombreCompleto">Editar</button>
                }
              </td>
            </tr>
          } @empty {
            <tr><td colspan="5">Aún no hay médicos.</td></tr>
          }
        </tbody>
      </table>
    }

    @if (editando(); as valor) {
      <app-formulario-medico [medico]="valor === 'nuevo' ? undefined : valor"
        (cerrado)="editando.set(null)" (guardado)="editando.set(null); cargar()" />
    }
    @if (horarioDe(); as medico) {
      <app-horario-medico [medico]="medico" (cerrado)="horarioDe.set(null)" />
    }
  `,
})
export class Medicos {
  private readonly api = inject(ApiService);
  protected readonly sesion = inject(SesionService);
  protected readonly lista = new Carga<Medico[]>();
  protected readonly editando = signal<Medico | 'nuevo' | null>(null);
  protected readonly horarioDe = signal<Medico | null>(null);

  constructor() {
    this.cargar();
  }

  protected cargar(): void {
    this.lista.ejecutar(() => this.api.medicos(this.sesion.esAdministrador()));
  }
}
