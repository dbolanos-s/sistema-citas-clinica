import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';

import { ApiService } from '../../core/api.service';
import { Carga } from '../../core/carga';
import { edad } from '../../core/fechas';
import { Paciente, Pagina } from '../../core/modelos';
import { SesionService } from '../../core/sesion.service';
import { FormularioPaciente } from './formulario-paciente';

@Component({
  selector: 'app-pacientes',
  imports: [RouterLink, FormularioPaciente],
  template: `
    <div class="encabezado">
      <h1>{{ sesion.esMedico() ? 'Mis pacientes' : 'Pacientes' }}</h1>
      <div class="controles">
        <input type="search" aria-label="Buscar por nombre o cédula" placeholder="Nombre o cédula"
          (input)="alEscribir($any($event.target).value)" />
        @if (sesion.gestionaCitas()) {
          <button type="button" class="boton" (click)="editando.set('nuevo')">Agregar paciente</button>
        }
      </div>
    </div>

    @if (lista.error()) {
      <div class="error" role="alert">
        <p>{{ lista.error() }}</p>
        <button type="button" class="boton-claro" (click)="cargar()">Reintentar</button>
      </div>
    } @else if (!lista.datos()) {
      <p class="cargando" role="status">Cargando pacientes…</p>
    } @else if (lista.datos(); as pagina) {
      @if (pagina.elementos.length === 0) {
        <p class="vacio">
          {{ texto() ? 'Ningún paciente coincide con la búsqueda.' : 'Aún no hay pacientes.' }}
        </p>
      } @else {
        <table [class.actualizando]="lista.cargando()">
          <thead>
            <tr>
              <th scope="col">Paciente</th>
              <th scope="col">Cédula</th>
              <th scope="col">Teléfono</th>
              <th scope="col">Correo</th>
              <th scope="col"><span class="solo-lector">Acciones</span></th>
            </tr>
          </thead>
          <tbody>
            @for (p of pagina.elementos; track p.id) {
              <tr>
                <th scope="row">{{ p.apellidos }}, {{ p.nombres }} <small>{{ edad(p.fechaNacimiento) }} años</small></th>
                <td data-titulo="Cédula">{{ p.cedula }}</td>
                <td data-titulo="Teléfono">{{ p.telefono }}</td>
                <td data-titulo="Correo">{{ p.correo ?? 'Sin correo' }}</td>
                <td class="acciones">
                  @if (sesion.veHistorial()) {
                    <a class="boton-claro" [routerLink]="['/pacientes', p.id, 'historial']"
                      [attr.aria-label]="'Historial de ' + p.nombres + ' ' + p.apellidos">Historial</a>
                  }
                  @if (sesion.gestionaCitas()) {
                    <button type="button" class="boton-claro" (click)="editando.set(p)"
                      [attr.aria-label]="'Editar a ' + p.nombres + ' ' + p.apellidos">Editar</button>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
        <div class="paginacion">
          <button type="button" class="boton-claro" [disabled]="pagina.pagina === 1" (click)="numero.set(pagina.pagina - 1)">Anterior</button>
          <span>Página {{ pagina.pagina }} de {{ paginas() }}</span>
          <button type="button" class="boton-claro" [disabled]="pagina.pagina >= paginas()" (click)="numero.set(pagina.pagina + 1)">Siguiente</button>
        </div>
      }
    }

    @if (editando(); as valor) {
      <app-formulario-paciente [paciente]="valor === 'nuevo' ? undefined : valor"
        (cerrado)="terminarEdicion()" (guardado)="terminarEdicion()" />
    }
  `,
})
export class Pacientes {
  private readonly api = inject(ApiService);
  protected readonly sesion = inject(SesionService);

  protected readonly edad = edad;
  protected readonly lista = new Carga<Pagina<Paciente>>();
  protected readonly texto = signal('');
  protected readonly numero = signal(1);
  protected readonly editando = signal<Paciente | 'nuevo' | null>(null);
  protected readonly paginas = computed(() => {
    const p = this.lista.datos();
    return p ? Math.max(1, Math.ceil(p.total / p.tamano)) : 1;
  });
  private espera?: ReturnType<typeof setTimeout>;

  constructor() {
    effect(() => {
      this.texto();
      this.numero();
      untracked(() => this.cargar());
    });
  }

  protected cargar(): void {
    void this.lista.ejecutar(() => this.api.pacientes(this.texto(), this.numero()));
  }

  /** Recarga también al cerrar sin guardar: si otra persona cambió al paciente, la lista ya no está al día. */
  protected terminarEdicion(): void {
    this.editando.set(null);
    this.cargar();
  }

  protected alEscribir(texto: string): void {
    clearTimeout(this.espera);
    this.espera = setTimeout(() => {
      this.numero.set(1);
      this.texto.set(texto.trim());
    }, 300);
  }
}
