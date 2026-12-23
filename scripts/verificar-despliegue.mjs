// Comprueba una aplicación ya desplegada. No escribe nada: sirve también contra la demo pública.
//   URL=https://… VERSION=<commit> CONTRASENA_DEMO=… node scripts/verificar-despliegue.mjs
// VERSION es opcional. Con SOLO_LECTURA=true comprueba además que la demo rechace los cambios.
const { URL: base, VERSION: version, CONTRASENA_DEMO: contrasena, SOLO_LECTURA: soloLectura } = process.env;
if (!base || !contrasena) { console.error('Faltan URL o CONTRASENA_DEMO.'); process.exit(2); }

const pedir = async (ruta, opciones) => fetch(new URL(ruta, base), { ...opciones, signal: AbortSignal.timeout(180_000) });
const enviar = (cuerpo, token) => ({
  method: 'POST', body: JSON.stringify(cuerpo),
  headers: { 'Content-Type': 'application/json', ...(token && { Authorization: `Bearer ${token}` }) },
});

let fallos = 0, token;
async function comprobar(nombre, accion) {
  const inicio = Date.now();
  let detalle = '';
  try { detalle = (await accion()) ?? ''; } catch (e) { detalle = `error: ${e.message}`; }
  if (detalle) fallos++;
  console.log(`${detalle ? 'FALLA' : 'OK   '} ${nombre} (${((Date.now() - inicio) / 1000).toFixed(1)} s)${detalle && `: ${detalle}`}`);
}
const espera = (real, esperado) => (real === esperado ? '' : `respondió ${real} y se esperaba ${esperado}`);

// Tras un rato sin visitas, la aplicación está apagada y la base en pausa. Se reintenta hasta 4 minutos.
await comprobar('la aplicación y la base están listas', async () => {
  const limite = Date.now() + 240_000;
  for (;;) {
    let motivo;
    try {
      const r = await pedir('/salud/lista');
      if (r.ok) {
        const salud = await r.json();
        return version && salud.version !== version ? `está la versión ${salud.version}` : '';
      }
      motivo = `estado ${r.status}`;
    } catch (e) { motivo = e.message; }
    if (Date.now() > limite) return motivo;
    await new Promise((listo) => setTimeout(listo, 5000));
  }
});
await comprobar('la página carga', async () => ((await (await pedir('/')).text()).includes('<app-root>') ? '' : 'no es la aplicación'));
await comprobar('sin sesión no se ven pacientes', async () => espera((await pedir('/api/pacientes')).status, 401));
await comprobar('una contraseña incorrecta no entra', async () =>
  espera((await pedir('/api/auth/login', enviar({ correo: 'recepcion@clinica.example.com', contrasena: 'incorrecta' }))).status, 401));
await comprobar('se puede iniciar sesión', async () => {
  const r = await pedir('/api/auth/login', enviar({ correo: 'recepcion@clinica.example.com', contrasena }));
  if (r.ok) token = (await r.json()).token;
  return espera(r.status, 200);
});
await comprobar('hay médicos en la agenda', async () => {
  const r = await pedir('/api/medicos', { headers: { Authorization: `Bearer ${token}` } });
  return r.ok ? ((await r.json()).length > 0 ? '' : 'la lista está vacía') : `estado ${r.status}`;
});
if (soloLectura === 'true') {
  await comprobar('la demo rechaza cambios', async () => espera((await pedir('/api/pacientes', enviar({}, token))).status, 403));
}
process.exit(fallos ? 1 : 0);
