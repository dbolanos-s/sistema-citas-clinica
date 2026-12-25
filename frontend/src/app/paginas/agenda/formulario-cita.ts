import { Component, OnInit, computed, effect, inject, input, output, signal, untracked } from '@angular/core';

import { AvisosService } from '../../compartido/avisos.service';
import { Dialogo } from '../../compartido/dialogo';
import { ApiService } from '../../core/api.service';
import { Carga } from '../../core/carga';
import { mensajeDeError } from '../../core/errores';
import { fechaIso, hora, minutosEntre } from '../../core/fechas';
import { Hueco } from '../../core/huecos';
import { Cita, Espacio, Medico, Paciente } from '../../core/modelos';

/** Sirve para reservar (sin cita) y para reprogramar (con cita). */
@Component({
  selector: 'app-formulario-cita',
  imports: [Dialogo],
  templateUrl: './formulario-cita.html',
})
export class FormularioCita implements OnInit {
  private readonly api = inject(ApiService);
  private readonly avisos = inject(AvisosService);

  readonly cita = input<Cita>();
  /** Si se abre desde un hueco, el médico, la fecha y la hora ya vienen elegidos. */
  readonly hueco = input<Hueco>();
  readonly fechaInicial = input.required<string>();
  readonly cerrado = output<void>();
  readonly guardada = output<Cita>();

  protected readonly hora = hora;
  protected readonly hoy = fechaIso();
  protected readonly duraciones = [15, 30, 45, 60, 90, 120];

  protected readonly medicos = new Carga<Medico[]>();
  protected readonly pacientes = new Carga<Paciente[]>();
  protected readonly espacios = new Carga<Espacio[]>();

  protected readonly medicoId = signal<number | null>(null);
  protected readonly pacienteId = signal<number | null>(null);
  protected readonly fecha = signal('');
  protected readonly duracion = signal(30);
  protected readonly inicio = signal('');
  protected readonly motivo = signal('');

  protected readonly enviando = signal(false);
  protected readonly error = signal('');
  protected readonly titulo = computed(() => (this.cita() ? 'Reprogramar cita' : 'Reservar cita'));
  private espera?: ReturnType<typeof setTimeout>;

  constructor() {
    // Al cambiar médico, fecha o duración, se piden otra vez los espacios libres.
    effect(() => {
      this.medicoId();
      this.fecha();
      this.duracion();
      untracked(() => void this.cargarEspacios());
    });
  }

  ngOnInit(): void {
    const cita = this.cita();
    if (cita) {
      this.medicoId.set(cita.medicoId);
      this.pacienteId.set(cita.pacienteId);
      this.fecha.set(fechaIso(cita.inicio));
      this.duracion.set(minutosEntre(cita.inicio, cita.fin));
    } else {
      this.fecha.set(this.fechaInicial() < this.hoy ? this.hoy : this.fechaInicial());
      const hueco = this.hueco();
      if (hueco) {
        this.medicoId.set(hueco.medicoId);
        this.duracion.set(Math.min(30, hueco.minutos));
      }
      void this.medicos.ejecutar(() => this.api.medicos());
      void this.buscarPacientes('');
    }
  }

  protected async cargarEspacios(): Promise<void> {
    const medicoId = this.medicoId();
    const fecha = this.fecha();
    this.inicio.set('');
    if (medicoId && fecha) {
      await this.espacios.ejecutar(() => this.api.disponibilidad(medicoId, fecha, this.duracion(), this.cita()?.id));
      const hueco = this.hueco();
      const sugerida = hueco && this.espacios.datos()?.find((e) => Date.parse(e.inicio) === Date.parse(hueco.inicio));
      if (sugerida && !this.inicio()) this.inicio.set(sugerida.inicio);
    }
  }

  /** Espera a que se deje de escribir antes de consultar. */
  protected alEscribir(texto: string): void {
    clearTimeout(this.espera);
    this.espera = setTimeout(() => this.buscarPacientes(texto), 300);
  }

  private async buscarPacientes(texto: string): Promise<void> {
    await this.pacientes.ejecutar(async () => (await this.api.pacientes(texto, 1, 50)).elementos);
    const encontrados = this.pacientes.datos() ?? [];
    if (!encontrados.some((p) => p.id === this.pacienteId())) this.pacienteId.set(null);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    const falta = this.loQueFalta();
    if (falta) {
      this.error.set(falta);
      return;
    }

    this.enviando.set(true);
    this.error.set('');
    try {
      const actual = this.cita();
      const resultado = actual
        ? await this.api.reprogramar(actual.id, this.inicio(), this.duracion())
        : await this.api.reservar({
            medicoId: this.medicoId()!,
            pacienteId: this.pacienteId()!,
            inicio: this.inicio(),
            duracionMinutos: this.duracion(),
            motivo: this.motivo().trim(),
          });
      this.avisos.mostrar(actual ? 'Cita reprogramada.' : 'Cita reservada.');
      this.guardada.emit(resultado);
    } catch (e) {
      // Puede que otra persona haya tomado ese espacio: se muestra el motivo y se actualiza la lista.
      this.error.set(mensajeDeError(e));
      void this.cargarEspacios();
    } finally {
      this.enviando.set(false);
    }
  }

  private loQueFalta(): string {
    if (!this.medicoId()) return 'Elige un médico.';
    if (!this.pacienteId()) return 'Elige un paciente.';
    if (!this.inicio()) return 'Elige una hora disponible.';
    if (!this.cita() && !this.motivo().trim()) return 'Escribe el motivo de la cita.';
    return '';
  }
}
