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

**Por qué.** Las pruebas xUnit usan una base en memoria: son rápidas, pero no pueden demostrar que el bloqueo de SQL Server funciona ni que los permisos están bien puestos. Cada tipo de prueba responde una pregunta distinta. La suite completa será otro proyecto.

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

1. *¿Qué mejorarías?* Un usuario de base con permisos mínimos, registro de quién lee cada historial, token en cookie `HttpOnly` y las pruebas de integración.
2. *¿Usaste IA?* Sí. Sé sincera: di qué generó la herramienta, qué revisaste y qué programaste tú. Prepárate para explicar cualquier archivo.
3. *¿Por qué un solo proyecto de API y no varios?* Las capas están separadas por carpetas. Varios proyectos harían que el compilador vigile las dependencias, pero para este tamaño era ceremonia de más.

**Tu turno.** Graba para ti una explicación de cinco minutos del hito 4, sin leer. Donde te trabes, vuelve al código.
