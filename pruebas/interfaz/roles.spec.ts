import { MEDICO, abrirAgenda, aviso, citaEnAgenda, diaHabil, expect, test } from './apoyo';

// Qué ve y qué no ve cada rol. Ocultar un botón no es seguridad: que la API
// también lo prohíba se comprueba en PermisosPorRolTests (integración).

test.describe('Recepción', () => {
  test.use({ como: 'recepcion' });

  test('gestiona citas y pacientes, pero no ve historiales', async ({ page, preparar, fecha }) => {
    const paciente = await preparar.paciente();
    await preparar.cita(paciente, fecha, '09:00');
    await abrirAgenda(page, fecha);
    await expect(page.getByRole('region')).toHaveCount(3); // Una columna por médico.
    await citaEnAgenda(page, paciente).click();
    await expect(page.getByRole('button', { name: 'Reprogramar' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Cancelar cita' })).toBeVisible();
    await expect(page.getByRole('link', { name: 'Ver historial' })).toHaveCount(0);
    await expect(page.getByRole('link', { name: 'Registrar atención' })).toHaveCount(0);

    await page.goto('/pacientes');
    await expect(page.getByRole('button', { name: 'Agregar paciente' })).toBeVisible();
    await expect(page.getByRole('button', { name: /^Editar a/ }).first()).toBeVisible();
    await expect(page.getByRole('link', { name: /^Historial de/ })).toHaveCount(0);
  });

  test('si escribe la dirección de un historial, vuelve a la agenda', async ({ page }) => {
    await page.goto('/pacientes/1/historial');
    await expect(page).toHaveURL('/agenda');
  });

  test('consulta los horarios sin poder cambiarlos', async ({ page }) => {
    await page.goto('/medicos');
    await page.getByRole('button', { name: `Horario de ${MEDICO}` }).click();
    await expect(page.getByRole('group', { name: 'Lunes' })).toContainText('08:00 a 12:00');
    await expect(page.getByRole('button', { name: 'Guardar horario' })).toHaveCount(0);
    await expect(page.getByRole('button', { name: 'Agregar médico' })).toHaveCount(0);
    await expect(page.getByRole('button', { name: /^Editar a/ })).toHaveCount(0);
  });

  test('agrega un paciente y lo encuentra por su cédula', async ({ page }) => {
    const cedula = '97' + String(Math.floor(Math.random() * 1e8)).padStart(8, '0');
    await page.goto('/pacientes');
    await page.getByRole('button', { name: 'Agregar paciente' }).click();
    await page.getByLabel('Nombres').fill('Nueva');
    await page.getByLabel('Apellidos').fill('Persona');
    await page.getByRole('textbox', { name: /^Cédula/ }).fill(cedula);
    await page.getByLabel('Fecha de nacimiento').fill('1990-05-01');
    await page.getByLabel('Teléfono').fill('0000000000');
    await page.getByRole('button', { name: 'Guardar paciente' }).click();
    await expect(aviso(page, 'Paciente guardado.')).toBeVisible();

    await page.getByLabel('Buscar por nombre o cédula').fill(cedula);
    await expect(page.getByRole('row', { name: cedula })).toContainText('Persona, Nueva');
    await expect(page.getByRole('row')).toHaveCount(2); // Encabezado y resultado.
  });

  test('si otra persona editó al paciente, avisa y no pisa su cambio', async ({ page, preparar }) => {
    const paciente = await preparar.paciente();
    await page.goto('/pacientes');
    await page.getByLabel('Buscar por nombre o cédula').fill(paciente.cedula);
    const editar = page.getByRole('button', { name: /^Editar a/ });
    await expect(editar).toHaveCount(1);
    await editar.click();
    await preparar.editarPaciente(paciente, { telefono: '1111111' }); // Mientras el formulario está abierto.

    await page.getByLabel('Correo (opcional)').fill('tarde@example.com');
    await page.getByRole('button', { name: 'Guardar paciente' }).click();
    await expect(page.getByRole('alert')).toContainText('Otra persona modificó este paciente');

    // Al volver, la lista ya muestra los datos actuales y se puede editar sobre ellos.
    await page.getByRole('button', { name: 'Volver' }).click();
    const fila = page.getByRole('row', { name: paciente.cedula });
    await expect(fila).toContainText('1111111');
    await editar.click();
    await page.getByLabel('Correo (opcional)').fill('tarde@example.com');
    await page.getByRole('button', { name: 'Guardar paciente' }).click();
    await expect(aviso(page, 'Paciente guardado.')).toBeVisible();
    await expect(fila).toContainText('tarde@example.com');
    await expect(fila).toContainText('1111111');
  });
});

test.describe('Médico', () => {
  test.use({ como: 'medico1' });

  test('ve solo su agenda y no puede cambiar citas', async ({ page, preparar, fecha }) => {
    const paciente = await preparar.paciente();
    await preparar.cita(paciente, fecha, '09:00');
    await abrirAgenda(page, fecha);
    await expect(page.getByRole('region')).toHaveCount(1);
    await expect(page.getByRole('button', { name: 'Reservar cita' })).toHaveCount(0);

    await citaEnAgenda(page, paciente).click();
    await expect(page.getByRole('link', { name: 'Ver historial' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Reprogramar' })).toHaveCount(0);
    await expect(page.getByRole('button', { name: 'Cancelar cita' })).toHaveCount(0);
  });

  test('ve solo a sus pacientes', async ({ page, preparar, fecha }) => {
    const [suyo, ajeno] = [await preparar.paciente(), await preparar.paciente()];
    await preparar.cita(suyo, fecha, '09:00');
    await page.goto('/pacientes');
    await expect(page.getByRole('heading', { name: 'Mis pacientes' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Agregar paciente' })).toHaveCount(0);

    const buscar = page.getByLabel('Buscar por nombre o cédula');
    await buscar.fill(suyo.cedula);
    await expect(page.getByRole('row', { name: suyo.cedula })).toBeVisible();
    await buscar.fill(ajeno.cedula);
    await expect(page.getByText('Ningún paciente coincide con la búsqueda.')).toBeVisible();

    await page.goto(`/pacientes/${ajeno.id}/historial`);
    await expect(page.getByRole('alert')).toContainText('Solo puedes acceder a tus pacientes.');
  });

  test('agrega una entrada al historial', async ({ page, preparar, fecha }) => {
    const paciente = await preparar.paciente();
    await preparar.cita(paciente, fecha, '09:00');
    await page.goto(`/pacientes/${paciente.id}/historial`);
    await page.getByRole('button', { name: 'Guardar entrada' }).click();
    await expect(page.getByRole('alert')).toHaveText('Escribe el diagnóstico y el tratamiento.');

    await page.getByLabel('Diagnóstico').fill('Diagnóstico ficticio');
    await page.getByLabel('Tratamiento').fill('Reposo');
    await page.getByRole('button', { name: 'Guardar entrada' }).click();
    await expect(aviso(page, 'Entrada guardada.')).toBeVisible();
    await expect(page.getByRole('article')).toContainText('Diagnóstico ficticio');
  });

  test('desde una cita pasada puede registrar la atención', async ({ page }) => {
    await abrirAgenda(page, diaHabil(-1)); // Los datos ficticios incluyen una cita pendiente ese día.
    await page.getByRole('button', { name: 'Carla Simulada Mora' }).click();
    await page.getByRole('link', { name: 'Registrar atención' }).click();
    await expect(page.getByRole('region', { name: 'Registrar atención' })).toContainText('Al guardar quedará como atendida.');
  });
});

test.describe('Administrador', () => {
  test.use({ como: 'admin' });

  test('gestiona médicos y lee historiales, pero no escribe en ellos', async ({ page }) => {
    await page.goto('/medicos');
    await expect(page.getByRole('button', { name: 'Agregar médico' })).toBeVisible();
    await expect(page.getByRole('button', { name: `Editar a ${MEDICO}` })).toBeVisible();
    await page.getByRole('button', { name: `Horario de ${MEDICO}` }).click();
    await expect(page.getByRole('button', { name: 'Guardar horario' })).toBeVisible();

    await page.goto('/pacientes');
    await page.getByLabel('Buscar por nombre o cédula').fill('9900000001');
    await page.getByRole('link', { name: 'Historial de Ana Lucía Inventada Ríos' }).click();
    await expect(page.getByRole('article').first()).toContainText('Control sin hallazgos (ejemplo)');
    await expect(page.getByRole('button', { name: 'Guardar entrada' })).toHaveCount(0);
  });
});
