import { Component, OnInit, inject, input, output, signal } from '@angular/core';

import { AvisosService } from '../../compartido/avisos.service';
import { Dialogo } from '../../compartido/dialogo';
import { ApiService } from '../../core/api.service';
import { Carga } from '../../core/carga';
import { mensajeDeError } from '../../core/errores';
import { BloqueHorario, Medico } from '../../core/modelos';
import { SesionService } from '../../core/sesion.service';

@Component({
  selector: 'app-horario-medico',
  imports: [Dialogo],
  template: `
    <app-dialogo [titulo]="'Horario de ' + medico().nombreCompleto" (cerrado)="cerrado.emit()">
      @if (carga.error()) {
        <p class="error" role="alert">{{ carga.error() }}</p>
      } @else if (!carga.datos()) {
        <p class="cargando" role="status">Cargando el horario…</p>
      } @else {
        <form (submit)="guardar($event)">
          <div class="semana">
            @for (dia of dias; track dia.numero) {
              <div class="dia-semana" role="group" [attr.aria-label]="dia.nombre">
                <strong>{{ dia.nombre }}</strong>
                <div>
                  @for (b of bloquesDe(dia.numero); track b) {
                    <div class="franja">
                      @if (sesion.esAdministrador()) {
                        <input type="time" step="900" aria-label="Desde" [value]="b.horaInicio.slice(0, 5)" (change)="cambiar(b, 'horaInicio', $any($event.target).value)" />
                        a
                        <input type="time" step="900" aria-label="Hasta" [value]="b.horaFin.slice(0, 5)" (change)="cambiar(b, 'horaFin', $any($event.target).value)" />
                        <button type="button" class="boton-icono" aria-label="Quitar franja" (click)="quitar(b)">✕</button>
                      } @else {
                        {{ b.horaInicio.slice(0, 5) }} a {{ b.horaFin.slice(0, 5) }}
                      }
                    </div>
                  } @empty {
                    <span class="ayuda">No atiende</span>
                  }
                </div>
                @if (sesion.esAdministrador()) {
                  <button type="button" class="enlace" (click)="agregar(dia.numero)" [attr.aria-label]="'Agregar franja el ' + dia.nombre">Agregar</button>
                }
              </div>
            }
          </div>
          @if (error()) {
            <p class="error" role="alert">{{ error() }}</p>
          }
          @if (sesion.esAdministrador()) {
            <div class="acciones">
              <button type="button" class="boton-claro" (click)="cerrado.emit()">Volver</button>
              <button type="submit" class="boton" [disabled]="enviando()">{{ enviando() ? 'Guardando…' : 'Guardar horario' }}</button>
            </div>
          }
        </form>
      }
    </app-dialogo>
  `,
})
export class HorarioMedico implements OnInit {
  private readonly api = inject(ApiService);
  private readonly avisos = inject(AvisosService);
  protected readonly sesion = inject(SesionService);

  readonly medico = input.required<Medico>();
  readonly cerrado = output<void>();

  protected readonly dias = ['Domingo', 'Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado']
    .map((nombre, numero) => ({ nombre, numero }))
    .sort((a, b) => ((a.numero + 6) % 7) - ((b.numero + 6) % 7)); // La semana empieza el lunes.

  protected readonly carga = new Carga<BloqueHorario[]>();
  private readonly bloques = signal<BloqueHorario[]>([]);
  protected readonly enviando = signal(false);
  protected readonly error = signal('');

  ngOnInit(): void {
    void this.cargar();
  }

  private async cargar(): Promise<void> {
    await this.carga.ejecutar(() => this.api.horarios(this.medico().id));
    this.bloques.set(this.carga.datos() ?? []);
  }

  protected bloquesDe = (dia: number) => this.bloques().filter((b) => b.dia === dia);

  // Como en React, el estado no se modifica: se crea una lista nueva.
  protected agregar(dia: number): void {
    this.bloques.update((lista) => [...lista, { dia, horaInicio: '08:00:00', horaFin: '12:00:00' }]);
  }

  protected quitar(bloque: BloqueHorario): void {
    this.bloques.update((lista) => lista.filter((b) => b !== bloque));
  }

  protected cambiar(bloque: BloqueHorario, campo: 'horaInicio' | 'horaFin', valor: string): void {
    if (valor) this.bloques.update((lista) => lista.map((b) => (b === bloque ? { ...b, [campo]: `${valor}:00` } : b)));
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    this.enviando.set(true);
    this.error.set('');
    try {
      await this.api.guardarHorarios(this.medico().id, this.bloques());
      this.avisos.mostrar('Horario guardado.');
      this.cerrado.emit();
    } catch (e) {
      this.error.set(mensajeDeError(e));
    } finally {
      this.enviando.set(false);
    }
  }
}
