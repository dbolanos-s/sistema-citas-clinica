# Sistema de citas y gestión clínica

Aplicación web para una clínica pequeña: agenda de citas sin solapamientos, pacientes, médicos con sus horarios e historial clínico con acceso según el rol.

**Backend:** ASP.NET Core 10, Entity Framework Core y SQL Server. **Frontend:** Angular 22 con TypeScript.

> Proyecto de portafolio de Doménica Bolaños. Todos los datos son ficticios. No está preparado para datos reales de pacientes.

![Agenda del día, con una columna por médico](docs/capturas/agenda.jpg)

## Qué hace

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
| `backend/tests` | Pruebas xUnit de las reglas de citas |
| `frontend/src/app` | Interfaz en Angular |
| `scripts` | Preparación del entorno y verificación de la API |

El modelo de datos y las decisiones de diseño están en [docs/plan.md](docs/plan.md). La guía de estudio, en [docs/aprendizaje.md](docs/aprendizaje.md).

## Cómo ejecutarlo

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

## Pruebas y verificación

Reglas de citas, con xUnit (detén antes la API, porque bloquea los archivos compilados):

```powershell
dotnet test backend
```

Permisos (401 y 403), reglas y concurrencia, con solicitudes reales a la API en marcha:

```powershell
node scripts/verificar-api.mjs
```

Funciones de fecha del frontend:

```powershell
npm test --prefix frontend -- --watch=false
```

La prueba de concurrencia lanza 10 rondas de 8 reservas simultáneas que se solapan. Al quitar el bloqueo de la agenda en una copia del código, la misma prueba falló en las 10 rondas (entraron 4 citas en cada una). Con el bloqueo, entra una sola.

## Capturas

| Reservar una cita | Historial clínico (médico) |
|---|---|
| ![Formulario de reserva con las horas libres](docs/capturas/reservar.jpg) | ![Historial clínico y formulario para agregar una entrada](docs/capturas/historial.jpg) |

| Swagger | En el teléfono |
|---|---|
| ![Documentación de la API en Swagger](docs/capturas/swagger.jpg) | ![Agenda en una pantalla de teléfono](docs/capturas/movil.jpg) |

## Límites de esta versión

- Solo funciona en local, por HTTP. El despliegue (Docker, GitHub Actions, Azure) y la suite completa de pruebas (integración, Postman/Newman, Playwright) son etapas posteriores.
- La API se conecta como `sa`. En un despliegue debe usar un usuario con permisos mínimos.
- El token se guarda en `sessionStorage`. Una cookie `HttpOnly` protegería mejor frente a XSS.
- No hay recuperación de contraseña, renovación del token, ni pantalla para administrar usuarios de recepción.
- No se registra quién consulta un historial. Un sistema real lo necesita.
- Un paciente puede tener dos citas a la misma hora con médicos distintos.
- La cédula se valida solo por longitud, no por su dígito verificador.
