import { Component, ElementRef, OnDestroy, afterRenderEffect, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';

import { ApiService } from '../../core/api.service';
import { Carga } from '../../core/carga';
import { aMinutos, diaCorto, diaDeLaSemana, diaLargo, fechaIso, hora, inicioDelDia, lunesDe, minutosEntre, sumarDias } from '../../core/fechas';
import { Hueco, calcularHuecos, duracionTexto, porUrgencia } from '../../core/huecos';
import { BloqueHorario, Cita, Medico } from '../../core/modelos';
import { SesionService } from '../../core/sesion.service';
import { DetalleCita } from './detalle-cita';
import { FormularioCita } from './formulario-cita';
import { PanelHueco } from './panel-hueco';

const MINUTOS_POR_FILA = 15;

/** Lo que se dibuja en la columna de un médico, en orden: una cita o un hueco. */
interface Pieza {
  clave: string;
  inicio: string;
  filas: string;
  corta: boolean;
  sinMotivo: boolean;
  cita?: Cita;
  hueco?: Hueco;
}

interface Columna {
  medico: Medico;
  bloques: { filas: string; texto: string }[];
  piezas: Pieza[];
}

@Component({
  selector: 'app-agenda',
  imports: [DetalleCita, FormularioCita, PanelHueco],
  templateUrl: './agenda.html',
  styleUrl: './agenda.css',
})
export class Agenda implements OnDestroy {
  private readonly api = inject(ApiService);
  protected readonly sesion = inject(SesionService);
  protected readonly hora = hora;
  protected readonly duracionTexto = duracionTexto;

  protected readonly fecha = signal(fechaIso());
  protected readonly titulo = computed(() => diaLargo(inicioDelDia(this.fecha())));
  protected readonly esHoy = computed(() => this.fecha() === fechaIso(this.ahora()));

  /** Médicos con su horario semanal: cambian poco, se cargan una vez. */
  protected readonly equipo = new Carga<{ medico: Medico; horarios: BloqueHorario[] }[]>();
  /** Las citas de toda la semana, para mostrar también qué días tienen sitio. */
  protected readonly semana = new Carga<{ lunes: string; citas: Cita[] }>();

  protected readonly seleccionada = signal<Cita | null>(null);
  protected readonly formulario = signal<{ cita?: Cita; hueco?: Hueco } | null>(null);
  protected readonly huecoAbierto = signal<Hueco | null>(null);

  private readonly tira = viewChild.required<ElementRef<HTMLElement>>('tira');
  private readonly ahora = signal(new Date());
  private readonly reloj = setInterval(() => this.ahora.set(new Date()), 60_000);

  /** Falso mientras llega otra semana: sin esto se verían huecos que no existen. */
  protected readonly lista = computed(() => this.equipo.datos() !== null && this.semana.datos()?.lunes === lunesDe(this.fecha()));

  private readonly delDia = computed(() => (this.semana.datos()?.citas ?? []).filter((c) => fechaIso(c.inicio) === this.fecha()));
  private readonly vigentes = computed(() => this.delDia().filter((c) => c.estado !== 'Cancelada'));
  protected readonly canceladas = computed(() => this.delDia().filter((c) => c.estado === 'Cancelada'));

  /** Los huecos del día, primero los más urgentes. */
  protected readonly huecos = computed(() => this.huecosDe(this.fecha()).sort(porUrgencia));
  protected readonly minutosLibres = computed(() => sumar(this.huecos()));

  /** Los siete días de la semana, con su ocupación. */
  protected readonly dias = computed(() => {
    const lunes = lunesDe(this.fecha());
    const hoy = fechaIso(this.ahora());
    return Array.from({ length: 7 }, (_, i) => {
      const fecha = sumarDias(lunes, i);
      const citas = (this.semana.datos()?.citas ?? []).filter((c) => c.estado !== 'Cancelada' && fechaIso(c.inicio) === fecha);
      const ocupados = citas.reduce((total, c) => total + minutosEntre(c.inicio, c.fin), 0);
      const libres = sumar(this.huecosDe(fecha));
      const total = ocupados + libres;
      return {
        fecha,
        nombre: diaCorto(fecha),
        esHoy: fecha === hoy,
        ocupacion: total ? (ocupados / total) * 100 : 0,
        vacio: total === 0,
        detalle: this.detalleDelDia(fecha, libres, citas.length),
      };
    });
  });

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
        piezas: [
          ...this.vigentes().filter((c) => c.medicoId === medico.id).map((cita) => this.pieza(`c${cita.id}`, cita, { cita })),
          ...this.huecos().filter((h) => h.medicoId === medico.id).map((hueco) => this.pieza(`h${hueco.inicio}`, hueco, { hueco })),
        ].sort((a, b) => Date.parse(a.inicio) - Date.parse(b.inicio)),
      }))
      // Un médico inactivo solo aparece si tuvo citas ese día.
      .filter((c) => c.medico.activo || c.piezas.some((p) => p.cita)),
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
    // En el teléfono la semana no cabe entera: desplaza la tira hasta el día elegido.
    afterRenderEffect(() => {
      this.dias();
      const tira = this.tira().nativeElement;
      const dia = tira.querySelector<HTMLElement>('[aria-current]')?.parentElement;
      if (dia) tira.scrollLeft = dia.offsetLeft - tira.offsetLeft - (tira.clientWidth - dia.offsetWidth) / 2;
    });
  }

  ngOnDestroy(): void {
    clearInterval(this.reloj);
  }

  protected cargarEquipo(): void {
    const propio = this.sesion.usuario()?.medicoId;
    void this.equipo.ejecutar(async () => {
      const medicos = (await this.api.medicos(true)).filter((m) => !propio || m.id === propio);
      return Promise.all(medicos.map(async (medico) => ({ medico, horarios: await this.api.horarios(medico.id) })));
    });
  }

  protected cargarCitas(fecha = this.fecha()): void {
    const lunes = lunesDe(fecha);
    void this.semana.ejecutar(async () => ({ lunes, citas: await this.api.citas(inicioDelDia(lunes), inicioDelDia(sumarDias(lunes, 7))) }));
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

  protected nombreMedico = (id: number) => this.equipo.datos()?.find((e) => e.medico.id === id)?.medico.nombreCompleto ?? '';

  protected reservarEn(hueco: Hueco): void {
    this.huecoAbierto.set(null);
    this.formulario.set({ hueco });
  }

  /** Al adelantar una cita se sigue viendo el día del hueco, que ahora está ocupado. */
  protected adelantada(): void {
    this.huecoAbierto.set(null);
    this.cargarCitas();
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

  private huecosDe(fecha: string): Hueco[] {
    return (this.equipo.datos() ?? [])
      .filter(({ medico }) => medico.activo)
      .flatMap(({ medico, horarios }) => calcularHuecos(medico.id, fecha, horarios, this.semana.datos()?.citas ?? [], this.ahora()));
  }

  private detalleDelDia(fecha: string, libres: number, citas: number): string {
    if (libres > 0) return `${duracionTexto(libres)} libres`;
    if (citas > 0) return citas === 1 ? '1 cita' : `${citas} citas`;
    const atiende = (this.equipo.datos() ?? []).some((e) => e.medico.activo && e.horarios.some((h) => h.dia === diaDeLaSemana(fecha)));
    return atiende ? 'Sin citas' : 'Sin atención';
  }

  private pieza(clave: string, { inicio, fin }: { inicio: string; fin: string }, contenido: Pick<Pieza, 'cita' | 'hueco'>): Pieza {
    const duracion = minutosEntre(inicio, fin);
    return { clave, inicio, filas: this.filas(aMinutos(hora(inicio)), duracion), corta: duracion < 30, sinMotivo: duracion < 45, ...contenido };
  }

  private filas(inicio: number, duracion: number): string {
    const primera = (inicio - this.horas()[0] * 60) / MINUTOS_POR_FILA + 1;
    return `${primera} / span ${duracion / MINUTOS_POR_FILA}`;
  }
}

const sumar = (huecos: Hueco[]): number => huecos.reduce((total, h) => total + h.minutos, 0);
