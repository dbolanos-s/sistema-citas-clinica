import { Component, OnDestroy, computed, effect, inject, signal, untracked } from '@angular/core';

import { ApiService } from '../../core/api.service';
import { Carga } from '../../core/carga';
import { aMinutos, diaDeLaSemana, diaLargo, fechaIso, hora, inicioDelDia, minutosEntre, sumarDias } from '../../core/fechas';
import { BloqueHorario, Cita, Medico } from '../../core/modelos';
import { SesionService } from '../../core/sesion.service';
import { DetalleCita } from './detalle-cita';
import { FormularioCita } from './formulario-cita';

const MINUTOS_POR_FILA = 15;

interface Columna {
  medico: Medico;
  bloques: { filas: string; texto: string }[];
  citas: { cita: Cita; filas: string; corta: boolean; sinMotivo: boolean }[];
}

@Component({
  selector: 'app-agenda',
  imports: [DetalleCita, FormularioCita],
  templateUrl: './agenda.html',
  styleUrl: './agenda.css',
})
export class Agenda implements OnDestroy {
  private readonly api = inject(ApiService);
  protected readonly sesion = inject(SesionService);
  protected readonly hora = hora;

  protected readonly fecha = signal(fechaIso());
  protected readonly titulo = computed(() => diaLargo(inicioDelDia(this.fecha())));
  protected readonly esHoy = computed(() => this.fecha() === fechaIso(this.ahora()));

  /** Médicos con su horario semanal: cambian poco, se cargan una vez. */
  protected readonly equipo = new Carga<{ medico: Medico; horarios: BloqueHorario[] }[]>();
  protected readonly citas = new Carga<Cita[]>();

  protected readonly seleccionada = signal<Cita | null>(null);
  protected readonly formulario = signal<{ medicoId?: number; cita?: Cita } | null>(null);

  private readonly ahora = signal(new Date());
  private readonly reloj = setInterval(() => this.ahora.set(new Date()), 60_000);

  private readonly vigentes = computed(() => (this.citas.datos() ?? []).filter((c) => c.estado !== 'Cancelada'));
  protected readonly canceladas = computed(() => (this.citas.datos() ?? []).filter((c) => c.estado === 'Cancelada'));

  private readonly bloquesDelDia = computed(() => {
    const dia = diaDeLaSemana(this.fecha());
    return (this.equipo.datos() ?? []).map(({ medico, horarios }) => ({
      medico,
      bloques: horarios.filter((h) => h.dia === dia),
    }));
  });

  /** Primera y última hora visibles: se ajustan a los horarios y citas del día. */
  protected readonly horas = computed(() => {
    const minutos = [
      ...this.bloquesDelDia().flatMap(({ bloques }) => bloques.flatMap((b) => [aMinutos(b.horaInicio), aMinutos(b.horaFin)])),
      ...this.vigentes().flatMap((c) => [aMinutos(hora(c.inicio)), aMinutos(hora(c.fin))]),
    ];
    const primera = Math.floor(Math.min(8 * 60, ...minutos) / 60);
    const ultima = Math.ceil(Math.max(17 * 60, ...minutos) / 60);
    return Array.from({ length: ultima - primera }, (_, i) => primera + i);
  });

  protected readonly totalFilas = computed(() => (this.horas().length * 60) / MINUTOS_POR_FILA);

  protected readonly columnas = computed<Columna[]>(() =>
    this.bloquesDelDia()
      .map(({ medico, bloques }) => ({
        medico,
        bloques: bloques.map((b) => ({
          filas: this.filas(aMinutos(b.horaInicio), aMinutos(b.horaFin) - aMinutos(b.horaInicio)),
          texto: `${b.horaInicio.slice(0, 5)} a ${b.horaFin.slice(0, 5)}`,
        })),
        citas: this.vigentes()
          .filter((c) => c.medicoId === medico.id)
          .map((cita) => {
            const duracion = minutosEntre(cita.inicio, cita.fin);
            return { cita, filas: this.filas(aMinutos(hora(cita.inicio)), duracion), corta: duracion < 30, sinMotivo: duracion < 45 };
          }),
      }))
      // Un médico inactivo solo aparece si tuvo citas ese día.
      .filter((c) => c.medico.activo || c.citas.length > 0),
  );

  /** Posición de la línea "ahora", en porcentaje. Null si no se ve. */
  protected readonly lineaAhora = computed(() => {
    const minutos = aMinutos(hora(this.ahora())) - this.horas()[0] * 60;
    const porcentaje = (minutos / (this.horas().length * 60)) * 100;
    return this.esHoy() && porcentaje >= 0 && porcentaje <= 100 ? porcentaje : null;
  });

  constructor() {
    this.cargarEquipo();
    // effect = useEffect: se repite cuando cambia la fecha.
    effect(() => {
      const fecha = this.fecha();
      untracked(() => this.cargarCitas(fecha));
    });
  }

  ngOnDestroy(): void {
    clearInterval(this.reloj);
  }

  protected cargarEquipo(): void {
    const propio = this.sesion.usuario()?.medicoId;
    this.equipo.ejecutar(async () => {
      const medicos = (await this.api.medicos(true)).filter((m) => !propio || m.id === propio);
      return Promise.all(medicos.map(async (medico) => ({ medico, horarios: await this.api.horarios(medico.id) })));
    });
  }

  protected cargarCitas(fecha = this.fecha()): void {
    this.citas.ejecutar(() => this.api.citas(inicioDelDia(fecha), inicioDelDia(sumarDias(fecha, 1))));
  }

  protected mover(dias: number): void {
    this.fecha.update((f) => sumarDias(f, dias));
  }

  protected elegirFecha(valor: string): void {
    if (valor) this.fecha.set(valor);
  }

  protected irAHoy(): void {
    this.fecha.set(fechaIso());
  }

  protected reprogramar(cita: Cita): void {
    this.seleccionada.set(null);
    this.formulario.set({ cita });
  }

  /** Tras guardar, muestra el día donde quedó la cita. */
  protected guardada(cita: Cita): void {
    this.formulario.set(null);
    const dia = fechaIso(cita.inicio);
    if (dia === this.fecha()) this.cargarCitas();
    else this.fecha.set(dia);
  }

  protected cancelada(): void {
    this.seleccionada.set(null);
    this.cargarCitas();
  }

  private filas(inicio: number, duracion: number): string {
    const primera = (inicio - this.horas()[0] * 60) / MINUTOS_POR_FILA + 1;
    return `${primera} / span ${duracion / MINUTOS_POR_FILA}`;
  }
}
