import AxeBuilder from '@axe-core/playwright';
import { Page } from '@playwright/test';
import { MEDICO, Usuario, abrirAgenda, citaEnAgenda, expect, test } from './apoyo';

// axe encuentra problemas que se pueden detectar automáticamente: contraste, etiquetas, roles…
// No reemplaza una revisión manual con teclado y lector de pantalla.
async function sinProblemas(page: Page): Promise<void> {
  const { violations } = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
  expect(violations.map((v) => `${v.id}: ${v.help} → ${v.nodes.map((n) => n.target.join(' ')).join(', ')}`)).toEqual([]);
}

const abrir = (page: Page, nombre: string | RegExp) => page.getByRole('button', { name: nombre }).first().click();

const pantallas: { nombre: string; como: Usuario | null; llegar: (page: Page) => Promise<void> }[] = [
  { nombre: 'ingreso', como: null, llegar: async (page) => { await page.goto('/ingresar'); await expect(page.getByRole('button', { name: 'Ingresar' })).toBeVisible(); } },
  { nombre: 'ingreso con error', como: null, llegar: async (page) => { await page.goto('/ingresar'); await abrir(page, 'Ingresar'); await expect(page.getByRole('alert')).toBeVisible(); } },
  { nombre: 'pacientes', como: 'admin', llegar: async (page) => { await page.goto('/pacientes'); await expect(page.getByRole('table')).toBeVisible(); } },
  { nombre: 'agregar paciente', como: 'admin', llegar: async (page) => { await page.goto('/pacientes'); await abrir(page, 'Agregar paciente'); await expect(page.getByRole('dialog')).toBeVisible(); } },
  { nombre: 'médicos', como: 'admin', llegar: async (page) => { await page.goto('/medicos'); await expect(page.getByRole('heading', { name: MEDICO })).toBeVisible(); } },
  { nombre: 'agregar médico', como: 'admin', llegar: async (page) => { await page.goto('/medicos'); await abrir(page, 'Agregar médico'); await expect(page.getByRole('dialog')).toBeVisible(); } },
  { nombre: 'editar horario', como: 'admin', llegar: async (page) => { await page.goto('/medicos'); await abrir(page, `Horario de ${MEDICO}`); await expect(page.getByRole('group', { name: 'Lunes' })).toBeVisible(); } },
  { nombre: 'historial con formulario', como: 'medico1', llegar: async (page) => { await page.goto('/pacientes/1/historial'); await expect(page.getByRole('article').first()).toBeVisible(); } },
];

for (const { nombre, como, llegar } of pantallas) {
  test.describe(() => {
    test.use({ como });
    test(`sin problemas detectables: ${nombre}`, async ({ page }) => {
      await llegar(page);
      await sinProblemas(page);
    });
  });
}

test.describe(() => {
  test.use({ como: 'recepcion' });

  for (const [equipo, viewport] of [['escritorio', { width: 1280, height: 800 }], ['teléfono', { width: 375, height: 812 }]] as const) {
    test(`sin problemas detectables: agenda, detalle, hueco y reserva en ${equipo}`, async ({ page, preparar, fecha }) => {
      await page.setViewportSize(viewport);
      const paciente = await preparar.paciente();
      await preparar.cita(paciente, fecha, '09:00');
      await abrirAgenda(page, fecha);
      await expect(citaEnAgenda(page, paciente)).toBeVisible();
      await sinProblemas(page);

      await citaEnAgenda(page, paciente).click();
      await sinProblemas(page);
      await page.keyboard.press('Escape');

      await page.getByRole('region', { name: MEDICO }).getByRole('button', { name: /libres/ }).first().click();
      await expect(page.getByRole('dialog').getByRole('list')).toBeVisible();
      await sinProblemas(page);
      await page.keyboard.press('Escape');

      await abrir(page, 'Reservar cita');
      await page.getByRole('dialog').getByLabel('Médico').selectOption({ label: `${MEDICO} (Medicina general)` });
      await expect(page.getByRole('radio').first()).toBeAttached();
      await sinProblemas(page);
    });
  }
});
