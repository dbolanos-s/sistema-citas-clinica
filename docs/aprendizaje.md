# Guía de aprendizaje

Esta guía explica cada hito con lo que ya conoces (Django REST Framework, React, PostgreSQL). Lee los archivos en el orden indicado, con el proyecto en marcha. **Haz las tareas "Tu turno" sin copiar código generado:** son lo que te permitirá decir que el proyecto también es tuyo.

## Equivalencias rápidas

| Ya conoces | Aquí se llama |
|---|---|
| `settings.py` | `Program.cs` y `appsettings.json` |
| `models.py` | `Dominio/Entidades.cs` y `Datos/ClinicaDbContext.cs` |
| `makemigrations` / `migrate` | `dotnet ef migrations add` / `dotnet ef database update` |
| Serializer | DTO con anotaciones (`Dtos/Dtos.cs`) |
| ViewSet | Controlador |
| `permission_classes` | `[Authorize(Roles = "...")]` |
| `request.user` | `IUsuarioActual` |
| `QuerySet` | LINQ sobre un `DbSet` |
| `select_for_update()` | `WITH (UPDLOCK)` |
| `useState`, `useMemo`, `useEffect` | `signal`, `computed`, `effect` |
| Context | Servicio con `providedIn: 'root'` |
| `props` y callbacks | `input()` y `output()` |
| `pip` / `npm` | NuGet / `npm` |
| `pytest`, `assert`, `pytest.raises` | xUnit, `Assert.Equal`, `Assert.Throws` |
| `@pytest.mark.parametrize` | `[Theory]` con `[InlineData]` |
| Fixture de función / de sesión | Constructor de la clase / `ICollectionFixture` |
| `APIClient` de DRF | `WebApplicationFactory` |

---

## Hito 1. Base del proyecto

**Qué se hizo.** Un contenedor con SQL Server y un script que crea claves aleatorias y las guarda fuera del código.

**Por qué.** Una clave subida a Git queda en el historial aunque luego la borres. Por eso el repositorio solo contiene `.env.example`, sin valores reales. La API lee las claves de `user-secrets`, una carpeta de tu usuario de Windows; en un servidor las leería de variables de entorno, sin cambiar código.

**Lee:** `docker-compose.yml`, `.env.example`, `scripts/preparar-entorno.ps1`, `docs/plan.md`.

**Preguntas de entrevista**

1. *¿Dónde guardas los secretos?* En local, en user-secrets; en producción, en variables de entorno o un almacén como Azure Key Vault. Nunca en el repositorio.
2. *¿Qué diferencia hay entre imagen y contenedor?* La imagen es la plantilla; el contenedor es una ejecución de esa plantilla.
3. *¿Qué pasa con los datos si borras el contenedor?* Se conservan, porque están en un volumen (`datos-sql`). Se pierden si borras el volumen.
4. *¿Por qué .NET 10 y no 11?* La 10 es LTS. Al elegir, la 11 terminaba su soporte el mismo día, así que no daba más plazo.

**Tu turno.** Conéctate a la base con la extensión de SQL Server de VS Code y escribe una consulta con `JOIN` que liste las citas con el nombre del paciente y del médico.

---

## Hito 2. Modelo de datos y migraciones

**Qué se hizo.** Siete tablas descritas como clases de C#. EF Core generó la migración que las crea.

**Por qué.** Es la misma idea que en Django. Hay dos diferencias: en EF Core las relaciones se cargan de forma explícita con `Include` (si lo olvidas, llegan en `null`), y los cambios se guardan todos juntos con `SaveChangesAsync`, no con un `.save()` por objeto.

**Lee:** `Dominio/Entidades.cs`, `Datos/ClinicaDbContext.cs`, `Datos/Migraciones/*_Inicial.cs`, `Datos/DatosDemo.cs`.

**Preguntas de entrevista**

1. *¿Qué es un DbContext?* Representa una sesión con la base: contiene las tablas y sigue los cambios de los objetos cargados. Se crea uno por solicitud.
2. *¿Para qué sirve `AsNoTracking()`?* Evita seguir los cambios en consultas de solo lectura. Ahorra memoria y tiempo.
3. *¿Por qué hay restricciones en la base si ya validas en el código?* Porque la base es la última barrera: protege también de errores del código y de otros programas que escriban en ella.
4. *¿Qué es un índice único filtrado?* Un índice que solo vigila algunas filas. Aquí impide dos citas con el mismo médico e inicio, pero ignora las canceladas para que ese espacio se pueda volver a usar.
5. *¿Por qué guardar las fechas en UTC?* Para que un instante signifique lo mismo en cualquier servidor. Se convierte a hora de Guayaquil al mostrar y al comparar con el horario.

**Tu turno.** Agrega a `Paciente` un campo opcional `ContactoEmergencia`: propiedad, longitud máxima, DTO, migración y campo en el formulario de Angular. Recorre todas las capas.

---

## Hito 3. Seguridad

**Qué se hizo.** Inicio de sesión que devuelve un JWT, contraseñas con hash y permisos por rol. Todo endpoint exige sesión, salvo el de ingreso.

**Por qué.** Hay dos niveles de permiso. El **rol** se comprueba con `[Authorize(Roles = ...)]`. Pero "este paciente es de este médico" depende de los datos, y eso lo comprueba `AccesoPacientes`. Olvidar el segundo nivel es una de las fallas más comunes en las API: se llama IDOR o *Broken Object Level Authorization*.

**Lee:** `Program.cs` (autenticación), `Servicios/AuthService.cs`, `Servicios/PacienteService.cs` (clase `AccesoPacientes`), `Controllers/PacientesController.cs`, `Infraestructura/ManejadorExcepciones.cs`.

**Preguntas de entrevista**

1. *¿Qué diferencia hay entre 401 y 403?* 401: no sé quién eres. 403: sé quién eres, pero no puedes hacer esto.
2. *¿Un JWT está cifrado?* No, está firmado. Cualquiera puede leerlo, pero no modificarlo sin invalidar la firma. Por eso no lleva datos sensibles.
3. *¿Por qué usar hash y no cifrado en las contraseñas?* El hash no se puede revertir. Además lleva una sal distinta por usuario y es lento a propósito, para frenar los ataques por fuerza bruta. Aquí se usa PBKDF2, con `PasswordHasher` de ASP.NET Core.
4. *¿Cómo invalidas un JWT antes de que venza?* Por sí solo no se puede. Aquí cada solicitud consulta si el usuario sigue activo; cuesta una lectura, pero desactivarlo tiene efecto inmediato.
5. *¿Basta con ocultar un botón en Angular?* No. Cualquiera puede llamar a la API sin la interfaz. Ocultar mejora la experiencia; la seguridad está en el servidor.

**Tu turno.** Crea `POST /api/auth/cambiar-contrasena`, que pida la contraseña actual y la nueva. Decide qué código responder si la actual es incorrecta y explica por qué.

---

## Hito 4. Reglas de citas y concurrencia

**Qué se hizo.** Reservar, reprogramar y cancelar, con reglas de solapamiento, horario y pasado.

**Por qué.** Este es el punto más valioso para una entrevista. El código ingenuo hace: "¿está libre?" y luego "guardar". Entre esos dos pasos, otra solicitud puede hacer la misma pregunta y recibir la misma respuesta. Se llama **condición de carrera**.

```text
Sin bloqueo                           Con bloqueo del médico
A: ¿libre? sí                         A: bloquea la fila del médico
B: ¿libre? sí                         B: intenta bloquear… espera
A: guarda                             A: ¿libre? sí, guarda, confirma
B: guarda  ← ¡solapadas!              B: ¿libre? no → 409
```

El bloqueo es por médico: reservas con médicos distintos no se esperan entre sí. En PostgreSQL podrías usar una restricción de exclusión (`EXCLUDE USING gist`); SQL Server no la tiene.

**Lee:** `Dominio/ReglasCita.cs`, `Servicios/CitaService.cs`, `Repositorios/Repositorios.cs` (método `ConAgendaBloqueadaAsync`), y luego las pruebas `ReglasCitaTests.cs` y `CitaServiceTests.cs`.

**Preguntas de entrevista**

1. *¿Cómo sabes si dos intervalos se solapan?* Si cada uno empieza antes de que termine el otro: `a.inicio < b.fin && b.inicio < a.fin`. Con "menor" estricto, dos citas seguidas no chocan.
2. *¿Cómo evitas la doble reserva?* Con una transacción que bloquea la fila del médico antes de consultar. Lo comprobé: al quitar el bloqueo, en cada ronda de 8 solicitudes simultáneas entraban 4 citas solapadas; con él, una.
3. *¿No bastaba el índice único?* No. Solo detecta citas que empiezan a la misma hora. Una de 9:00 a 10:00 y otra de 9:30 a 10:30 pasarían.
4. *¿Qué diferencia hay entre bloqueo pesimista y optimista?* El pesimista hace esperar a los demás; el optimista deja trabajar a todos y rechaza al guardar si algo cambió. Aquí elegí el pesimista porque el conflicto puede venir de una fila nueva, no de una fila ya leída.
5. *¿Por qué inyectas el reloj?* Para que las pruebas fijen la hora. Con `DateTime.Now` dentro del código, una prueba podría pasar hoy y fallar mañana.

**Tu turno.** Impide que un paciente tenga dos citas a la misma hora con médicos distintos. Empieza por una prueba en `CitaServiceTests.cs` que falle, luego hazla pasar. Después piensa: ¿el bloqueo del médico protege también esta regla ante dos solicitudes simultáneas?

---

## Hito 5. Verificación de la API

**Qué se hizo.** Un script envía solicitudes reales y compara cada respuesta con la esperada: 401, 403, reglas y reservas simultáneas.

**Por qué.** Las pruebas xUnit usan una base en memoria: son rápidas, pero no pueden demostrar que el bloqueo de SQL Server funciona ni que los permisos están bien puestos. Cada tipo de prueba responde una pregunta distinta. La suite completa está en los hitos 8 a 13.

**Lee:** `scripts/verificar-api.mjs`, `backend/tests/SistemaCitas.Tests/Dobles.cs`.

**Preguntas de entrevista**

1. *¿Qué diferencia hay entre prueba unitaria y de integración?* La unitaria aísla una pieza con sustitutos; la de integración comprueba que varias piezas reales funcionan juntas.
2. *¿Cómo sabes que una prueba sirve?* Rompiendo el código a propósito y viendo que falla. Así se comprobó la de concurrencia.
3. *¿Por qué usar interfaces en los repositorios?* Para poder sustituir la base de datos en las pruebas sin tocar el servicio.

**Tu turno.** Agrega una comprobación al script: que un médico no pueda cancelar una cita (403).

---

## Hito 6. Interfaz en Angular

**Qué se hizo.** Ingreso, agenda, pacientes, médicos e historial. Cada rol ve solo sus acciones.

**Por qué.** Angular trae de serie lo que en React eliges por separado: rutas, formularios, cliente HTTP e inyección de dependencias. Los *signals* se parecen a los hooks, con una diferencia: `computed` y `effect` detectan solos de qué dependen, sin una lista de dependencias.

**Lee:** `app.config.ts`, `app.routes.ts`, `core/sesion.service.ts`, `core/autenticacion.interceptor.ts`, `core/carga.ts`, y al final `paginas/agenda/`.

**Preguntas de entrevista**

1. *¿Qué es la inyección de dependencias?* Una clase pide lo que necesita (`inject(ApiService)`) y Angular se lo entrega. ASP.NET Core hace lo mismo con los parámetros del constructor.
2. *¿Qué hace un interceptor?* Procesa todas las llamadas HTTP. Este agrega el token y cierra la sesión si llega un 401.
3. *¿Qué hace una guardia de ruta?* Decide si se puede entrar en una página. Es comodidad, no seguridad.
4. *¿Qué pasa si dos búsquedas responden en desorden?* `Carga` numera cada consulta e ignora las respuestas viejas.
5. *¿Cómo cuidaste la accesibilidad?* Con HTML nativo (`<dialog>`, `<label>`, `<table>`), foco visible, mensajes que leen los lectores de pantalla y navegación con teclado. Falta una auditoría formal.

**Tu turno.** Agrega a la agenda un filtro por especialidad con un `<select>`, un `signal` y un `computed`. No necesitas tocar la API.

---

## Hito 7. Documentación y arranque desde cero

**Qué se hizo.** El README, y una prueba de sus pasos en un clon limpio con una base nueva.

**Por qué.** "En mi máquina funciona" no ayuda a quien revisa tu repositorio.

**Lee:** `README.md`, y en especial "Límites de esta versión".

**Preguntas de entrevista**

1. *¿Qué mejorarías?* Un usuario de base con permisos mínimos, registro de quién lee cada historial y token en cookie `HttpOnly`.
2. *¿Usaste IA?* Sí. Sé sincera: di qué generó la herramienta, qué revisaste y qué programaste tú. Prepárate para explicar cualquier archivo.
3. *¿Por qué un solo proyecto de API y no varios?* Las capas están separadas por carpetas. Varios proyectos harían que el compilador vigile las dependencias, pero para este tamaño era ceremonia de más.

**Tu turno.** Graba para ti una explicación de cinco minutos del hito 4, sin leer. Donde te trabes, vuelve al código.

---

# Suite de pruebas

Cómo ejecutar cada nivel, qué cubre y qué cifras dio está en [pruebas.md](pruebas.md). Aquí está el porqué.

## Hito 8. Pruebas unitarias

**Qué se hizo.** Pasaron de 29 a 93 y ahora cubren los cinco servicios. Usan listas en memoria en lugar de la base, y un reloj que fija la prueba.

**Por qué.** Son las más baratas: todas juntas tardan unos segundos. Por eso los casos límite van aquí. Casi todos los errores viven en los bordes: ¿una cita que empieza *justo ahora* se puede cancelar? ¿Un rango de *exactamente* 92 días es válido?

En xUnit, cada prueba crea una instancia nueva de la clase. El constructor hace el papel de un fixture de pytest: nada pasa de una prueba a otra.

**Dos errores reales que encontraron**

| Error | Por qué pasaba |
|---|---|
| Entre las 19:00 y la medianoche se aceptaba una fecha de nacimiento de mañana | "Hoy" se calculaba en UTC, que ya iba un día adelante |
| Con un horario desde las 8:10, la agenda ofrecía horas imposibles de reservar | Las citas empiezan en múltiplos de 15 minutos, pero los horarios no tenían esa regla |

**Lee:** `Dobles.cs` (clases `RelojFijo` y `BaseEnMemoria`), `CitaServiceTests.cs`, `MedicoServiceTests.cs`, y los dos commits que empiezan con "Corrige la fecha" y "Rechaza horarios".

**Preguntas de entrevista**

1. *¿Qué pruebas primero?* Lo que duele si falla: reglas de negocio y permisos. Después, los límites de cada regla.
2. *¿Qué es un doble de prueba?* Un sustituto de una dependencia. `BaseEnMemoria` es un *fake*: funciona de verdad, pero de forma simplificada. Un *mock* solo comprueba qué llamadas recibió.
3. *¿Qué riesgo tienen los dobles?* Que se comporten distinto que lo real. Aquí la base en memoria no tiene índices ni bloqueos, así que hacen falta pruebas de integración.
4. *¿Cómo pruebas algo que depende de la hora?* Se inyecta el reloj. Así se puede probar qué pasa a las 20:00 a cualquier hora del día.
5. *¿Qué significa Arrange, Act, Assert?* Preparar, ejecutar y comprobar. Es el orden de cada prueba.

**Tu turno.** Decide si una cita debería poder cancelarse hasta 2 horas antes, y no hasta el último minuto. Escribe primero las pruebas del límite (2 horas exactas, y un minuto menos), mira cómo fallan y luego cambia la regla.

---

## Hito 9. Pruebas de integración

**Qué se hizo.** La API completa funciona en memoria, conectada a un SQL Server que se crea en Docker para las pruebas y se borra al terminar.

**Por qué.** EF Core ofrece una base en memoria, pero no ejecuta SQL ni tiene restricciones, transacciones o bloqueos. Una prueba de concurrencia pasaría sin demostrar nada.

Dos ideas que vale la pena explicar en una entrevista:

- **Las rutas se leen de la propia API.** `LaMatrizIncluyeTodasLasRutas` falla si alguien agrega una ruta y no decide qué rol puede usarla. La prueba del 401 también recorre todas.
- **Nunca toca tu base de desarrollo.** El entorno se llama `Pruebas`, así que no lee tus user-secrets. Si faltara la conexión, fallaría.

**El error real que encontró.** Una fecha del año 9999 o un bloque de horario vacío provocaban un error 500. Ahora responden 422.

**Lee:** `ApiDePrueba.cs`, `PruebaDeApi.cs`, `SeguridadTests.cs`, `ConcurrenciaTests.cs`, `BaseDeDatosTests.cs`.

**Preguntas de entrevista**

1. *¿Por qué Testcontainers y no una base compartida?* Cada ejecución empieza limpia, elige un puerto libre y no depende de qué dejó otra persona. Funciona igual en tu equipo y en GitHub Actions.
2. *¿Cómo evitas que unas pruebas afecten a otras?* Cada una crea sus propios médicos y pacientes. No hace falta borrar nada entre ellas.
3. *¿Cómo pruebas la doble reserva?* Con ocho solicitudes simultáneas que se solapan pero empiezan a horas distintas. Así el índice único no puede ayudar, y solo pasa una si el bloqueo funciona.
4. *¿Por qué al escribir se espera un 400 si el rol sí tiene permiso?* Se envía un cuerpo vacío. El permiso se revisa antes que los datos: 403 significa "no puedes" y 400, "puedes, pero faltan datos". Así se prueba el permiso sin cambiar nada.
5. *¿Qué comprueba `HasPendingModelChanges`?* Que nadie cambió las entidades sin crear la migración. Es como `makemigrations --check` en Django.

**Tu turno.** Agrega la ruta `GET /api/pacientes/{id}/citas`. Antes de escribir la prueba, ejecuta la suite y mira qué prueba te avisa que falta decidir los permisos.

---

## Hito 10. Pruebas de API con Postman y Newman

**Qué se hizo.** Una colección de 32 solicitudes con sus comprobaciones. Se usa en Postman con clics, o en la terminal con Newman.

**Por qué, si ya hay integración.** Esta prueba la API **desde fuera**: el programa compilado, por la red, sin conocer su código. También sirve de documentación: otra persona la importa y ve cómo se usa la API.

Cada solicitud guarda en variables lo que necesita la siguiente (el token, el paciente, la cita). El archivo de entorno no contiene la contraseña: la escribes tú o la pasa el script.

**Lee:** `pruebas/api/citas.postman_collection.json` (mejor desde Postman) y la función `conApi` de `scripts/pruebas.mjs`.

**Preguntas de entrevista**

1. *¿Qué diferencia hay entre Postman y Newman?* Postman es la aplicación con ventanas; Newman ejecuta la misma colección en la terminal, y por eso sirve en un pipeline.
2. *¿Cómo manejas los secretos en una colección?* Con una variable de tipo secreto, vacía en el repositorio. El valor llega al ejecutar.
3. *¿Qué desventaja tiene encadenar solicitudes?* Si falla una, fallan las siguientes, y hay que mirar la primera. A cambio, recorre un caso real de principio a fin.

**Tu turno.** Importa la colección en Postman y agrega una solicitud: reprogramar una cita cancelada debe responder 409. Decide en qué carpeta va y expórtala al repositorio.

---

## Hito 11. Pruebas de interfaz con Playwright

**Qué se hizo.** 36 pruebas en un navegador real: ingreso, reservar, reprogramar, cancelar, qué ve cada rol y una revisión automática de accesibilidad con axe.

**Por qué.** Son las únicas que ven lo mismo que una persona. También son las más lentas, así que cubren los recorridos importantes y dejan los casos límite a las unitarias.

**Las tres reglas para que no sean inestables**

1. **Selectores accesibles.** `getByRole('button', { name: 'Reservar cita' })` busca como un lector de pantalla. Si cambias una clase de CSS, la prueba sigue; si rompes la accesibilidad, falla.
2. **Sin esperas fijas.** `expect(...).toBeVisible()` reintenta hasta que se cumple. Un `sleep(2)` es lento cuando sobra y falla cuando no alcanza.
3. **Datos propios.** Cada prueba usa un paciente nuevo y un día distinto de la agenda.

Los reintentos están desactivados a propósito: esconderían una prueba inestable.

**Lee:** `pruebas/interfaz/apoyo.ts`, `citas.spec.ts`, `roles.spec.ts`, `accesibilidad.spec.ts`.

**Preguntas de entrevista**

1. *¿Qué es una prueba inestable (flaky)?* Una que a veces pasa y a veces falla sin que cambie el código. Es peligrosa porque el equipo aprende a ignorar los fallos.
2. *¿Por qué preparas datos con la API y no con clics?* Es más rápido, y si la prueba de cancelar falla sé que el problema está en cancelar, no en reservar.
3. *¿Con axe basta para decir que es accesible?* No. Solo detecta lo que se puede medir, como el contraste o una etiqueta que falta. No sabe si el orden de lectura tiene sentido. Falta una revisión manual.
4. *¿Cómo investigas un fallo que solo ocurre en CI?* Descargo el artefacto y abro la traza de Playwright: muestra la pantalla, la red y la consola en cada paso.

**Tu turno.** Ejecuta `node scripts/pruebas.mjs interfaz --ui` y mira las pruebas paso a paso. Después escribe una: el administrador agrega una franja al horario de un médico y, al volver a abrirlo, sigue ahí. Usa un médico creado por la prueba para no cambiar los demás.

---

## Hito 12. Cobertura, sin engañarse

**Qué se hizo.** Se mide qué líneas y ramas ejecutan las pruebas. La suite falla si los servicios bajan del 70 % con las unitarias.

**Por qué con cuidado.** La primera medición decía 100 %, y era falsa. La configuración excluía el código "generado por el compilador", y C# marca así los métodos `async`: justo casi toda la lógica. Al corregirla, pasó de medir 423 líneas a medir 997. **Desconfía de una cifra demasiado buena.**

La cobertura dice qué código *no* está probado. No dice que el resto esté *bien* probado: una prueba sin `Assert` también suma. Por eso además se introdujeron fallos a propósito; los resultados están en [pruebas.md](pruebas.md).

**Lee:** `backend/tests/cobertura.runsettings` y abre `resultados/cobertura/index.html` después de ejecutar la suite.

**Preguntas de entrevista**

1. *¿Qué diferencia hay entre cobertura de líneas y de ramas?* En `if (a) b();` una sola prueba cubre todas las líneas. Para cubrir las dos ramas hace falta también el caso en que `a` es falso.
2. *¿Conviene exigir 100 %?* No. Empuja a escribir pruebas sin valor. Es mejor una meta razonable y revisar a mano lo que queda fuera.
3. *¿Qué son las pruebas de mutación?* Se cambia el código a propósito y se mira si alguna prueba falla. Mide la calidad de las pruebas, no la cantidad. Aquí se hizo a mano; Stryker lo automatiza.

**Tu turno.** En `ReglasCita.SeSolapan` cambia un `<` por `<=`. Antes de ejecutar, predice qué pruebas fallarán. Ejecuta, compara y deshaz el cambio con `git checkout`.

---

## Hito 13. GitHub Actions

**Qué se hizo.** Un flujo ejecuta todo en cada pull request y en `main`, y guarda los reportes. Un trabajo final, *Control de calidad*, solo pasa si pasaron todos los demás.

**Por qué un control final.** El futuro despliegue dependerá de un solo nombre. Si mañana se agrega otro nivel de pruebas, solo hay que sumarlo a la lista del control.

Tiene una trampa: necesita `if: always()`. Sin eso, cuando una prueba falla el control se *omite*, y GitHub da por buena una comprobación omitida.

**Lee:** `.github/workflows/pruebas.yml`.

**Preguntas de entrevista**

1. *¿Qué diferencia hay entre integración continua y despliegue continuo?* La primera comprueba cada cambio de forma automática. La segunda, además, lo publica. Aquí solo está la primera.
2. *¿Por qué los trabajos van en paralelo?* Son independientes, cada uno en su propia máquina. El tiempo total se acerca al del más lento, no a la suma.
3. *¿Por qué `permissions: contents: read`?* Mínimo privilegio. Si una dependencia fuera maliciosa, no podría escribir en el repositorio.
4. *¿Por qué CI usa los mismos comandos que tu equipo?* Para poder reproducir un fallo sin adivinar. El YAML solo prepara la máquina y llama al script.

**Tu turno.** Cuando la rama esté en GitHub, rompe una prueba a propósito en otra rama, abre un pull request y mira cómo queda. Descarga el reporte, encuentra el fallo solo con él y cierra el pull request sin fusionarlo.

---

# Rediseño

## Hito 14. Cabida: comparar, diferenciar y rediseñar

**Qué se hizo.** Se compararon cuatro sistemas reales, se eligió algo que ninguno mostraba (el tiempo libre como protagonista) y se rehízo toda la interfaz alrededor de esa idea, con nombre y logo. El backend no cambió.

**Por qué el backend no cambió.** Un hueco es el horario menos las citas, y la API ya entregaba ambas cosas. Adelantar una cita es reprogramarla, que también existía. Si la API está bien separada de la interfaz, una función nueva puede salir de combinar lo que hay.

**El cálculo vive en una función pura.** `calcularHuecos` recibe horario, citas y la hora actual, y devuelve una lista. No usa Angular, ni HTTP, ni el reloj. Es la misma idea que `ReglasCita` en C#: por eso se prueba en milisegundos, como una función de Python con pytest.

**Nada de estado repetido.** Los huecos no se guardan: son un `computed`, como `useMemo` en React. Al cancelar una cita solo se recargan las citas, y los huecos, la semana y la lista se actualizan solos.

**Lee, en orden:** `docs/diseno.md`, `frontend/src/app/core/huecos.ts`, `huecos.spec.ts` y `paginas/agenda/panel-hueco.ts`.

**Preguntas de entrevista**

1. *¿Qué hace distinto a tu proyecto?* La mayoría de agendas dibuja las citas. Esta resalta el tiempo que se está perdiendo, suma una cancelación con el tiempo libre de al lado y propone a quién adelantar.
2. *Si la interfaz calcula los huecos, ¿no puede equivocarse?* Puede quedar desactualizada si otra persona reserva a la vez. Por eso el servidor vuelve a comprobar todo al guardar. La interfaz sugiere; la API decide.
3. *¿Por qué no mueve las citas sola?* Porque el paciente tiene que aceptar. Automatizar sin permiso crearía más problemas que un hueco vacío.
4. *¿Cómo sabes que funciona mejor?* Todavía no lo sé. Habría que medir qué porcentaje de cancelaciones se llena antes y después, con recepcionistas reales.

**Tu turno.** Hoy el orden es por aprovechamiento y después por días ganados. Cambia `citasQueCaben` para que los días ganados vayan primero. Predice qué prueba fallará, ejecútalo con `node scripts/pruebas.mjs frontend` y deshaz el cambio.

---

# Despliegue

## Hito 15. Contenedores

**Qué se hizo.** Una imagen para la API y otra para la web. Un comando levanta todo, y las mismas pruebas de siempre se ejecutan contra esas imágenes.

**Por qué.** "En mi equipo funciona" deja de ser un problema si el equipo viaja con el programa. Una imagen lleva .NET, las bibliotecas y tu código ya compilado.

**Varias etapas.** Para compilar hace falta el SDK; para ejecutar, no. El `Dockerfile` compila en una etapa y copia solo el resultado a otra. Es como entregar el plato servido y no la cocina.

**El error real que encontró.** Nginx envía una política de seguridad que bloquea scripts incrustados en la página. Angular usaba uno para cargar los estilos, así que la página salía sin diseño, **y las 36 pruebas de interfaz pasaban**. Buscaban textos y botones, que seguían ahí. Lo vi al abrir la página. Ahora `carga.spec.ts` lo detecta.

**Lee, en orden:** `backend/Dockerfile`, `backend/.dockerignore`, `frontend/nginx/default.conf.template`, `docker-compose.completo.yml` y `conContenedores` en `scripts/pruebas.mjs`.

**Preguntas de entrevista**

1. *¿Qué diferencia hay entre una imagen y un contenedor?* La imagen es la plantilla, y no cambia. El contenedor es una copia en marcha. Se parece a una clase y un objeto.
2. *¿Por qué se copia primero el `.csproj` y después el código?* Docker guarda cada paso y lo reutiliza si no cambió. Las dependencias cambian poco; el código, siempre. Así no se descargan en cada construcción.
3. *¿Por qué no correr como root?* Si alguien toma el control de la API, tendría menos permisos para escapar del contenedor. La imagen de la API ni siquiera tiene consola.
4. *¿Por qué Nginx delante y no exponer la API?* El navegador ve una sola dirección, sin CORS, y hay un solo punto de entrada que proteger.
5. *Detrás de un proxy, ¿cómo sabes quién hace la solicitud?* Por `X-Forwarded-For`. Pero el visitante también puede escribir esa cabecera. Por eso la API solo lee la última dirección, la que agregó nuestro Nginx.

**Tu turno.** Ejecuta `docker history citas-api:local` y encuentra qué capa contiene tu código y cuánto pesa. Después cambia un texto en un controlador, reconstruye y mira qué pasos dicen `CACHED`. Explica por qué.

---

## Hito 16. Salud, logs y configuración

**Qué se hizo.** Dos rutas de salud, logs en JSON sin datos personales y toda la configuración por variables de entorno.

**Por qué dos rutas.** *¿Estás vivo?* y *¿puedes atender?* son preguntas distintas. Si la base se cae y la única ruta falla, la plataforma reiniciaría la API una y otra vez sin arreglar nada.

**Los datos personales se escapan por donde no miras.** Nadie escribió `log(cedula)`. Al repetir una cédula, SQL Server la puso en su mensaje de error y EF Core registró el error completo. La prueba `LosLogsNoContienenDatosPersonalesNiCredenciales` lo demostró antes de corregirlo.

**Lee:** `Infraestructura/Salud.cs`, `RegistroDeSolicitudes.cs`, `ConexionConReintentos.cs` y `DespliegueTests.cs`.

**Preguntas de entrevista**

1. *¿Qué ventaja tiene un log en JSON?* Se puede consultar como una tabla: todas las respuestas 500 de ayer, por ejemplo. Con texto libre habría que adivinar el formato.
2. *¿Por qué registras la plantilla de la ruta y no la dirección?* `?buscar=` lleva nombres y cédulas. Con la plantilla sé qué función se usó, sin saber sobre quién.
3. *¿Dónde van los secretos?* Fuera del código y de la imagen. Cualquiera que descargue una imagen puede leer sus variables. Llegan al arrancar.
4. *¿Por qué solo reintentas abrir la conexión y no la operación completa?* Al abrir todavía no se envió nada, así que repetir es inofensivo. Repetir una reserva cuya respuesta se perdió podría duplicarla.

**Tu turno.** Con los contenedores en marcha, detén solo la base (`docker stop citas-completo-db-1`). Predice qué responderá cada ruta de salud, compruébalo y busca en los logs de la API el motivo.

---

## Hito 17. Migraciones que permiten volver atrás

**Qué se hizo.** Las migraciones pasaron a un comando aparte, con más permisos que la API. Se ensayó un despliegue con cambio de base y su vuelta atrás.

**Por qué no migrar al arrancar.** La API necesitaría permiso para borrar tablas todo el tiempo, y dos copias lo intentarían a la vez. En Django también se ejecuta `migrate` aparte.

**La idea clave: expandir y luego contraer.** Volver al código anterior es fácil. Volver la base puede borrar datos. La solución es que cada migración sea compatible con la versión anterior: primero agregas la columna; cuando nadie usa la vieja, la borras en otro despliegue.

**Lee:** `Datos/Comandos.cs` y la sección "¿Se puede volver atrás?" de `docs/despliegue.md`.

**Preguntas de entrevista**

1. *¿Cómo renombrarías una columna sin cortar el servicio?* En tres despliegues: agrego la nueva y escribo en ambas; copio los datos y leo de la nueva; borro la vieja.
2. *¿Por qué para revertir la base se usa la imagen nueva?* El código que deshace un cambio está en la migración, y la imagen vieja no la tiene.
3. *¿Qué significa mínimo privilegio aquí?* La API lee y escribe filas, pero no puede ejecutar `DROP TABLE`. Una prueba lo intenta y SQL Server lo rechaza.
4. *¿Qué pasa si la migración falla?* El comando termina con código 1 y la versión nueva no arranca.

**Tu turno.** En una rama de prueba, agrega a `Paciente` un campo `Direccion` que admita vacío, crea la migración y levanta los contenedores. Luego revierte la base con `migrar 20261225230538_VersionDePaciente` y comprueba `/salud/lista` con esa imagen. ¿Por qué dice "mal" y por qué eso es correcto?

---

## Hito 18. Diseño de la nube y cierre en local

> **Es un diseño: no se validó ni se desplegó.** El proyecto se cerró como demostración local, sin gasto. En una entrevista di «lo diseñé», no «lo desplegué».

**Qué se hizo.** Los recursos de Azure están descritos en archivos Bicep. Un flujo de GitHub probaría, publicaría, desplegaría y comprobaría. Otro volvería a la versión anterior. Están en `diseno-azure`, fuera de donde GitHub los ejecutaría.

**Por qué en archivos y no con clics.** Un archivo se revisa, se repite y se borra completo. Nadie recuerda qué casillas marcó hace tres meses.

**Cómo se desplegaría sin que nadie lo note.** La versión nueva se crea sin visitas, con su propia dirección. Se comprueba ahí. Solo entonces se mueven las visitas. La anterior queda lista, y volver es mover las visitas otra vez.

**Nadie guardaría contraseñas de Azure.** GitHub firma un pase que dura minutos y dice "vengo de este repositorio y este ambiente". Azure lo comprueba. La API entra a la base de la misma forma, con su identidad.

**Lee, en orden:** `README.md`, `principal.bicep`, `base.bicep`, `app.bicep`, `desplegar.yml` y `volver.yml`, todos en `diseno-azure`.

**Preguntas de entrevista**

1. *¿Qué ventaja tiene OIDC sobre guardar una clave en GitHub?* Una clave robada sirve durante meses. El pase caduca en minutos y solo vale para este repositorio y ambiente.
2. *¿Por qué publicarías la imagen que probaste y no otra nueva?* Entre las dos construcciones puede cambiar una dependencia. Desplegaría algo que nadie probó.
3. *¿Por qué el flujo de vuelta atrás no repite las pruebas?* Esa versión ya las pasó, y durante una falla importa el tiempo.
4. *¿Cómo evitarías una factura sorpresa?* Una sola copia como máximo, apagado sin visitas, una base que se pausa al llegar al límite y una cuenta con límite de gasto. La alerta avisa, pero no detiene nada.
5. *¿Por qué no comprobar la base en la salud que consulta la plataforma?* La mantendría despierta y agotaría el límite gratuito.

**Tu turno.** En `diseno-azure/base.bicep`, busca los permisos de la identidad de GitHub. Explica por escrito qué podría hacer alguien que lograra ejecutar código en ese flujo y qué no. Después piensa por qué conviene limitar el ambiente `demo` a la rama `main`.

---

## Hito 19. Tres mejoras de buenas prácticas

**Qué se hizo.** Una revisión del código encontró tres puntos débiles y se corrigieron:

1. La zona horaria estaba escrita dos veces: en la configuración de la API y a mano (`-05:00`) en Angular.
2. Si dos personas editaban el mismo paciente, ganaba la última y la otra perdía su cambio sin aviso.
3. Angular no tenía linter ni cobertura medida.

**La zona, en un solo lugar.** La API la entrega al iniciar sesión. Angular calcula el desfase con `Intl`, porque un `-05:00` fijo falla en países con horario de verano: allí cambia dos veces al año. Si la zona está mal escrita, la API no arranca y lo dice.

**Concurrencia optimista.** Es optimista porque supone que el choque es raro: nadie espera, y solo se comprueba al guardar. Compara con el Hito 4, donde reservar bloquea la agenda (pesimista) porque allí el choque es probable y dura milisegundos. EF Core agrega la versión al `WHERE` del `UPDATE`. Si cambió, no se modifica ninguna fila y EF lanza `DbUpdateConcurrencyException`, que aquí se convierte en un 409.

**Linter y cobertura.** ESLint revisa sin ejecutar. Marcó sobre todo promesas que nadie esperaba. Aquí no eran errores, porque `Carga` guarda sus fallos, pero ahora se escribe `void` para mostrar que es a propósito.

**Lee:** `Servicios/PacienteService.cs`, `ExigirVersion` y `GuardarAsync` en `Repositorios/Repositorios.cs`, `core/fechas.ts` y `eslint.config.mjs`.

**Preguntas de entrevista**

1. *¿Qué diferencia hay entre bloqueo optimista y pesimista?* El pesimista hace esperar a los demás desde el principio. El optimista deja trabajar a todos y rechaza al que guarda con datos viejos.
2. *¿Por qué no bloquear al paciente mientras alguien lo edita?* Si esa persona se va a almorzar con el formulario abierto, nadie más podría trabajar.
3. *¿Por qué no basta con leer la versión, compararla en C# y luego guardar?* Entre la comparación y el guardado cabe otra solicitud. En el `WHERE`, la base compara y escribe en un solo paso.
4. *¿Hay un equivalente en HTTP?* Sí: `ETag` e `If-Match`, con respuesta 412. Aquí la versión va en el cuerpo porque es más simple para el formulario.
5. *¿Por qué la cobertura de Angular es baja en total?* Mide solo Vitest. Las páginas se prueban con Playwright, que no cuenta líneas. Por eso la meta se exige solo a `core`, donde está la lógica.

**Tu turno.** Los médicos tienen el mismo problema: si dos administradores editan al mismo médico, gana el último. Aplica allí la misma solución, con su migración y su prueba en `ConcurrenciaTests`.
