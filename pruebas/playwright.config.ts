import { defineConfig, devices } from '@playwright/test';

// Se ejecuta con "node scripts/pruebas.mjs interfaz", que antes levanta una API y una base desechables.
if (!process.env.API_URL) throw new Error('Usa: node scripts/pruebas.mjs interfaz');

// Con WEB_URL, prueba una aplicación que ya está en marcha (los contenedores). Sin ella, levanta Angular aquí.
const WEB = process.env.WEB_URL ?? 'http://localhost:4300'; // Distinto del 4200 de desarrollo.

export default defineConfig({
  testDir: 'interfaz',
  outputDir: '../resultados/interfaz/evidencias',
  fullyParallel: true,
  workers: process.env.CI ? 2 : 4,
  retries: 0, // Reintentar escondería las pruebas inestables.
  forbidOnly: !!process.env.CI,
  reporter: [
    ['list'],
    ['html', { outputFolder: '../resultados/interfaz/informe', open: 'never' }],
    ['junit', { outputFile: '../resultados/interfaz/playwright.xml' }],
  ],
  use: {
    baseURL: WEB,
    locale: 'es-EC',
    timezoneId: 'America/Guayaquil',
    trace: 'retain-on-failure', // Graba cada paso: se abre desde el informe HTML.
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: process.env.WEB_URL ? undefined : {
    // La misma compilación optimizada que se publicaría.
    command: 'node node_modules/@angular/cli/bin/ng.js serve --configuration production --port 4300 --proxy-config ../pruebas/interfaz/proxy.json',
    cwd: '../frontend',
    url: WEB,
    timeout: 180_000,
    reuseExistingServer: false,
  },
});
