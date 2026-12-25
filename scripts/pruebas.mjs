// Ejecuta las pruebas. Funciona igual en Windows, en Linux y en GitHub Actions.
//
//   node scripts/pruebas.mjs unitarias     reglas y servicios, con xUnit y sin base de datos
//   node scripts/pruebas.mjs frontend      Angular: linter, pruebas con Vitest y cobertura
//   node scripts/pruebas.mjs integracion   API completa con un SQL Server desechable (Docker)
//   node scripts/pruebas.mjs api           colección de Postman, con Newman (Docker)
//   node scripts/pruebas.mjs interfaz      navegador real, con Playwright y axe (Docker)
//   node scripts/pruebas.mjs contenedores  las dos anteriores contra docker-compose.completo.yml (Docker)
//   node scripts/pruebas.mjs cobertura     informe a partir de unitarias e integracion
//   node scripts/pruebas.mjs todo          todo lo anterior, en orden
//
// Lo que escribas después del nivel pasa a la herramienta: "interfaz --ui", "unitarias --filter Historial".
// Los reportes quedan en resultados/. Nunca usa tu base de desarrollo ni tus user-secrets.
import { spawn, spawnSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { createWriteStream, existsSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:net';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const RAIZ = join(dirname(fileURLToPath(import.meta.url)), '..');
const RESULTADOS = join(RAIZ, 'resultados');
const PUERTO_API = 5180; // Distinto del 5080 de desarrollo.
const IMAGEN_SQL = 'mcr.microsoft.com/mssql/server:2022-latest';
const META_SERVICIOS = 70; // % de líneas de la capa de servicios. Es la meta de la ficha del proyecto.
const META_CORE = 80; // % de líneas de frontend/src/app/core, donde está la lógica de Angular.

const esperar = (ms) => new Promise((listo) => setTimeout(listo, ms));
const limpiezas = []; // Lo que hay que apagar al terminar, también si se interrumpe con Ctrl+C.

// ---------- Ayudas ----------

/** Ejecuta un programa mostrando su salida. Devuelve true si terminó bien. */
function ejecutar(programa, argumentos, { cwd = RAIZ, env = {} } = {}) {
  return new Promise((listo) => {
    const hijo = spawn(programa, argumentos, { cwd, stdio: 'inherit', env: { ...process.env, ...env } });
    hijo.on('error', (e) => { console.error(`No se pudo ejecutar ${programa}: ${e.message}`); listo(false); });
    hijo.on('exit', (codigo) => listo(codigo === 0));
  });
}
const conNode = (guion, argumentos, opciones) => ejecutar(process.execPath, [guion, ...argumentos], opciones);

async function exigir(promesa, mensaje) {
  if (!(await promesa)) throw new Error(mensaje);
}

function docker(argumentos, env = {}) {
  const r = spawnSync('docker', argumentos, { encoding: 'utf8', env: { ...process.env, ...env } });
  if (r.error || r.status !== 0) throw new Error(`docker ${argumentos[0]}: ${(r.stderr || r.error?.message || '').trim()}`);
  return r.stdout.trim();
}

/** Instala las dependencias de una carpeta solo si faltan. */
async function dependencias(carpeta) {
  if (existsSync(join(RAIZ, carpeta, 'node_modules'))) return;
  console.log(`Instalando dependencias de ${carpeta}…`);
  const npm = spawn('npm ci', { cwd: join(RAIZ, carpeta), stdio: 'inherit', shell: true });
  await exigir(new Promise((listo) => npm.on('exit', (c) => listo(c === 0))), `Falló npm ci en ${carpeta}.`);
}

function carpetaLimpia(nombre) {
  const ruta = join(RESULTADOS, nombre);
  rmSync(ruta, { recursive: true, force: true });
  mkdirSync(ruta, { recursive: true });
  return ruta;
}

/** Los niveles con SQL Server exigen haber aceptado su licencia, igual que preparar-entorno.ps1. */
function exigirDockerYLicencia() {
  const env = existsSync(join(RAIZ, '.env')) ? readFileSync(join(RAIZ, '.env'), 'utf8') : '';
  const valor = process.env.ACCEPT_EULA ?? env.match(/^ACCEPT_EULA=(.*)$/m)?.[1].trim();
  if (valor !== 'Y') {
    throw new Error('Estas pruebas usan SQL Server Developer. Lee su licencia (https://go.microsoft.com/fwlink/?linkid=857698)\n'
      + 'y, si la aceptas, define ACCEPT_EULA=Y en .env o como variable de entorno.');
  }
  try { docker(['info', '--format', '{{.ServerVersion}}']); }
  catch { throw new Error('Docker no responde. Abre Docker Desktop y espera a que termine de iniciar.'); }
}

// ---------- API desechable para Newman y Playwright ----------

/** Levanta SQL Server y la API con claves aleatorias, ejecuta la acción y borra todo. */
async function conApi(nombre, accion) {
  exigirDockerYLicencia();
  await exigir(new Promise((listo) => {
    const prueba = createServer().once('error', () => listo(false)).listen(PUERTO_API, 'localhost', () => prueba.close(() => listo(true)));
  }), `El puerto ${PUERTO_API} está ocupado. ¿Hay otra ejecución de las pruebas en marcha?`);

  const clave = () => randomBytes(24).toString('hex');
  const claveSql = `Aa1${clave()}`, contrasenaDemo = `Demo-${clave()}`;
  const salida = join(RESULTADOS, nombre);

  console.log('Compilando la API…');
  await exigir(ejecutar('dotnet', ['build', 'backend/src/SistemaCitas.Api', '--artifacts-path', '.artefactos', '-v', 'q', '--nologo']), 'La API no compila.');

  console.log('Iniciando un SQL Server desechable…');
  // "-e NOMBRE" sin valor lo toma del entorno: así la contraseña no aparece en la lista de procesos.
  const contenedor = docker(['run', '-d', '--rm', '--label', 'sistema-citas=pruebas', '-e', 'ACCEPT_EULA', '-e', 'MSSQL_PID', '-e', 'MSSQL_SA_PASSWORD',
    '-p', '127.0.0.1::1433', IMAGEN_SQL], { ACCEPT_EULA: 'Y', MSSQL_PID: 'Developer', MSSQL_SA_PASSWORD: claveSql });
  const borrarContenedor = () => { try { docker(['rm', '-f', contenedor]); } catch { /* ya no existe */ } };
  limpiezas.push(borrarContenedor);

  let api;
  try {
    const puertoSql = docker(['port', contenedor, '1433/tcp']).split('\n')[0].split(':').pop();
    await hasta('SQL Server', 120, () => {
      docker(['exec', '-e', 'SQLCMDPASSWORD', contenedor, '/opt/mssql-tools18/bin/sqlcmd', '-C', '-S', 'localhost', '-U', 'sa', '-Q', 'SELECT 1', '-b'], { SQLCMDPASSWORD: claveSql });
      return true;
    });

    console.log('Iniciando la API…');
    const url = `http://localhost:${PUERTO_API}`;
    api = spawn('dotnet', [join(RAIZ, '.artefactos/bin/SistemaCitas.Api/debug/SistemaCitas.Api.dll')], {
      cwd: join(RAIZ, 'backend/src/SistemaCitas.Api'),
      stdio: ['ignore', 'pipe', 'pipe'],
      env: {
        ...process.env,
        // Las variables de entorno tienen prioridad sobre user-secrets.
        ASPNETCORE_ENVIRONMENT: 'Development', // Aplica las migraciones y carga los datos ficticios.
        ASPNETCORE_URLS: url,
        ConnectionStrings__SistemaCitas: `Server=127.0.0.1,${puertoSql};Database=Pruebas;User Id=sa;Password=${claveSql};TrustServerCertificate=True`,
        Jwt__Clave: clave() + clave(),
        Seed__ContrasenaDemo: contrasenaDemo,
        Seguridad__IntentosLoginPorMinuto: '1000', // Todas las pruebas ingresan desde la misma dirección.
      },
    });
    const registro = createWriteStream(join(salida, 'api.log'));
    api.stdout.pipe(registro);
    api.stderr.pipe(registro);
    limpiezas.push(() => api.kill());
    await hasta('la API', 120, async () => {
      if (api.exitCode !== null) throw Object.assign(new Error(`La API se cerró al iniciar. Revisa ${join(salida, 'api.log')}`), { definitivo: true });
      return (await fetch(`${url}/swagger/v1/swagger.json`)).ok;
    });

    return await accion({ url, contrasenaDemo, salida });
  } finally {
    api?.kill();
    borrarContenedor();
  }
}

/** Repite la comprobación hasta que funcione. Así no se espera ni de más ni de menos. */
async function hasta(que, segundos, comprobar) {
  const limite = Date.now() + segundos * 1000;
  for (;;) {
    try { if (await comprobar()) return; }
    catch (e) { if (e.definitivo) throw e; }
    if (Date.now() > limite) throw new Error(`${que} no respondió en ${segundos} segundos.`);
    await esperar(500);
  }
}

// ---------- La aplicación completa en contenedores ----------

/** Levanta docker-compose.completo.yml con otro nombre, claves aleatorias y otro puerto, y al final lo borra todo. */
async function conContenedores(salida, accion) {
  exigirDockerYLicencia();
  const clave = () => randomBytes(24).toString('hex');
  const contrasenaDemo = `Demo-${clave()}`, puerto = '8180';
  const env = {
    ACCEPT_EULA: 'Y', MSSQL_SA_PASSWORD: `Aa1${clave()}`, SQL_API_PASSWORD: `Aa1${clave()}`, JWT_CLAVE: clave() + clave(),
    SEED_CONTRASENA_DEMO: contrasenaDemo, PUERTO_WEB: puerto, INTENTOS_LOGIN_POR_MINUTO: '1000', DEMO_ACTIVA: 'false',
  };
  const compose = (...argumentos) => ['compose', '-p', 'citas-pruebas', '-f', 'docker-compose.completo.yml', ...argumentos];
  const borrar = () => { try { docker(compose('down', '-v', '--remove-orphans'), env); } catch (e) { console.error(e.message); } };
  limpiezas.push(borrar);
  try {
    // En GitHub Actions, IMAGEN_API e IMAGEN_WEB dan nombre a las imágenes: las probadas son las que se publican.
    await exigir(ejecutar('docker', compose('up', '--build', '--wait', '--wait-timeout', '300'), { env }), 'Los contenedores no arrancaron.');
    return await accion({ url: `http://localhost:${puerto}`, contrasenaDemo });
  } finally {
    try { writeFileSync(join(salida, 'contenedores.log'), docker(compose('logs', '--no-color'), env)); } catch { /* no llegaron a existir */ }
    borrar();
  }
}

/** Lo que solo existe en los contenedores: Nginx, el usuario sin privilegios y la configuración de producción. */
async function comprobarContenedores(url, contrasenaDemo) {
  const id = (servicio) => docker(['ps', '-q', '-f', 'label=com.docker.compose.project=citas-pruebas', '-f', `label=com.docker.compose.service=${servicio}`]);
  const dato = (servicio, formato) => docker(['inspect', '-f', formato, id(servicio)]);
  const estado = async (ruta) => (await fetch(url + ruta, { redirect: 'manual' })).status;
  const pagina = await fetch(`${url}/pacientes/3/historial`);
  const casos = [
    ['la API no corre como root', !['', '0', 'root'].includes(dato('api', '{{.Config.User}}'))],
    ['Nginx no corre como root', !['', '0', 'root'].includes(dato('web', '{{.Config.User}}'))],
    ['ni la API ni la base publican puertos', ['api', 'db'].every((s) => !dato(s, '{{json .HostConfig.PortBindings}}').includes('HostPort'))],
    ['las imágenes no contienen claves', ['api', 'web'].every((s) => !/clave|password|contrasena/i.test(docker(['image', 'inspect', '-f', '{{json .Config.Env}}', dato(s, '{{.Image}}')])))],
    ['una ruta de Angular abre la aplicación', pagina.status === 200 && (await pagina.text()).includes('<app-root>')],
    ['la página limita qué scripts se ejecutan', pagina.headers.get('content-security-policy')?.includes("default-src 'self'")],
    ['la API y la base están listas', (await estado('/salud/lista')) === 200],
    ['la API exige sesión', (await estado('/api/pacientes')) === 401],
    ['Swagger no se publica', !(await (await fetch(`${url}/swagger/v1/swagger.json`)).text()).includes('openapi')],
  ];
  const busqueda = await estado('/api/pacientes?buscar=DatoPrivado');
  const registro = docker(['logs', id('web')]) + docker(['logs', id('api')]);
  casos.push(['los logs no guardan lo que se busca', busqueda === 401 && registro.includes('"ruta":"/api/pacientes"') && !registro.includes('DatoPrivado')]);
  casos.push(['los logs no guardan la contraseña', !registro.includes(contrasenaDemo)]);

  console.log('\nComprobaciones de los contenedores');
  for (const [nombre, bien] of casos) console.log(`  ${bien ? 'OK   ' : 'FALLA'} ${nombre}`);
  return casos.every(([, bien]) => bien);
}

// ---------- Niveles ----------

const newman = ({ url, contrasenaDemo, salida }, extra) => conNode('node_modules/newman/bin/newman.js', [
  'run', 'api/citas.postman_collection.json', '-e', 'api/local.postman_environment.json',
  '--env-var', `baseUrl=${url}`, '--env-var', `contrasenaDemo=${contrasenaDemo}`,
  '--reporters', 'cli,junit,htmlextra', '--reporter-cli-no-banner',
  '--reporter-junit-export', join(salida, 'newman.xml'),
  '--reporter-htmlextra-export', join(salida, 'newman.html'), '--reporter-htmlextra-skipSensitiveData', ...extra,
], { cwd: join(RAIZ, 'pruebas') });

const playwright = (argumentos, env) => conNode('node_modules/@playwright/test/cli.js', argumentos, { cwd: join(RAIZ, 'pruebas'), env });

// Descarga Chromium la primera vez. En CI instala también las bibliotecas del sistema.
const instalarChromium = () =>
  exigir(playwright(['install', ...(process.env.CI ? ['--with-deps'] : []), 'chromium']), 'No se pudo instalar Chromium.');

const dotnetTest = (proyecto, nombre, extra) => {
  const salida = carpetaLimpia(nombre);
  return ejecutar('dotnet', ['test', `backend/tests/${proyecto}`, '--artifacts-path', '.artefactos', '--nologo',
    '--settings', 'backend/tests/cobertura.runsettings', '--collect', 'XPlat Code Coverage',
    '--logger', 'console;verbosity=minimal', '--logger', 'trx;LogFileName=resultados.trx', '--logger', 'html;LogFileName=resultados.html',
    '--results-directory', salida, ...extra]);
};

const niveles = {
  unitarias: (extra) => dotnetTest('SistemaCitas.Tests', 'unitarias', extra),

  async frontend(extra) {
    await dependencias('frontend');
    const cwd = join(RAIZ, 'frontend');
    console.log('Revisando el código con ESLint…');
    await exigir(conNode('node_modules/eslint/bin/eslint.js', ['src', '--max-warnings', '0'], { cwd }), 'ESLint encontró problemas.');

    const informe = join(cwd, 'coverage');
    rmSync(informe, { recursive: true, force: true });
    // Se incluyen todos los archivos: los que ninguna prueba abre cuentan como 0 %, en lugar de desaparecer del informe.
    await exigir(conNode('node_modules/@angular/cli/bin/ng.js', ['test', '--watch=false', '--coverage', '--coverage-include', 'src/app/**/*.ts',
      '--coverage-reporters', 'html', '--coverage-reporters', 'json-summary', ...extra], { cwd, env: { NG_CLI_ANALYTICS: 'false' } }), 'Fallaron las pruebas de Angular.');
    if (extra.length > 0) return true; // Con un filtro, la cobertura no dice nada.
    return cumpleCoberturaAngular(buscar(informe, 'coverage-summary.json'));
  },

  integracion(extra) {
    exigirDockerYLicencia(); // Testcontainers crea y borra el contenedor.
    return dotnetTest('SistemaCitas.Tests.Integracion', 'integracion', extra);
  },

  async api(extra) {
    await dependencias('pruebas');
    carpetaLimpia('api');
    return conApi('api', (datos) => newman(datos, extra));
  },

  async interfaz(extra) {
    await dependencias('frontend');
    await dependencias('pruebas');
    carpetaLimpia('interfaz');
    await instalarChromium();
    return conApi('interfaz', ({ url, contrasenaDemo }) =>
      playwright(['test', ...extra], { API_URL: url, CONTRASENA_DEMO: contrasenaDemo, NG_CLI_ANALYTICS: 'false' }));
  },

  /** La misma colección y las mismas pruebas de interfaz, contra las imágenes que se van a publicar. */
  async contenedores(extra) {
    await dependencias('pruebas');
    const salida = carpetaLimpia('contenedores');
    await instalarChromium();
    return conContenedores(salida, async ({ url, contrasenaDemo }) => {
      const pasos = [
        await comprobarContenedores(url, contrasenaDemo),
        await newman({ url, contrasenaDemo, salida }, []),
        await playwright(['test', ...extra], { WEB_URL: url, API_URL: url, CONTRASENA_DEMO: contrasenaDemo }),
      ];
      return pasos.every(Boolean);
    });
  },

  async cobertura() {
    const informes = ['unitarias', 'integracion'].map((n) => ({ nombre: n, xml: buscarCobertura(n) }));
    const faltan = informes.filter((i) => !i.xml).map((i) => i.nombre);
    if (faltan.length > 0) throw new Error(`Falta la cobertura de: ${faltan.join(', ')}. Ejecuta antes esos niveles.`);
    await exigir(ejecutar('dotnet', ['tool', 'restore']), 'No se pudo instalar ReportGenerator.');

    const salida = carpetaLimpia('cobertura');
    const [unitarias] = informes;
    const generar = (xmls, destino, tipos) => exigir(ejecutar('dotnet', ['reportgenerator', `-reports:${xmls.join(';')}`,
      `-targetdir:${destino}`, `-reporttypes:${tipos}`, '-verbosity:Warning', '-title:Sistema de citas']), 'Falló ReportGenerator.');
    await generar([unitarias.xml], join(salida, 'unitarias'), 'JsonSummary');
    await generar(informes.map((i) => i.xml), salida, 'Html;JsonSummary;MarkdownSummaryGithub');

    const soloUnitarias = medir(join(salida, 'unitarias/Summary.json')), ambas = medir(join(salida, 'Summary.json'));
    console.log('\nCobertura (líneas | ramas)');
    for (const [titulo, m] of [['Servicios, solo unitarias', soloUnitarias.servicios], ['Servicios, con integración', ambas.servicios],
      ['Toda la API, solo unitarias', soloUnitarias.total], ['Toda la API, con integración', ambas.total]]) {
      console.log(`  ${titulo.padEnd(30)} ${sinRedondear(m.lineas)} % | ${sinRedondear(m.ramas)} %`);
    }
    const cumple = soloUnitarias.servicios.lineas >= META_SERVICIOS;
    console.log(`Meta: ${META_SERVICIOS} % de líneas en servicios con pruebas unitarias. ${cumple ? 'Se cumple.' : 'NO se cumple.'}`);
    return cumple;
  },
};

function buscarCobertura(nivel) {
  return buscar(join(RESULTADOS, nivel), 'coverage.cobertura.xml');
}

function buscar(carpeta, nombre) {
  const archivo = existsSync(carpeta) && readdirSync(carpeta, { recursive: true }).find((f) => f.endsWith(nombre));
  return archivo ? join(carpeta, archivo) : null;
}

/** Las páginas se prueban con Playwright, que no mide cobertura: por eso el total es bajo y la meta es solo para core. */
function cumpleCoberturaAngular(resumen) {
  if (!resumen) throw new Error('No se generó la cobertura de Angular.');
  const { total, ...archivos } = JSON.parse(readFileSync(resumen, 'utf8'));
  const core = Object.entries(archivos).filter(([ruta]) => ruta.replaceAll('\\', '/').includes('/src/app/core/')).map(([, m]) => m);
  const porcentaje = (campo) => (100 * core.reduce((t, m) => t + m[campo].covered, 0)) / core.reduce((t, m) => t + m[campo].total, 0);
  const lineas = porcentaje('lines');
  console.log('\nCobertura de Angular (líneas | ramas)');
  console.log(`  ${'Lógica (core)'.padEnd(30)} ${sinRedondear(lineas)} % | ${sinRedondear(porcentaje('branches'))} %`);
  console.log(`  ${'Toda la interfaz'.padEnd(30)} ${sinRedondear(total.lines.pct)} % | ${sinRedondear(total.branches.pct)} %`);
  const cumple = lineas >= META_CORE;
  console.log(`Meta: ${META_CORE} % de líneas en core. ${cumple ? 'Se cumple.' : 'NO se cumple.'}`);
  return cumple;
}

/** Un decimal, siempre hacia abajo: 99,97 no se informa como 100. */
const sinRedondear = (n) => (Math.floor(n * 10) / 10).toFixed(1);

/** Suma líneas y ramas del total y de las clases del espacio de nombres Servicios. */
function medir(resumen) {
  const clases = JSON.parse(readFileSync(resumen, 'utf8')).coverage.assemblies.flatMap((a) => a.classesinassembly);
  const sumar = (lista) => {
    const suma = (campo) => lista.reduce((t, c) => t + c[campo], 0);
    return { lineas: (100 * suma('coveredlines')) / suma('coverablelines'), ramas: (100 * suma('coveredbranches')) / suma('totalbranches') };
  };
  return { total: sumar(clases), servicios: sumar(clases.filter((c) => c.name.startsWith('SistemaCitas.Api.Servicios.'))) };
}

// ---------- Inicio ----------

for (const senal of ['SIGINT', 'SIGTERM']) {
  process.on(senal, () => { limpiezas.forEach((l) => l()); process.exit(130); });
}

const [nivel, ...extra] = process.argv.slice(2);
const pedidos = nivel === 'todo' ? Object.keys(niveles) : [nivel];
if (!pedidos.every((n) => n in niveles)) {
  console.error(`Uso: node scripts/pruebas.mjs <${[...Object.keys(niveles), 'todo'].join(' | ')}>`);
  process.exit(2);
}

const resumen = [];
for (const nombre of pedidos) {
  console.log(`\n===== ${nombre} =====`);
  const inicio = Date.now();
  let bien = false;
  try { bien = await niveles[nombre](nivel === 'todo' ? [] : extra); }
  catch (e) { console.error(`\n${e.message}`); }
  resumen.push({ nombre, bien, segundos: Math.round((Date.now() - inicio) / 1000) });
}

console.log('\n===== Resumen =====');
for (const r of resumen) console.log(`${r.bien ? 'OK   ' : 'FALLA'} ${r.nombre.padEnd(12)} ${r.segundos} s`);
process.exit(resumen.every((r) => r.bien) ? 0 : 1);
