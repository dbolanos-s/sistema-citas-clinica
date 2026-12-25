import { APIRequestContext, Locator, Page, test as base, expect } from '@playwright/test';

export { expect };
export type Usuario = 'admin' | 'recepcion' | 'medico1' | 'medico2';
interface Sesion { token: string; expiraEn: string; usuario: { medicoId: number | null; nombreCompleto: string } }
export interface Paciente { id: number; nombres: string; apellidos: string; cedula: string }

export const API = process.env.API_URL!;
export const CONTRASENA = process.env.CONTRASENA_DEMO!;
export const CLAVE_SESION = 'agenda-clinica.sesion'; // La misma que usa sesion.service.ts.
export const MEDICO = 'Dra. Valeria Ficticia'; // medico1: atiende de lunes a viernes, de 8 a 12 y de 14 a 17.

// ---------- Fechas, siempre en hora de Guayaquil ----------

export const instante = (fecha: string, hora: string) => `${fecha}T${hora}:00-05:00`;

/** El día hábil número n desde hoy. Con un número negativo, hacia atrás. */
export function diaHabil(n: number): string {
  const d = new Date(Date.now() - 5 * 3600_000);
  for (let faltan = Math.abs(n); faltan > 0; ) {
    d.setUTCDate(d.getUTCDate() + Math.sign(n));
    if (d.getUTCDay() % 6 !== 0) faltan--;
  }
  return d.toISOString().slice(0, 10);
}

// ---------- Preparar datos por la API: es más rápido que hacerlo con clics ----------

export class Preparar {
  private readonly sesiones = new Map<Usuario, Promise<Sesion>>();
  constructor(private readonly http: APIRequestContext) {}

  sesion(usuario: Usuario): Promise<Sesion> {
    const pendiente = this.sesiones.get(usuario) ?? this.pedir<Sesion>('/api/auth/login', null, {
      correo: `${usuario}@clinica.example.com`, contrasena: CONTRASENA,
    });
    this.sesiones.set(usuario, pendiente);
    return pendiente;
  }

  /** Un paciente con nombre único: así cada prueba encuentra solo sus propios datos. */
  async paciente(): Promise<Paciente> {
    const cedula = '98' + String(Math.floor(Math.random() * 1e8)).padStart(8, '0');
    return this.pedir<Paciente>('/api/pacientes', 'recepcion', {
      cedula, nombres: 'Prueba', apellidos: `Ficticia ${cedula}`, fechaNacimiento: '1990-05-01', telefono: '0000000000',
    });
  }

  /** Como si otra persona lo editara desde su equipo. */
  editarPaciente(paciente: Paciente, cambios: object): Promise<Paciente> {
    return this.pedir<Paciente>(`/api/pacientes/${paciente.id}`, 'recepcion', { ...paciente, ...cambios }, 'put');
  }

  async cita(paciente: Paciente, fecha: string, hora: string, motivo = 'Control'): Promise<{ id: number }> {
    const { usuario } = await this.sesion('medico1');
    return this.pedir('/api/citas', 'recepcion', {
      medicoId: usuario.medicoId, pacienteId: paciente.id, inicio: instante(fecha, hora), duracionMinutos: 30, motivo,
    });
  }

  private async pedir<T>(ruta: string, como: Usuario | null, data: object, metodo: 'post' | 'put' = 'post'): Promise<T> {
    const headers: Record<string, string> = como ? { Authorization: `Bearer ${(await this.sesion(como)).token}` } : {};
    const respuesta = await this.http[metodo](API + ruta, { data, headers });
    if (!respuesta.ok()) throw new Error(`${ruta} respondió ${respuesta.status()}: ${await respuesta.text()}`);
    return (await respuesta.json()) as T;
  }
}

// ---------- Fixtures: lo que cada prueba recibe ya preparado, como en pytest ----------

interface DeCadaPrueba { como: Usuario | null; fecha: string }
interface DelProceso { preparar: Preparar; siguienteFecha: () => string }

export const test = base.extend<DeCadaPrueba, DelProceso>({
  /** Con qué usuario empieza la prueba. Se elige con test.use({ como: 'recepcion' }). */
  como: [null, { option: true }],

  preparar: [async ({ playwright }, usar) => {
    const http = await playwright.request.newContext();
    await usar(new Preparar(http));
    await http.dispose();
  }, { scope: 'worker' }],

  /** Un día distinto para cada prueba: comparten la agenda del médico y no deben chocar. */
  siguienteFecha: [async ({}, usar, info) => {
    let n = 10 + info.workerIndex * 60;
    await usar(() => diaHabil(n++));
  }, { scope: 'worker' }],
  fecha: async ({ siguienteFecha }, usar) => usar(siguienteFecha()),

  page: async ({ page, como, preparar }, usar) => {
    if (como) {
      // Deja la sesión lista antes de que cargue la aplicación. El ingreso con clics se prueba en ingreso.spec.ts.
      const sesion = JSON.stringify(await preparar.sesion(como));
      await page.addInitScript(([clave, valor]) => sessionStorage.setItem(clave, valor), [CLAVE_SESION, sesion]);
    }
    await usar(page);
  },
});

// ---------- Acciones y elementos que se repiten ----------

export async function abrirAgenda(page: Page, fecha?: string): Promise<void> {
  await page.goto('/agenda');
  if (fecha) await page.getByLabel('Ir a una fecha').fill(fecha);
  await expect(page.getByRole('region', { name: MEDICO })).toBeVisible();
}

/** El botón de una cita en la columna del médico, buscado por el nombre del paciente. */
export const citaEnAgenda = (page: Page, paciente: Paciente): Locator =>
  page.getByRole('region', { name: MEDICO }).getByRole('button', { name: `${paciente.nombres} ${paciente.apellidos}` });

export const aviso = (page: Page, texto: string): Locator => page.getByRole('status').filter({ hasText: texto });
