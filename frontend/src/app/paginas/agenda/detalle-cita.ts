import { Component, computed, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

import { AvisosService } from '../../compartido/avisos.service';
import { Dialogo } from '../../compartido/dialogo';
import { ApiService } from '../../core/api.service';
import { mensajeDeError } from '../../core/errores';
import { diaLargo, hora } from '../../core/fechas';
import { Cita } from '../../core/modelos';
import { SesionService } from '../../core/sesion.service';

@Component({
  selector: 'app-detalle-cita',
  imports: [Dialogo, RouterLink],
  template: `
    <app-dialogo [titulo]="cancelando() ? 'Cancelar la cita de ' + cita().paciente : cita().paciente" (cerrado)="cerrado.emit()">
      <dl class="ficha">
        <dt>Cuándo</dt>
        <dd>{{ diaLargo(cita().inicio) }}, de {{ hora(cita().inicio) }} a {{ hora(cita().fin) }}</dd>
        <dt>Médico</dt>
        <dd>{{ cita().medico }} ({{ cita().especialidad }})</dd>
        <dt>Motivo</dt>
        <dd>{{ cita().motivo }}</dd>
        <dt>Estado</dt>
        <dd>{{ cita().estado }}</dd>
        @if (cita().motivoCancelacion; as motivo) {
          <dt>Motivo de la cancelación</dt>
          <dd>{{ motivo }}</dd>
        }
      </dl>

      @if (cancelando()) {
        <form (submit)="cancelar($event, motivo.value)">
          <label>
            ¿Por qué se cancela?
            <input #motivo type="text" maxlength="300" />
          </label>
          @if (error()) {
            <p class="error" role="alert">{{ error() }}</p>
          }
          <div class="acciones">
            <button type="button" class="boton-claro" (click)="cancelando.set(false)">Volver</button>
            <button type="submit" class="boton peligro" [disabled]="enviando()">
              {{ enviando() ? 'Cancelando…' : 'Cancelar cita' }}
            </button>
          </div>
        </form>
      } @else {
        <div class="acciones">
          @if (sesion.veHistorial()) {
            <a class="boton-claro" [routerLink]="['/pacientes', cita().pacienteId, 'historial']">Ver historial</a>
          }
          @if (sesion.gestionaCitas() && modificable()) {
            <button type="button" class="boton-claro peligro" (click)="cancelando.set(true)">Cancelar cita</button>
            <button type="button" class="boton" (click)="reprogramar.emit()">Reprogramar</button>
          }
          @if (sesion.esMedico() && porAtender()) {
            <a class="boton" [routerLink]="['/pacientes', cita().pacienteId, 'historial']" [queryParams]="{ cita: cita().id }">
              Registrar atención
            </a>
          }
        </div>
      }
    </app-dialogo>
  `,
})
export class DetalleCita {
  private readonly api = inject(ApiService);
  private readonly avisos = inject(AvisosService);
  protected readonly sesion = inject(SesionService);

  readonly cita = input.required<Cita>();
  readonly cerrado = output<void>();
  readonly reprogramar = output<void>();
  readonly cancelada = output<void>();

  protected readonly hora = hora;
  protected readonly diaLargo = diaLargo;
  protected readonly cancelando = signal(false);
  protected readonly enviando = signal(false);
  protected readonly error = signal('');

  private readonly yaEmpezo = computed(() => new Date(this.cita().inicio) <= new Date());
  protected readonly modificable = computed(() => this.cita().estado === 'Programada' && !this.yaEmpezo());
  protected readonly porAtender = computed(() => this.cita().estado === 'Programada' && this.yaEmpezo());

  protected async cancelar(evento: Event, motivo: string): Promise<void> {
    evento.preventDefault();
    if (!motivo.trim()) {
      this.error.set('Escribe el motivo de la cancelación.');
      return;
    }
    this.enviando.set(true);
    this.error.set('');
    try {
      await this.api.cancelar(this.cita().id, motivo.trim());
      this.avisos.mostrar('Cita cancelada.');
      this.cancelada.emit();
    } catch (e) {
      this.error.set(mensajeDeError(e));
    } finally {
      this.enviando.set(false);
    }
  }
}
