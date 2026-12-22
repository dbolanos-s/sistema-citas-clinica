// Comprueba la API en marcha con solicitudes HTTP reales: permisos, reglas y concurrencia.
// Uso:  node scripts/verificar-api.mjs      (la API debe estar en http://localhost:5080)
// Crea citas en días lejanos y al final las cancela. Solo usa datos ficticios.
import { readFileSync } from 'node:fs';

const API = process.env.API_URL ?? 'http://localhost:5080';
const env = readFileSync(new URL('../.env', import.meta.url), 'utf8');
const contrasena = env.match(/^SEED_CONTRASENA_DEMO=(.*)$/m)[1].trim();

let fallos = 0;
function comprobar(nombre, real, esperado) {
  const ok = JSON.stringify(real) === JSON.stringify(esperado);
  if (!ok) fallos++;
  console.log(`${ok ? 'OK   ' : 'FALLA'} ${nombre}: ${JSON.stringify(real)}${ok ? '' : ` (se esperaba ${JSON.stringify(esperado)})`}`);
}

async function pedir(metodo, ruta, { token, cuerpo } = {}) {
  const r = await fetch(API + ruta, {
    method: metodo,
    headers: { ...(token && { Authorization: `Bearer ${token}` }), ...(cuerpo && { 'Content-Type': 'application/json' }) },
    body: cuerpo && JSON.stringify(cuerpo),
  });
  const texto = await r.text();
  return { estado: r.status, tipo: r.headers.get('content-type') ?? '', datos: texto ? JSON.parse(texto) : null };
}

const entrar = async (usuario) =>
  (await pedir('POST', '/api/auth/login', { cuerpo: { correo: `${usuario}@clinica.example.com`, contrasena } })).datos;

// Un día hábil a N semanas de hoy, en hora de Guayaquil.
function dia(semanas, diaSemana = 1) {
  const d = new Date(Date.now() - 5 * 3600e3);
  d.setUTCDate(d.getUTCDate() + semanas * 7 + ((diaSemana - d.getUTCDay() + 7) % 7));
  return d.toISOString().slice(0, 10);
}
const en = (fecha, hora) => `${fecha}T${hora}:00-05:00`;

console.log('\n— Autenticación —');
const [admin, recepcion, medico1, medico2] = await Promise.all(['admin', 'recepcion', 'medico1', 'medico2'].map(entrar));
const mala = await pedir('POST', '/api/auth/login', { cuerpo: { correo: 'admin@clinica.example.com', contrasena: 'incorrecta' } });
comprobar('contraseña incorrecta', mala.estado, 401);
const sinToken = await pedir('GET', '/api/pacientes');
comprobar('sin token', sinToken.estado, 401);
comprobar('el 401 usa ProblemDetails', sinToken.tipo.startsWith('application/problem+json'), true);
const [h, p, f] = recepcion.token.split('.');
const alterado = Buffer.from(JSON.stringify({ ...JSON.parse(Buffer.from(p, 'base64url')), role: 'Administrador' })).toString('base64url');
comprobar('token con el rol alterado', (await pedir('GET', '/api/pacientes', { token: `${h}.${alterado}.${f}` })).estado, 401);

console.log('\n— Permisos por rol —');
const rec = { token: recepcion.token }, adm = { token: admin.token }, m1 = { token: medico1.token }, m2 = { token: medico2.token };
const buscarPaciente = async (cedula) => (await pedir('GET', `/api/pacientes?buscar=${cedula}`, adm)).datos.elementos[0].id;
const deMedico1 = await buscarPaciente('9900000001');
const deMedico2 = await buscarPaciente('9900000004');
const estado = async (...args) => (await pedir(...args)).estado;
const entrada = { diagnostico: 'x', tratamiento: 'x' };
const medicoNuevo = { nombreCompleto: 'X', correo: 'x@example.com', contrasena: 'xxxxxxxxxxxx', especialidad: 'X', registroProfesional: 'X' };
comprobar('recepción lee historial', await estado('GET', `/api/pacientes/${deMedico1}/historial`, rec), 403);
comprobar('recepción escribe historial', await estado('POST', `/api/pacientes/${deMedico1}/historial`, { ...rec, cuerpo: entrada }), 403);
comprobar('recepción crea médico', await estado('POST', '/api/medicos', { ...rec, cuerpo: medicoNuevo }), 403);
comprobar('recepción cambia horarios', await estado('PUT', `/api/medicos/${medico1.usuario.medicoId}/horarios`, { ...rec, cuerpo: { bloques: [] } }), 403);
comprobar('administrador lee historial', await estado('GET', `/api/pacientes/${deMedico1}/historial`, adm), 200);
comprobar('administrador escribe historial', await estado('POST', `/api/pacientes/${deMedico1}/historial`, { ...adm, cuerpo: entrada }), 403);
comprobar('médico lee historial de su paciente', await estado('GET', `/api/pacientes/${deMedico1}/historial`, m1), 200);
comprobar('médico lee historial de paciente ajeno', await estado('GET', `/api/pacientes/${deMedico2}/historial`, m1), 403);
comprobar('médico escribe historial de paciente ajeno', await estado('POST', `/api/pacientes/${deMedico2}/historial`, { ...m1, cuerpo: entrada }), 403);
comprobar('médico abre ficha de paciente ajeno', await estado('GET', `/api/pacientes/${deMedico2}`, m1), 403);
comprobar('médico edita paciente', await estado('PUT', `/api/pacientes/${deMedico1}`, { ...m1, cuerpo: {} }), 403);
const rango = `desde=${encodeURIComponent(en(dia(-3), '00:00'))}&hasta=${encodeURIComponent(en(dia(3), '00:00'))}`;
const ajenas = (await pedir('GET', `/api/citas?${rango}&medicoId=${medico2.usuario.medicoId}`, m1)).datos;
comprobar('médico que pide la agenda de otro recibe solo la suya', ajenas.length > 0 && ajenas.every((c) => c.medicoId === medico1.usuario.medicoId), true);
comprobar('médico abre cita ajena', await estado('GET', `/api/citas/${ajenas[0].id}`, m2), 403);

console.log('\n— Reglas de citas —');
const medicoId = medico1.usuario.medicoId;
const creadas = [];
async function reservar(fecha, hora, duracionMinutos = 30, sesion = rec) {
  const r = await pedir('POST', '/api/citas', { ...sesion, cuerpo: { medicoId, pacienteId: deMedico1, inicio: en(fecha, hora), duracionMinutos, motivo: 'Verificación' } });
  if (r.estado === 201) creadas.push(r.datos.id);
  return r;
}
const lunes = dia(9);
comprobar('médico reserva', (await reservar(lunes, '09:00', 30, m1)).estado, 403);
const primera = await reservar(lunes, '09:00', 60);
comprobar('recepción reserva', primera.estado, 201);
comprobar('solapada', (await reservar(lunes, '09:30')).estado, 409);
comprobar('consecutiva', (await reservar(lunes, '10:00')).estado, 201);
comprobar('en el pasado', (await reservar(dia(-3), '09:00')).estado, 422);
comprobar('fuera de horario', (await reservar(lunes, '12:30')).estado, 422);
comprobar('en domingo', (await reservar(dia(9, 0), '09:00')).estado, 422);
comprobar('cuerpo incompleto', await estado('POST', '/api/citas', { ...rec, cuerpo: {} }), 400);
comprobar('reprogramar a un espacio ocupado', await estado('PUT', `/api/citas/${primera.datos.id}/reprogramar`, { ...rec, cuerpo: { inicio: en(lunes, '09:45'), duracionMinutos: 30 } }), 409);
comprobar('reprogramar a un espacio libre', await estado('PUT', `/api/citas/${primera.datos.id}/reprogramar`, { ...rec, cuerpo: { inicio: en(lunes, '11:00'), duracionMinutos: 30 } }), 200);
comprobar('cancelar', await estado('POST', `/api/citas/${primera.datos.id}/cancelar`, { ...rec, cuerpo: { motivo: 'Verificación' } }), 200);
comprobar('cancelar otra vez', await estado('POST', `/api/citas/${primera.datos.id}/cancelar`, { ...rec, cuerpo: { motivo: 'Verificación' } }), 409);
comprobar('el espacio cancelado queda libre', (await reservar(lunes, '11:00')).estado, 201);
comprobar('horario que deja citas fuera', await estado('PUT', `/api/medicos/${medicoId}/horarios`, { ...adm, cuerpo: { bloques: [] } }), 409);

console.log('\n— Solicitudes simultáneas —');
// Todas se solapan entre sí, pero empiezan a horas distintas: el índice único no
// las detendría. Solo pasa una si funciona el bloqueo de la agenda.
const RONDAS = 10;
let rondasCorrectas = 0;
const horas = ['09:00', '09:15', '09:30', '09:45', '09:00', '09:15', '09:30', '09:45'];
for (let i = 0; i < RONDAS; i++) {
  const estados = (await Promise.all(horas.map((hora) => reservar(dia(12 + i, 2), hora, 60)))).map((r) => r.estado).sort();
  if (JSON.stringify(estados) === JSON.stringify([201, ...Array(horas.length - 1).fill(409)])) rondasCorrectas++;
  else console.log(`      ronda ${i + 1}: ${estados}`);
}
comprobar(`${RONDAS} rondas de ${horas.length} reservas simultáneas: solo una entra`, rondasCorrectas, RONDAS);

// Dos citas distintas se mueven a la vez al mismo hueco.
const a = await reservar(dia(30, 3), '09:00'), b = await reservar(dia(30, 3), '10:00');
const movidas = await Promise.all([a, b].map((c) => estado('PUT', `/api/citas/${c.datos.id}/reprogramar`, { ...rec, cuerpo: { inicio: en(dia(30, 3), '11:00'), duracionMinutos: 30 } })));
comprobar('dos reprogramaciones simultáneas al mismo hueco', movidas.sort(), [200, 409]);

for (const id of creadas) await pedir('POST', `/api/citas/${id}/cancelar`, { ...rec, cuerpo: { motivo: 'Limpieza de la verificación' } });
console.log(fallos === 0 ? '\nTodo correcto.' : `\n${fallos} comprobación(es) fallaron.`);
process.exit(fallos === 0 ? 0 : 1);
