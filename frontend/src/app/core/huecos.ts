import { aMinutos, diaDeLaSemana, fechaIso, hora, minutosEntre } from './fechas';
import { BloqueHorario, Cita } from './modelos';

const INTERVALO = 15; // La API solo acepta citas en múltiplos de 15 minutos.

/** Tiempo libre seguido en la agenda de un médico. */
export interface Hueco {
  medicoId: number;
  inicio: string;
  fin: string;
  minutos: number;
  /** Citas canceladas que dejaron libre todo o parte de este hueco. */
  liberadoPor: Cita[];
}

/**
 * Huecos de un médico en un día: su horario menos sus citas vigentes.
 * Un hueco cuenta todo el tiempo seguido: si se cancela una cita de 30 minutos y al lado
 * había 45 libres, es un solo hueco de 75. Lo que ya pasó no cuenta.
 */
export function calcularHuecos(
  medicoId: number, fecha: string, horarios: BloqueHorario[], citas: Cita[], ahora: Date,
): Hueco[] {
  const hoy = fechaIso(ahora);
  if (fecha < hoy) return [];
  // Una cita debe empezar después de ahora: a las 10:00 en punto, la primera posible es 10:15.
  const minimo = fecha === hoy ? alIntervalo(aMinutos(hora(ahora)) + 1) : 0;

  const delDia = citas.filter((c) => c.medicoId === medicoId && fechaIso(c.inicio) === fecha);
  const ocupado = delDia
    .filter((c) => c.estado !== 'Cancelada')
    .map((c) => rango(c))
    .sort((a, b) => a.desde - b.desde);
  const canceladas = delDia.filter((c) => c.estado === 'Cancelada');

  const huecos: Hueco[] = [];
  const agregar = (desde: number, hasta: number) => {
    if (hasta - desde < INTERVALO) return;
    huecos.push({
      medicoId,
      inicio: instante(fecha, desde),
      fin: instante(fecha, hasta),
      minutos: hasta - desde,
      liberadoPor: canceladas.filter((c) => rango(c).desde < hasta && rango(c).hasta > desde),
    });
  };

  const bloques = horarios
    .filter((h) => h.dia === diaDeLaSemana(fecha))
    .sort((a, b) => aMinutos(a.horaInicio) - aMinutos(b.horaInicio));
  for (const bloque of bloques) {
    const cierre = aMinutos(bloque.horaFin);
    let libreDesde = Math.max(aMinutos(bloque.horaInicio), minimo);
    for (const cita of ocupado) {
      if (cita.hasta <= libreDesde || cita.desde >= cierre) continue;
      agregar(libreDesde, cita.desde);
      libreDesde = alIntervalo(cita.hasta);
    }
    agregar(libreDesde, cierre);
  }
  return huecos;
}

/** Primero lo recién liberado; después, lo más largo. */
export const porUrgencia = (a: Hueco, b: Hueco): number =>
  Number(b.liberadoPor.length > 0) - Number(a.liberadoPor.length > 0) || b.minutos - a.minutos || a.inicio.localeCompare(b.inicio);

export interface Candidata {
  cita: Cita;
  duracion: number;
  diasAntes: number;
}

/**
 * Citas futuras del mismo médico que caben en el hueco: primero las que más lo aprovechan y,
 * si empatan, las de quien más días gana. Las del mismo día no entran: solo moverían el hueco.
 */
export function citasQueCaben(hueco: Hueco, citas: Cita[]): Candidata[] {
  const dia = fechaIso(hueco.inicio);
  return citas
    .filter((c) => c.medicoId === hueco.medicoId && c.estado === 'Programada' && fechaIso(c.inicio) > dia)
    .map((cita) => ({
      cita,
      duracion: minutosEntre(cita.inicio, cita.fin),
      diasAntes: Math.round((Date.parse(fechaIso(cita.inicio)) - Date.parse(dia)) / 86_400_000),
    }))
    .filter((c) => c.duracion <= hueco.minutos)
    .sort((a, b) => b.duracion - a.duracion || b.diasAntes - a.diasAntes);
}

/** Horas en que puede empezar una cita de esa duración dentro del hueco. */
export function iniciosPosibles(hueco: Hueco, duracion: number): string[] {
  const total = Math.floor((hueco.minutos - duracion) / INTERVALO) + 1;
  const primero = aMinutos(hora(hueco.inicio));
  return Array.from({ length: Math.max(0, total) }, (_, i) => instante(fechaIso(hueco.inicio), primero + i * INTERVALO));
}

/** 75 → "1 h 15 min" */
export function duracionTexto(minutos: number): string {
  const h = Math.floor(minutos / 60);
  const m = minutos % 60;
  return [h && `${h} h`, m && `${m} min`].filter(Boolean).join(' ') || '0 min';
}

const alIntervalo = (minutos: number): number => Math.ceil(minutos / INTERVALO) * INTERVALO;
const rango = (c: Cita) => {
  const desde = aMinutos(hora(c.inicio));
  return { desde, hasta: desde + minutosEntre(c.inicio, c.fin) };
};
const dos = (n: number): string => String(n).padStart(2, '0');
const instante = (fecha: string, minutos: number): string =>
  `${fecha}T${dos(Math.floor(minutos / 60))}:${dos(minutos % 60)}:00-05:00`;
