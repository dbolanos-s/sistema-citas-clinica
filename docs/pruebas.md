# Pruebas

Qué se prueba, cómo ejecutarlo y qué resultados dio. El porqué de cada decisión, con preguntas de entrevista, está en [aprendizaje.md](aprendizaje.md#suite-de-pruebas).

## Ejecutarlas

**Requisitos:** los del [README](../README.md#cómo-ejecutarlo-para-desarrollar). Los comandos son iguales en PowerShell, en Linux y en GitHub Actions, desde la carpeta del proyecto.

```powershell
node scripts/pruebas.mjs todo
```

| Comando | Qué ejecuta | Docker |
|---|---|:-:|
| `node scripts/pruebas.mjs unitarias` | Reglas y servicios (xUnit) | No |
| `node scripts/pruebas.mjs frontend` | Huecos y fechas en Angular (Vitest) | No |
| `node scripts/pruebas.mjs integracion` | API completa con SQL Server (xUnit, Testcontainers) | Sí |
| `node scripts/pruebas.mjs api` | Colección de Postman (Newman) | Sí |
| `node scripts/pruebas.mjs interfaz` | Navegador y accesibilidad (Playwright, axe) | Sí |
| `node scripts/pruebas.mjs contenedores` | Las dos anteriores contra `docker-compose.completo.yml`, más la seguridad de las imágenes | Sí |
| `node scripts/pruebas.mjs cobertura` | Informe a partir de `unitarias` e `integracion` | No |

- **La primera vez** descarga dependencias, Chromium y la imagen de SQL Server, si faltan.
- **Licencia.** Los niveles con Docker usan SQL Server Developer. El script exige `ACCEPT_EULA=Y` en `.env` (lo crea `preparar-entorno.ps1`) o como variable de entorno. Si ejecutas `dotnet test` directamente, Testcontainers la acepta por ti.
- **Opciones.** Lo que escribas después del nivel pasa a la herramienta: `unitarias --filter Historial`, `interfaz --ui`, `interfaz citas.spec.ts`.
- **Reportes.** Quedan en `resultados/`, que Git ignora: `cobertura/index.html`, `interfaz/informe/index.html`, `api/newman.html` y `*/resultados.html`.

**Tu base de desarrollo no se toca.** Cada nivel crea su propio SQL Server con una contraseña aleatoria y un puerto libre, y lo borra al terminar. La API de pruebas usa el puerto 5180, la interfaz el 4300 y los contenedores el 8180, así que puedes tener la aplicación abierta a la vez.

### Usar la colección en Postman

Importa los dos archivos de `pruebas/api`, elige el entorno **Local**, escribe en `contrasenaDemo` la contraseña de demostración y ejecuta la colección completa con la API en marcha. Agrega un paciente ficticio, con una entrada en su historial, y una cita que al final cancela.

## Estrategia

Cada caso se prueba en el nivel más barato que pueda detectar el fallo.

| Nivel | Pruebas | Responde | No puede responder |
|---|--:|---|---|
| Unitarias | 93 | ¿Cada regla funciona, incluidos sus límites? | Si SQL Server hace lo que el doble imita |
| Integración | 69 | ¿Migraciones, restricciones, permisos, bloqueo y despliegue funcionan de verdad? | Si la interfaz usa bien la API |
| API | 32 solicitudes, 105 comprobaciones | ¿Un cliente externo puede completar un caso real? | Los casos límite |
| Interfaz | 43 | ¿Cada rol puede hacer su trabajo en el navegador? | Por qué falló |
| Contenedores | API e Interfaz, más 11 comprobaciones | ¿Las imágenes que se publicarían funcionan igual? | Si la nube está bien configurada |
| Angular | 24 | ¿Los huecos se calculan bien y las fechas salen en hora de Guayaquil? | Lo demás de la interfaz |

Algunas decisiones:

- **Los permisos se prueban con la lista real de rutas de la API.** Una ruta nueva sin permisos decididos hace fallar la suite.
- **La concurrencia usa citas que se solapan y empiezan a horas distintas**, para que el índice único no oculte un fallo del bloqueo.
- **No hay reintentos ni esperas fijas.** Una prueba inestable debe verse.
- **El límite de intentos de ingreso** sigue en 10 por minuto y tiene su prueba. Solo se sube, por configuración, en la API desechable de Newman y Playwright.

## Resultados medidos

Medidos el 22-12-2026 en un portátil con Windows 11, 12 hilos y Docker Desktop.

| Nivel | Resultado | Tiempo, de principio a fin |
|---|---|--:|
| Unitarias | 93 de 93 | 17 a 21 s |
| Angular | 24 de 24 | 26 s |
| Integración | 61 de 61 | 103 a 108 s |
| API | 105 de 105 comprobaciones | 46 a 48 s |
| Interfaz | 42 de 42 | 124 s |

**Con el despliegue en contenedores** (22-12-2026, por la noche, con otros contenedores en marcha en el equipo) la suite completa pasó entera una vez, en unos 10 minutos: unitarias 93 de 93 (27 s), Angular 24 de 24 (65 s, con la instalación de dependencias), integración 69 de 69 (132 s), API 105 de 105 (64 s), interfaz 43 de 43 (165 s) y contenedores (154 s). La cobertura de servicios no cambió. La de toda la API es de 98,0 % de líneas y 91,9 % de ramas con integración, y 45,3 % solo con unitarias, porque el código nuevo de despliegue se prueba con integración.

La tabla es de las versiones anteriores. Las filas de Angular e Interfaz son de la versión rediseñada, medida una vez con la aplicación de desarrollo también abierta. Con ella, la suite completa pasó entera.

Antes del rediseño, con 6 pruebas de Angular y 36 de interfaz, la suite completa pasó cuatro veces seguidas: una desde un clon limpio (6 minutos) y tres en el repositorio (unos 4 minutos y medio). El tiempo incluye compilar y crear cada SQL Server. Las pruebas de interfaz pasaron además cuatro repeticiones seguidas sobre la misma base (144 de 144).

### Cobertura

| | Líneas | Ramas |
|---|--:|--:|
| **Servicios, solo con unitarias** (meta: 70 % de líneas) | **99,1 %** | 93,6 % |
| Servicios, con integración | 100 % | 94,6 % |
| Toda la API, solo con unitarias | 52,4 % | 63,4 % |
| Toda la API, con integración | 99,7 % | 93,2 % |

Solo se excluyen las migraciones, que genera EF Core. La suite falla si los servicios bajan del 70 %. **La interfaz de Angular no tiene cobertura medida**: Playwright recorre sus páginas principales, pero no cuenta líneas.

## ¿Las pruebas detectan fallos?

Una prueba que nunca falla no demuestra nada. Se introdujeron 11 fallos a propósito, uno a uno, y se revirtieron.

| Fallo introducido | Unitarias | Integración | API | Interfaz |
|---|:-:|:-:|:-:|:-:|
| Quitar el bloqueo de la agenda (`UPDLOCK`) | No | **Sí** | · | · |
| Quitar la comprobación de solape | **Sí** | **Sí** | **Sí** | No |
| Rechazar citas seguidas (`<=` en la consulta SQL) | · | **Sí**, tras agregar una prueba | · | · |
| Recepción puede leer historiales | · | **Sí** | **Sí** | · |
| Un médico accede a pacientes ajenos | **Sí** | **Sí** | **Sí** | **Sí** |
| Una cita cancelada da acceso al paciente | · | **Sí** | **Sí** | · |
| Cambiar una entidad sin crear la migración | · | **Sí** | · | · |
| Modificar una cita que empieza en ese instante | **Sí** | · | · | · |
| El médico ve los botones de recepción | · | · | · | **Sí** |
| Quitar la etiqueta de un buscador | · | · | · | **Sí** |
| Texto con poco contraste | · | · | · | **Sí** (axe) |

Un punto significa que ese nivel no se ejecutó con ese fallo. Los dos "No" y el caso agregado enseñan algo:

- **El bloqueo es invisible para las unitarias**, porque la base en memoria lo imita. Solo una base real lo comprueba.
- **La interfaz no notó la falta de la comprobación de solape** porque actuó la segunda barrera: el índice único rechazó la cita con el mismo mensaje.
- **El caso `<=` no lo detectaba nadie.** La regla está escrita en C# y en SQL, y solo se probaba la primera. Se agregó `DosCitasPuedenSerConsecutivas`.

Con la interfaz de Cabida se introdujeron 9 fallos más en `huecos.ts`. Las pruebas de Angular detectaron 7. De los otros dos, uno no cambiaba ningún resultado y el otro sí era un caso sin probar: llamaba "liberado" a un hueco que solo tocaba la cita cancelada. Se agregó esa prueba y ahora lo detecta.

## Errores reales que encontró la suite

| Error | Lo encontró | Corrección |
|---|---|---|
| Desde las 19:00 se aceptaba una fecha de nacimiento de mañana, porque "hoy" se calculaba en UTC | Unitaria | Usa el día de la clínica |
| Con un horario desde las 8:10 se ofrecían horas que no se podían reservar | Unitaria | Los horarios exigen múltiplos de 15 minutos |
| La cédula de un paciente repetido quedaba en los logs, dentro del error de SQL Server | Integración | Ese registro de EF Core está desactivado |
| Con la política de seguridad de Nginx, la página cargaba sin estilos y las demás pruebas de interfaz pasaban | A mano; ahora, `carga.spec.ts` | Angular ya no incrusta ese script |
| Una fecha del año 9999 o un bloque de horario vacío provocaban un error 500 | Integración | Responden 422 |

## GitHub Actions

[`pruebas.yml`](../.github/workflows/pruebas.yml) ejecuta los mismos comandos en cada pull request. Cinco trabajos corren en paralelo, guardan sus reportes 14 días y un sexto, **Control de calidad**, falla si alguno no terminó bien.

En `main`, [`desplegar.yml`](../.github/workflows/desplegar.yml) llama a esas mismas pruebas antes de publicar nada. Una rama `ensayo/…` también las ejecuta, pero nunca publica: sirve para ver el control bloquear.

También conviene exigir *Control de calidad* en las reglas de protección de `main`. Es un ajuste de GitHub que aún no está activado.

> **Comprobado el 22-12-2026.** La [primera ejecución en GitHub](https://github.com/dbolanos-s/sistema-citas-clinica/actions/runs/51198493274) pasó completa en 2 min 40 s, incluido *Control de calidad*.

## Límites

- axe detecta solo una parte de los problemas de accesibilidad. Falta una revisión manual con lector de pantalla.
- Playwright usa solo Chromium. Firefox y Safari no están probados.
- No hay pruebas de carga ni de seguridad ofensiva.
- Newman 6.2.3 arrastra dependencias con vulnerabilidades conocidas y sin corrección (`npm audit` en `pruebas/`). Solo se usa en las pruebas, contra una API local, y no llega a la aplicación.
- Los fallos a propósito se introdujeron a mano. No es una medición completa de mutaciones.
