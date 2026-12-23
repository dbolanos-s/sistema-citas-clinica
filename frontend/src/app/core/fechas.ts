// La clínica trabaja en hora de Guayaquil. Se usa siempre esa zona, aunque el
// navegador esté en otra. Ecuador continental no cambia de hora: siempre es UTC-5.
const ZONA = 'America/Guayaquil';
const DESFASE = '-05:00';

const formatoHora = new Intl.DateTimeFormat('es-EC', { timeZone: ZONA, hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });
const formatoDia = new Intl.DateTimeFormat('es-EC', { timeZone: ZONA, weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });
const formatoIso = new Intl.DateTimeFormat('en-CA', { timeZone: ZONA, year: 'numeric', month: '2-digit', day: '2-digit' });

/** "2027-01-04" en hora de la clínica. */
export const fechaIso = (d: Date | string = new Date()): string => formatoIso.format(new Date(d));

/** "09:30" */
export const hora = (instante: string | Date): string => formatoHora.format(new Date(instante));

/** "lunes, 4 de enero de 2027" */
export const diaLargo = (instante: string): string => formatoDia.format(new Date(instante));

/** Medianoche de esa fecha en la clínica, como instante con desfase. */
export const inicioDelDia = (fecha: string): string => `${fecha}T00:00:00${DESFASE}`;

export function sumarDias(fecha: string, dias: number): string {
  const d = new Date(`${fecha}T12:00:00Z`); // Mediodía UTC: evita saltos de día.
  d.setUTCDate(d.getUTCDate() + dias);
  return d.toISOString().slice(0, 10);
}

/** 0 = domingo … 6 = sábado. */
export const diaDeLaSemana = (fecha: string): number => new Date(`${fecha}T12:00:00Z`).getUTCDay();

/** El lunes de la semana de esa fecha. */
export const lunesDe = (fecha: string): string => sumarDias(fecha, -((diaDeLaSemana(fecha) + 6) % 7));

/** "lun 4" o "lun, 4 de ene" para espacios pequeños. */
export const diaCorto = (fecha: string, conMes = false): string =>
  new Intl.DateTimeFormat('es-EC', { timeZone: 'UTC', weekday: 'short', day: 'numeric', ...(conMes && { month: 'short' }) }).format(
    new Date(`${fecha}T12:00:00Z`),
  );

/** Años cumplidos hoy. */
export function edad(nacimiento: string, hoy = fechaIso()): number {
  const [a, b] = [nacimiento, hoy].map((f) => f.split('-').map(Number));
  return b[0] - a[0] - Number(b[1] < a[1] || (b[1] === a[1] && b[2] < a[2]));
}

/** Minutos desde la medianoche: "08:30" o "08:30:00" → 510. */
export function aMinutos(horaTexto: string): number {
  const [h, m] = horaTexto.split(':').map(Number);
  return h * 60 + m;
}

export const minutosEntre = (inicio: string, fin: string): number =>
  (new Date(fin).getTime() - new Date(inicio).getTime()) / 60_000;

/** Fecha sin hora: "1993-04-06" → "6 de abril de 1993". */
export const fechaSimple = (fecha: string): string =>
  new Intl.DateTimeFormat('es-EC', { timeZone: 'UTC', dateStyle: 'long' }).format(new Date(`${fecha}T12:00:00Z`));
