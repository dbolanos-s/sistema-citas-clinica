# Cabida

![Cabida](docs/marca/cabida.png)

**La agenda que encuentra dónde cabe cada paciente.** Aplicación web para una clínica pequeña: citas sin solapamientos, pacientes, médicos con sus horarios e historial clínico con acceso según el rol.

**Backend:** ASP.NET Core 10, Entity Framework Core y SQL Server. **Frontend:** Angular 22 con TypeScript.

> Proyecto de portafolio de Doménica Bolaños. Todos los datos son ficticios. No está preparado para datos reales de pacientes.

![Agenda del día: las citas en violeta y el tiempo libre resaltado en amarillo](docs/capturas/agenda.jpg)

## Qué hace

- **Muestra el tiempo libre y ayuda a llenarlo.** Si se cancela una cita, suma el tiempo libre de al lado y propone qué citas futuras se pueden adelantar. Es lo que la distingue de otras agendas: la comparación está en [docs/diseno.md](docs/diseno.md).
- **Reservar, reprogramar y cancelar citas.** No permite citas solapadas para un mismo médico, fuera de su horario ni en el pasado.
- **Resiste solicitudes simultáneas.** Si dos personas reservan el mismo espacio a la vez, solo una lo consigue.
- **Inicio de sesión con JWT y tres roles**, aplicados en el servidor:

| Acción | Administrador | Recepción | Médico |
|---|:-:|:-:|:-:|
| Ver pacientes | Todos | Todos | Solo los suyos |
| Crear y editar pacientes | Sí | Sí | No |
| Crear y editar médicos y horarios | Sí | No | No |
| Ver citas | Todas | Todas | Solo las suyas |
| Reservar, reprogramar y cancelar | Sí | Sí | No |
| Leer historial clínico | Sí | No | Solo de sus pacientes |
| Escribir en el historial | No | No | Solo de sus pacientes |

- **Errores uniformes** con ProblemDetails, validación de entradas y documentación con Swagger.

## Arquitectura

```text
Angular (4200) ──/api──► Controladores ──► Servicios ──► Repositorios ──► EF Core ──► SQL Server
                          HTTP y roles       reglas        consultas                    (Docker)
```

| Carpeta | Contenido |
|---|---|
| `backend/src/SistemaCitas.Api/Controllers` | Rutas HTTP y permisos por rol |
| `backend/src/SistemaCitas.Api/Servicios` | Casos de uso y reglas que dependen de los datos |
| `backend/src/SistemaCitas.Api/Dominio` | Entidades y reglas puras de las citas |
| `backend/src/SistemaCitas.Api/Repositorios` | Consultas y bloqueo de la agenda |
| `backend/src/SistemaCitas.Api/Datos` | DbContext, migraciones y datos ficticios |
| `backend/tests` | Pruebas xUnit: unitarias y de integración |
| `frontend/src/app` | Interfaz en Angular |
| `pruebas` | Colección de Postman y pruebas de interfaz con Playwright |
| `scripts` | Preparación del entorno y ejecución de las pruebas |
| `diseno-azure` | Diseño para la nube, sin validar ni desplegar |

El modelo de datos y las decisiones de diseño están en [docs/plan.md](docs/plan.md). La guía de estudio, en [docs/aprendizaje.md](docs/aprendizaje.md).

## Verlo en marcha solo con Docker

Con el paso 1 de abajo hecho, un comando levanta la web, la API y la base en contenedores. No hace falta .NET ni Node para esto, salvo para ese primer paso.

```powershell
docker compose -f docker-compose.completo.yml up --build --wait
```

Abre <http://localhost:8080>. Para apagarla sin perder los datos: `docker compose -f docker-compose.completo.yml down`. La arquitectura, los logs y cómo volver a una versión anterior están en **[docs/despliegue.md](docs/despliegue.md)**.

## Cómo ejecutarlo para desarrollar

**Requisitos:** [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0), Node 22.22.3, 24.15 o 26 en adelante, y Docker Desktop en marcha. Los puertos 1433, 5080 y 4200 deben estar libres. Los comandos son para PowerShell, desde la carpeta del proyecto.

**1. Prepara las claves locales.** Crea `.env` con claves aleatorias y las copia a `dotnet user-secrets`. El parámetro indica que aceptas la [licencia de SQL Server Developer](https://go.microsoft.com/fwlink/?linkid=857698), que es gratuita solo para desarrollo y pruebas.

```powershell
powershell -ExecutionPolicy Bypass -File scripts/preparar-entorno.ps1 -AceptoEulaSqlServer
```

**2. Levanta SQL Server** y espera a que esté listo.

```powershell
docker compose up -d --wait
```

**3. Inicia la API.** La primera vez crea la base y carga los datos ficticios, y puede tardar alrededor de un minuto. Está lista cuando muestra `Now listening on: http://localhost:5080`.

```powershell
dotnet run --project backend/src/SistemaCitas.Api
```

**4. Inicia la interfaz** en otra terminal.

```powershell
npm ci --prefix frontend
```

```powershell
npm start --prefix frontend
```

Abre <http://localhost:4200>. La documentación de la API está en <http://localhost:5080/swagger>.

### Usuarios de demostración

La contraseña de todos es `Demo.Clinica2027`. Viene de `.env` y solo abre datos ficticios en tu equipo.

| Correo | Rol |
|---|---|
| `admin@clinica.example.com` | Administrador |
| `recepcion@clinica.example.com` | Recepción |
| `medico1@clinica.example.com` | Médico (Medicina general) |
| `medico2@clinica.example.com` | Médico (Cardiología) |
| `medico3@clinica.example.com` | Médico (Pediatría) |

Para usar Swagger con tu sesión: ejecuta `POST /api/auth/login`, copia el `token` y pégalo en **Authorize**.

### Detener y reiniciar

`docker compose stop` detiene la base y conserva los datos. `docker compose down -v` la **borra por completo**: al iniciar otra vez la API, se crea de nuevo con los datos ficticios.

## Pruebas

Un comando ejecuta los seis niveles y mide la cobertura. Necesita Docker en marcha y el paso 1 de arriba. No usa tu base de desarrollo: crea un SQL Server desechable y lo borra al terminar.

```powershell
node scripts/pruebas.mjs todo
```

| Nivel | Herramienta | Qué responde |
|---|---|---|
| `unitarias` | xUnit | ¿Cada regla funciona, incluidos sus límites? |
| `frontend` | ESLint y Vitest | ¿El código sigue las reglas, los huecos se calculan bien y las horas salen en la zona de la clínica? |
| `integracion` | xUnit y Testcontainers | ¿La API, los permisos y SQL Server funcionan juntos, también con solicitudes simultáneas? |
| `api` | Postman y Newman | ¿Un cliente externo puede usar la API? |
| `interfaz` | Playwright y axe | ¿Cada rol puede hacer su trabajo en el navegador? |
| `contenedores` | Docker Compose, Newman y Playwright | ¿La aplicación en contenedores funciona igual? |

Para ejecutar solo uno: `node scripts/pruebas.mjs unitarias`. La estrategia, los resultados medidos y cómo se comprobó que las pruebas detectan fallos están en **[docs/pruebas.md](docs/pruebas.md)**.

Además, `node scripts/verificar-api.mjs` comprueba permisos y concurrencia contra tu API en marcha.

## Capturas

| Llenar un hueco | Reservar una cita |
|---|---|
| ![Panel de un hueco, con una cita que se puede adelantar](docs/capturas/hueco.jpg) | ![Formulario de reserva con las horas libres](docs/capturas/reservar.jpg) |

| Ingreso | Historial clínico (médico) |
|---|---|
| ![Pantalla de ingreso con el logo](docs/capturas/ingreso.jpg) | ![Historial clínico y formulario para agregar una entrada](docs/capturas/historial.jpg) |

| Swagger | En el teléfono |
|---|---|
| ![Documentación de la API en Swagger](docs/capturas/swagger.jpg) | ![Agenda en una pantalla de teléfono](docs/capturas/movil.jpg) |

## Límites de esta versión

- **Es una demostración local.** Funciona completa en contenedores, pero no está publicada en internet. La carpeta [diseno-azure](diseno-azure/README.md) describe cómo se llevaría a Azure: es un diseño sin validar ni desplegar.
- En desarrollo, la API se conecta como `sa`. En los contenedores usa un usuario con permisos mínimos.
- El token se guarda en `sessionStorage`. Una cookie `HttpOnly` protegería mejor frente a XSS.
- No hay recuperación de contraseña, renovación del token, ni pantalla para administrar usuarios de recepción.
- No se registra quién consulta un historial. Un sistema real lo necesita.
- Si dos personas editan a la vez al mismo paciente, la segunda recibe un aviso. Con los datos y horarios de un médico aún gana la última.
- Un paciente puede tener dos citas a la misma hora con médicos distintos.
- La cédula se valida solo por longitud, no por su dígito verificador.
