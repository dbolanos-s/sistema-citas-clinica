import { abrirAgenda, expect, test } from './apoyo';

// Las demás pruebas buscan textos y botones, que existen aunque la página se vea rota. Esto ocurrió:
// la política de seguridad de Nginx bloqueó la hoja de estilos y todas las demás pruebas pasaban.
test.describe('La página carga completa', () => {
  test.use({ como: 'recepcion' });

  test('sin errores en la consola y con sus estilos', async ({ page }) => {
    const errores: string[] = [];
    page.on('console', (m) => m.type() === 'error' && errores.push(m.text()));
    page.on('pageerror', (e) => errores.push(e.message));

    await abrirAgenda(page);

    expect(errores).toEqual([]);
    const sinAplicar = page.locator('link[rel="stylesheet"]:not([media="all"])[media]');
    await expect(sinAplicar).toHaveCount(0);
  });
});
