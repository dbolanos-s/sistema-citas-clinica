import { Page } from '@playwright/test';
import { MEDICO, abrirAgenda, aviso, citaEnAgenda, expect, test } from './apoyo';

// Lo que distingue a Cabida: ver el tiempo libre y ayudar a llenarlo.
// El cálculo de los huecos se prueba en frontend/src/app/core/huecos.spec.ts.

const hueco = (page: Page, horas: string) => page.getByRole('region', { name: MEDICO }).getByRole('button', { name: horas });
const dialogo = (page: Page) => page.getByRole('dialog');

test.describe('Recepción', () => {
  test.use({ como: 'recepcion' });

  test('reservar en un hueco: el médico, la fecha y la hora ya vienen elegidos', async ({ page, preparar, fecha }) => {
    const paciente = await preparar.paciente();
    await abrirAgenda(page, fecha);
    await hueco(page, '14:00 a 17:00').click();
    await dialogo(page).getByRole('button', { name: 'Reservar en este hueco' }).click();

    await expect(dialogo(page).getByRole('radio', { name: '14:00' })).toBeChecked();
    await expect(dialogo(page).getByLabel('Fecha')).toHaveValue(fecha);
    await dialogo(page).getByLabel('Buscar paciente').fill(paciente.cedula);
    await dialogo(page).getByRole('combobox', { name: /^Paciente/ }).selectOption({ label: `${paciente.apellidos}, ${paciente.nombres}` });
    await dialogo(page).getByLabel('Motivo').fill('Control');
    await dialogo(page).getByRole('button', { name: 'Reservar cita' }).click();

    await expect(citaEnAgenda(page, paciente)).toContainText('14:00 a 14:30');
    await expect(hueco(page, '14:30 a 17:00')).toBeVisible();
  });

  test('al cancelar, suma el tiempo de al lado y pone ese hueco primero', async ({ page, preparar, fecha }) => {
    const paciente = await preparar.paciente();
    await preparar.cita(paciente, fecha, '08:30');
    await preparar.cita(paciente, fecha, '09:00');
    await preparar.cita(paciente, fecha, '10:15');
    await abrirAgenda(page, fecha);
    await expect(hueco(page, '09:30 a 10:15')).toContainText('45 min libres');

    await page.getByRole('region', { name: MEDICO }).getByRole('button', { name: '09:00 a 09:30' }).click();
    await dialogo(page).getByRole('button', { name: 'Cancelar cita' }).click();
    await dialogo(page).getByLabel('¿Por qué se cancela?').fill('Viaje');
    await dialogo(page).getByRole('button', { name: 'Cancelar cita' }).click();

    await expect(hueco(page, '09:00 a 10:15')).toContainText('1 h 15 min libres');
    const primero = page.getByRole('complementary').getByRole('listitem').first();
    await expect(primero).toContainText('09:00 a 10:15');
    await expect(primero).toContainText('Se liberó por una cancelación');
    await primero.getByRole('button').click();
    await expect(dialogo(page)).toContainText('Con el tiempo libre de al lado suman 1 h 15 min.');
  });

  test('adelantar una cita: muestra el teléfono y la mueve al confirmar', async ({ page, preparar, fecha, siguienteFecha }) => {
    const paciente = await preparar.paciente();
    await preparar.cita(paciente, siguienteFecha(), '11:00');
    await abrirAgenda(page, fecha);
    await hueco(page, '08:00 a 12:00').click();
    await dialogo(page).getByRole('button', { name: `Adelantar a ${paciente.nombres} ${paciente.apellidos}` }).click();
    await expect(dialogo(page).getByRole('link', { name: '0000000000' })).toBeVisible();
    await expect(citaEnAgenda(page, paciente)).toHaveCount(0); // Nada cambia hasta confirmar.

    await dialogo(page).getByLabel('Nueva hora').selectOption({ label: '08:30' });
    await dialogo(page).getByRole('button', { name: 'Aceptó, adelantar cita' }).click();
    await expect(aviso(page, 'adelantada.')).toBeVisible();
    await expect(citaEnAgenda(page, paciente)).toContainText('08:30 a 09:00');
  });

  test('adelantar: si alguien ocupa el hueco antes, avisa y no mueve la cita', async ({ page, preparar, fecha, siguienteFecha }) => {
    const [paciente, otro] = [await preparar.paciente(), await preparar.paciente()];
    await preparar.cita(paciente, siguienteFecha(), '11:00');
    await abrirAgenda(page, fecha);
    await hueco(page, '08:00 a 12:00').click();
    await dialogo(page).getByRole('button', { name: `Adelantar a ${paciente.nombres} ${paciente.apellidos}` }).click();
    await preparar.cita(otro, fecha, '08:00');
    await dialogo(page).getByRole('button', { name: 'Aceptó, adelantar cita' }).click();
    await expect(dialogo(page).getByRole('alert')).toHaveText('El médico ya tiene una cita en ese horario.');
  });

  test('la semana muestra cuánto queda libre cada día y permite cambiar de día', async ({ page, preparar, fecha }) => {
    await preparar.cita(await preparar.paciente(), fecha, '09:00');
    await abrirAgenda(page, fecha);
    const actual = page.locator('[aria-current="date"]');
    await expect(actual).toContainText('14 h 30 min libres'); // 15 h entre los tres médicos, menos la cita.
    await page.getByRole('button', { name: 'Semana siguiente' }).click();
    await expect(page.getByLabel('Ir a una fecha')).not.toHaveValue(fecha);
    await expect(actual).toHaveCount(1);
  });
});

test.describe('Médico', () => {
  test.use({ como: 'medico1' });

  test('ve sus huecos, pero no puede llenarlos', async ({ page, fecha }) => {
    await abrirAgenda(page, fecha);
    await expect(page.getByRole('region', { name: MEDICO })).toContainText('3 h libres');
    await expect(page.getByRole('button', { name: /libres/ }).and(page.getByRole('region').getByRole('button'))).toHaveCount(0);
    await expect(page.getByRole('heading', { name: 'Huecos por llenar' })).toHaveCount(0);
  });
});
