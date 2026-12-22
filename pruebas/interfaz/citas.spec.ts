import { Page } from '@playwright/test';
import { MEDICO, Paciente, abrirAgenda, aviso, citaEnAgenda, expect, test } from './apoyo';

test.use({ como: 'recepcion' });

const horaLibre = (page: Page, hora: string) => page.getByRole('radio', { name: hora });
const dialogo = (page: Page) => page.getByRole('dialog');

async function llenarReserva(page: Page, paciente: Paciente): Promise<void> {
  await page.getByRole('button', { name: 'Reservar cita' }).click();
  await dialogo(page).getByLabel('Médico').selectOption({ label: `${MEDICO} (Medicina general)` });
  await dialogo(page).getByLabel('Buscar paciente').fill(paciente.cedula);
  await dialogo(page).getByRole('combobox', { name: /^Paciente/ }).selectOption({ label: `${paciente.apellidos}, ${paciente.nombres}` });
  await dialogo(page).getByLabel('Motivo').fill('Dolor de cabeza');
}

const confirmar = (page: Page, nombre: string) => dialogo(page).getByRole('button', { name: nombre }).click();

test('reservar: la cita aparece en la agenda a la hora elegida', async ({ page, preparar, fecha }) => {
  const paciente = await preparar.paciente();
  await abrirAgenda(page, fecha);
  await llenarReserva(page, paciente);
  await horaLibre(page, '09:30').click();
  await confirmar(page, 'Reservar cita');

  await expect(aviso(page, 'Cita reservada.')).toBeVisible();
  await expect(dialogo(page)).toHaveCount(0);
  await expect(citaEnAgenda(page, paciente)).toContainText('09:30 a 10:00');
  await page.reload(); // Sigue ahí: se guardó en el servidor, no solo en la pantalla.
  await abrirAgenda(page, fecha);
  await expect(citaEnAgenda(page, paciente)).toContainText('Dolor de cabeza');
});

test('reservar: pide los datos que faltan', async ({ page, fecha }) => {
  await abrirAgenda(page, fecha);
  await page.getByRole('button', { name: 'Reservar cita' }).click();
  await confirmar(page, 'Reservar cita');
  await expect(dialogo(page).getByRole('alert')).toHaveText('Elige un médico.');
});

test('reservar: no ofrece las horas que chocan con otra cita', async ({ page, preparar, fecha }) => {
  const paciente = await preparar.paciente();
  await preparar.cita(paciente, fecha, '09:00');
  await abrirAgenda(page, fecha);
  await llenarReserva(page, paciente);

  await expect(horaLibre(page, '08:30')).toBeVisible();
  await expect(horaLibre(page, '08:45')).toHaveCount(0);
  await expect(horaLibre(page, '09:00')).toHaveCount(0);
  await expect(horaLibre(page, '09:15')).toHaveCount(0);
  await expect(horaLibre(page, '09:30')).toBeVisible();
});

test('reservar: si alguien toma la hora antes, avisa y actualiza la lista', async ({ page, preparar, fecha }) => {
  const [paciente, otro] = [await preparar.paciente(), await preparar.paciente()];
  await abrirAgenda(page, fecha);
  await llenarReserva(page, paciente);
  await horaLibre(page, '10:00').click();
  await preparar.cita(otro, fecha, '10:00'); // Otra persona reserva mientras el formulario está abierto.
  await confirmar(page, 'Reservar cita');

  await expect(dialogo(page).getByRole('alert')).toHaveText('El médico ya tiene una cita en ese horario.');
  await expect(horaLibre(page, '10:00')).toHaveCount(0);
});

test('reprogramar: mueve la cita a otra hora', async ({ page, preparar, fecha }) => {
  const paciente = await preparar.paciente();
  await preparar.cita(paciente, fecha, '08:00');
  await abrirAgenda(page, fecha);
  await citaEnAgenda(page, paciente).click();
  await dialogo(page).getByRole('button', { name: 'Reprogramar' }).click();
  await horaLibre(page, '15:00').click();
  await confirmar(page, 'Reprogramar cita');

  await expect(aviso(page, 'Cita reprogramada.')).toBeVisible();
  await expect(citaEnAgenda(page, paciente)).toHaveCount(1);
  await expect(citaEnAgenda(page, paciente)).toContainText('15:00 a 15:30');
});

test('cancelar: exige un motivo y mueve la cita a las canceladas', async ({ page, preparar, fecha }) => {
  const paciente = await preparar.paciente();
  await preparar.cita(paciente, fecha, '11:00');
  await abrirAgenda(page, fecha);
  await citaEnAgenda(page, paciente).click();
  await confirmar(page, 'Cancelar cita');
  await confirmar(page, 'Cancelar cita');
  await expect(dialogo(page).getByRole('alert')).toHaveText('Escribe el motivo de la cancelación.');

  await dialogo(page).getByLabel('¿Por qué se cancela?').fill('Viaje');
  await confirmar(page, 'Cancelar cita');
  await expect(aviso(page, 'Cita cancelada.')).toBeVisible();
  await expect(citaEnAgenda(page, paciente)).toHaveCount(0);

  await page.getByRole('button', { name: `11:00, ${paciente.nombres} ${paciente.apellidos}` }).click();
  await expect(dialogo(page)).toContainText('Viaje');
  await expect(dialogo(page).getByRole('button', { name: 'Reprogramar' })).toHaveCount(0);
});

test('con el teclado: Escape cierra la ventana y devuelve el foco', async ({ page, fecha }) => {
  await abrirAgenda(page, fecha);
  const boton = page.getByRole('button', { name: 'Reservar cita' });
  await boton.focus();
  await page.keyboard.press('Enter');
  await expect(dialogo(page)).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(dialogo(page)).toHaveCount(0);
  await expect(boton).toBeFocused();
});

test.describe('con el equipo en otra zona horaria', () => {
  test.use({ timezoneId: 'Asia/Tokyo' });

  test('la agenda sigue mostrando la hora de Guayaquil', async ({ page, preparar, fecha }) => {
    const paciente = await preparar.paciente();
    await preparar.cita(paciente, fecha, '16:00'); // En Tokio ya es el día siguiente.
    await abrirAgenda(page, fecha);
    await expect(citaEnAgenda(page, paciente)).toContainText('16:00 a 16:30');
  });
});
