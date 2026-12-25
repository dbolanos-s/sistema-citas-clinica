import { Component, OnInit, inject, input, output, signal } from '@angular/core';

import { AvisosService } from '../../compartido/avisos.service';
import { Dialogo } from '../../compartido/dialogo';
import { ApiService } from '../../core/api.service';
import { Carga } from '../../core/carga';
import { mensajeDeError } from '../../core/errores';
import { diaCorto, diaLargo, fechaIso, hora, inicioDelDia, minutosEntre, sumarDias } from '../../core/fechas';
import { Candidata, Hueco, citasQueCaben, duracionTexto, iniciosPosibles } from '../../core/huecos';
import { Paciente } from '../../core/modelos';

const DIAS_A_BUSCAR = 30;

/**
 * Qué hacer con un hueco: reservar ahí o adelantar una cita futura que quepa.
 * Nunca mueve una cita sola: muestra el teléfono y espera a que la persona confirme.
 */
@Component({
  selector: 'app-panel-hueco',
  imports: [Dialogo],
  template: `
    <app-dialogo [titulo]="'Hueco de ' + duracionTexto(hueco().minutos)" (cerrado)="cerrado.emit()">
      <p class="cuando-hueco">{{ medico() }}, {{ diaLargo(hueco().inicio) }}, de {{ hora(hueco().inicio) }} a {{ hora(hueco().fin) }}.</p>
      @for (c of hueco().liberadoPor; track c.id) {
        <p class="origen">
          Se canceló la cita de {{ c.paciente }}: {{ duracionTexto(minutosEntre(c.inicio, c.fin)) }} a las {{ hora(c.inicio) }}.
          @if (hueco().minutos > minutosEntre(c.inicio, c.fin)) {
            Con el tiempo libre de al lado suman {{ duracionTexto(hueco().minutos) }}.
          }
        </p>
      }

      @if (elegida(); as e) {
        <form (submit)="adelantar($event)">
          <h3>Adelantar la cita de {{ e.cita.paciente }}</h3>
          <p class="cambio">
            <span><small>Ahora</small>{{ diaCorto(fechaIso(e.cita.inicio), true) }}, {{ hora(e.cita.inicio) }}</span>
            <span><small>Pasaría a</small>{{ diaCorto(fechaIso(inicio()), true) }}, {{ hora(inicio()) }}</span>
          </p>
          @if (inicios().length > 1) {
            <label>
              Nueva hora
              <select (change)="inicio.set($any($event.target).value)">
                @for (i of inicios(); track i) {
                  <option [value]="i" [selected]="i === inicio()">{{ hora(i) }}</option>
                }
              </select>
            </label>
          }
          <p>
            @if (paciente.datos(); as p) {
              Llama al <a [href]="'tel:' + p.telefono">{{ p.telefono }}</a> y confirma que puede venir antes.
            } @else if (paciente.error()) {
              {{ paciente.error() }}
            } @else {
              Buscando su teléfono…
            }
          </p>
          @if (error()) {
            <p class="error" role="alert">{{ error() }}</p>
          }
          <div class="acciones">
            <button type="button" class="boton-claro" (click)="elegida.set(null)">Volver</button>
            <button type="submit" class="boton" [disabled]="enviando()">{{ enviando() ? 'Adelantando…' : 'Aceptó, adelantar cita' }}</button>
          </div>
        </form>
      } @else {
        <button type="button" class="boton ancho" (click)="reservar.emit()">Reservar en este hueco</button>

        <h3 class="titulo-candidatas">O adelanta una cita que cabe aquí</h3>
        @if (candidatas.error()) {
          <p class="error" role="alert">{{ candidatas.error() }}</p>
        } @else if (!candidatas.datos()) {
          <p class="ayuda" role="status">Buscando citas que caben…</p>
        } @else {
          <ul class="candidatas">
            @for (c of candidatas.datos(); track c.cita.id) {
              <li>
                <div>
                  <strong>{{ c.cita.paciente }}</strong>
                  <span>{{ diaCorto(fechaIso(c.cita.inicio), true) }}, {{ hora(c.cita.inicio) }}. {{ c.cita.motivo }}, {{ duracionTexto(c.duracion) }}</span>
                  <span class="gana">Vendría {{ c.diasAntes }} {{ c.diasAntes === 1 ? 'día' : 'días' }} antes</span>
                </div>
                <button type="button" class="boton-claro" [attr.aria-label]="'Adelantar a ' + c.cita.paciente" (click)="elegir(c)">Adelantar</button>
              </li>
            } @empty {
              <li class="ayuda">Ninguna cita de este médico en los próximos {{ diasABuscar }} días cabe en este hueco.</li>
            }
          </ul>
        }
      }
    </app-dialogo>
  `,
  styles: `
    .cuando-hueco { margin: 0 0 1rem; }
    .origen { margin: 0 0 1rem; padding: 0.6rem 0.8rem; background: var(--resaltador); border-radius: 4px; }
    .ancho { width: 100%; }
    .titulo-candidatas { margin: 1.75rem 0 0.25rem; }
    .candidatas { margin: 0; padding: 0; list-style: none; }
    .candidatas li { display: flex; align-items: center; justify-content: space-between; gap: 1rem; padding: 0.85rem 0; border-bottom: 1px solid var(--linea); }
    .candidatas div { display: grid; min-width: 0; }
    .candidatas span { color: var(--texto-suave); font-size: 0.9375rem; }
    .candidatas .gana { color: var(--marca); font-weight: 600; }
    .cambio { display: grid; grid-template-columns: 1fr 1fr; gap: 0.5rem; margin: 0; font-weight: 650; }
    .cambio span { display: grid; padding: 0.7rem 0.85rem; background: var(--cita-suave); border-radius: 4px; }
    .cambio span + span { background: var(--resaltador); }
    .cambio small { font-weight: 400; }
  `,
})
export class PanelHueco implements OnInit {
  private readonly api = inject(ApiService);
  private readonly avisos = inject(AvisosService);

  readonly hueco = input.required<Hueco>();
  readonly medico = input.required<string>();
  readonly cerrado = output<void>();
  readonly reservar = output<void>();
  readonly adelantada = output<void>();

  protected readonly diasABuscar = DIAS_A_BUSCAR;
  protected readonly hora = hora;
  protected readonly diaCorto = diaCorto;
  protected readonly diaLargo = diaLargo;
  protected readonly fechaIso = fechaIso;
  protected readonly minutosEntre = minutosEntre;
  protected readonly duracionTexto = duracionTexto;

  protected readonly candidatas = new Carga<Candidata[]>();
  protected readonly paciente = new Carga<Paciente>();
  protected readonly elegida = signal<Candidata | null>(null);
  protected readonly inicios = signal<string[]>([]);
  protected readonly inicio = signal('');
  protected readonly enviando = signal(false);
  protected readonly error = signal('');

  ngOnInit(): void {
    this.buscar();
  }

  private buscar(): void {
    const siguiente = sumarDias(fechaIso(this.hueco().inicio), 1);
    void this.candidatas.ejecutar(async () =>
      citasQueCaben(this.hueco(), await this.api.citas(inicioDelDia(siguiente), inicioDelDia(sumarDias(siguiente, DIAS_A_BUSCAR)))),
    );
  }

  protected elegir(candidata: Candidata): void {
    this.error.set('');
    this.inicios.set(iniciosPosibles(this.hueco(), candidata.duracion));
    this.inicio.set(this.inicios()[0]);
    this.elegida.set(candidata);
    this.paciente.datos.set(null); // Que no se vea el teléfono de otra persona mientras carga.
    void this.paciente.ejecutar(() => this.api.paciente(candidata.cita.pacienteId));
  }

  protected async adelantar(evento: Event): Promise<void> {
    evento.preventDefault();
    const { cita, duracion } = this.elegida()!;
    this.enviando.set(true);
    this.error.set('');
    try {
      // La API vuelve a comprobar todo: si alguien tomó el hueco antes, responde con el motivo.
      await this.api.reprogramar(cita.id, this.inicio(), duracion);
      this.avisos.mostrar(`Cita de ${cita.paciente} adelantada.`);
      this.adelantada.emit();
    } catch (e) {
      this.error.set(mensajeDeError(e));
    } finally {
      this.enviando.set(false);
    }
  }
}
