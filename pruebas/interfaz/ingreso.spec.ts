import { CLAVE_SESION, CONTRASENA, expect, test } from './apoyo';

test.describe('Inicio de sesión', () => {
  test.beforeEach(({ page }) => page.goto('/ingresar'));

  test('con datos correctos abre la agenda y muestra quién ingresó', async ({ page }) => {
    await page.getByLabel('Correo').fill('recepcion@clinica.example.com');
    await page.getByLabel('Contraseña').fill(CONTRASENA);
    await page.getByRole('button', { name: 'Ingresar' }).click();

    await expect(page).toHaveURL('/agenda');
    await expect(page.getByRole('banner')).toContainText('Rocío Demo');
    await expect(page.getByRole('banner')).toContainText('Recepción');
  });

  test('con la contraseña incorrecta explica el error y no entra', async ({ page }) => {
    await page.getByLabel('Correo').fill('recepcion@clinica.example.com');
    await page.getByLabel('Contraseña').fill('incorrecta');
    await page.getByRole('button', { name: 'Ingresar' }).click();

    await expect(page.getByRole('alert')).toHaveText('Correo o contraseña incorrectos.');
    await expect(page).toHaveURL('/ingresar');
  });

  test('sin datos pide completarlos', async ({ page }) => {
    await page.getByRole('button', { name: 'Ingresar' }).click();
    await expect(page.getByRole('alert')).toHaveText('Escribe un correo válido y tu contraseña.');
  });
});

for (const ruta of ['/agenda', '/pacientes', '/medicos', '/pacientes/1/historial']) {
  test(`sin sesión, ${ruta} lleva al ingreso`, async ({ page }) => {
    await page.goto(ruta);
    await expect(page).toHaveURL('/ingresar');
    await expect(page.getByRole('navigation')).toHaveCount(0);
  });
}

test('si la API rechaza el token, cierra la sesión y avisa', async ({ page, preparar }) => {
  const sesion = await preparar.sesion('recepcion');
  await page.goto('/ingresar');
  await page.evaluate(([clave, valor]) => sessionStorage.setItem(clave, valor), [CLAVE_SESION, JSON.stringify({ ...sesion, token: 'alterado' })]);
  await page.goto('/agenda');

  await expect(page.getByRole('alert')).toHaveText('Tu sesión terminó. Ingresa de nuevo.');
  await expect(page).toHaveURL('/ingresar');
});

test('al salir, el botón Atrás no vuelve a mostrar datos', async ({ page }) => {
  await page.goto('/ingresar');
  await page.getByLabel('Correo').fill('admin@clinica.example.com');
  await page.getByLabel('Contraseña').fill(CONTRASENA);
  await page.getByRole('button', { name: 'Ingresar' }).click();
  await page.getByRole('link', { name: 'Pacientes' }).click();
  await expect(page.getByRole('table')).toBeVisible();

  await page.getByRole('button', { name: 'Salir' }).click();
  await expect(page).toHaveURL('/ingresar');
  await page.goBack();
  await expect(page).toHaveURL('/ingresar');
  await expect(page.getByRole('table')).toHaveCount(0);
});
