// Las horas se muestran siempre en la zona de la clínica, aunque el navegador esté en otra.
// La zona la decide la API (Clinica:ZonaHoraria) y llega al iniciar sesión.
let zona: string;
let formatoHora: Intl.DateTimeFormat;
let formatoDia: Intl.DateTimeFormat;
let formatoIso: Intl.DateTimeFormat;
let formatoDesfase: Intl.DateTimeFormat;

/** Crear un formato es lento: se crean una vez por zona y no en cada llamada. */
export function usarZona(nueva: string): void {
  if (nueva === zona) return;
  formatoHora = new Intl.DateTimeFormat('es-EC', { timeZone: nueva, hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });
  formatoDia = new Intl.DateTimeFormat('es-EC', { timeZone: nueva, weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });
  formatoIso = new Intl.DateTimeFormat('en-CA', { timeZone: nueva, year: 'numeric', month: '2-digit', day: '2-digit' });
  formatoDesfase = new Intl.DateTimeFormat('en-US', { timeZone: nueva, timeZoneName: 'longOffset' });
  zona = nueva; // Al final: si la zona no existe, Intl lanza un error y se conserva la anterior.
}
usarZona('UTC'); // Solo hasta iniciar sesión: antes no se muestra ninguna hora.

/** "2027-01-04" en hora de la clínica. */
export const fechaIso = (d: Date | string = new Date()): string => formatoIso.format(new Date(d));

/** "09:30" */
export const hora = (instante: string | Date): string => formatoHora.format(new Date(instante));

/** "lunes, 4 de enero de 2027" */
export const diaLargo = (instante: string): string => formatoDia.format(new Date(instante));

/** "-05:00" en ese momento. En zonas con horario de verano cambia durante el año. */
function desfase(momento: number): string {
  const texto = formatoDesfase.formatToParts(momento).find((p) => p.type === 'timeZoneName')!.value; // "GMT-05:00"
  return texto.slice(3) || '+00:00'; // UTC llega como "GMT", sin números.
}

/** Esa fecha y esa hora de la clínica, como instante con desfase: "2027-01-04T09:30:00-05:00". */
export function instante(fecha: string, minutos: number): string {
  const local = `${fecha}T${dos(Math.floor(minutos / 60))}:${dos(minutos % 60)}:00`;
  // El desfase depende del instante, y el instante del desfase. Se parte de una aproximación y se corrige
  // una vez: solo importa en las horas cercanas a un cambio de horario.
  const aproximado = desfase(Date.parse(`${local}Z`));
  return local + desfase(Date.parse(local + aproximado));
}

/** Medianoche de esa fecha en la clínica. */
export const inicioDelDia = (fecha: string): string => instante(fecha, 0);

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

const dos = (n: number): string => String(n).padStart(2, '0');

export const minutosEntre = (inicio: string, fin: string): number =>
  (new Date(fin).getTime() - new Date(inicio).getTime()) / 60_000;

/** Fecha sin hora: "1993-04-06" → "6 de abril de 1993". */
export const fechaSimple = (fecha: string): string =>
  new Intl.DateTimeFormat('es-EC', { timeZone: 'UTC', dateStyle: 'long' }).format(new Date(`${fecha}T12:00:00Z`));
