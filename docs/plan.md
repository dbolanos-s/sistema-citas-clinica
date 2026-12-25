# Plan: Sistema de citas y gestión clínica

> Plan de la primera versión. La suite de pruebas, que aquí figura como etapa posterior, ya existe: ver [pruebas.md](pruebas.md). La interfaz se rediseñó después y el sistema se llama Cabida: ver [diseno.md](diseno.md).

## Problema y objetivo

Las clínicas pequeñas agendan en hojas de cálculo: hay citas duplicadas y cualquiera puede leer la historia clínica. Esta primera versión ofrece una agenda que impide solapamientos y un acceso a los datos según el rol. Funciona en local y solo con datos ficticios.

## Versiones elegidas (comprobadas el 22-12-2026)

| Pieza | Versión | Motivo |
|---|---|---|
| .NET SDK | 10.0.405 | Es la LTS vigente. La 11 es STS y su soporte termina el mismo día (14-11-2028), así que no aporta más plazo. |
| Angular | 22.3.2 | Última estable. Declara `node ^22.22.3 \|\| ^24.15.0 \|\| >=26.0.0`: compatible con Node 26.15. |
| SQL Server | 2022, edición Developer, en Docker | Imagen oficial. Gratuita solo para desarrollo y pruebas. |

## Alcance

**Incluye:** inicio de sesión con JWT; roles administrador, médico y recepción; pacientes; médicos y sus horarios; reservar, reprogramar y cancelar citas; historial clínico; Swagger; interfaz en Angular; seed ficticio; pocas pruebas xUnit de las reglas de citas.

**No incluye:** suite completa de pruebas (integración, Postman/Newman, Playwright) ni despliegue (imágenes propias, GitHub Actions, Azure), que son proyectos posteriores. Tampoco pagos, recordatorios por correo, recuperación de contraseña ni pantalla para administrar usuarios.

## Arquitectura

```text
Angular (4200) ──/api──► Controladores ──► Servicios ──► Repositorios ──► EF Core ──► SQL Server
                          HTTP, permisos     reglas        consultas
```

- Un solo proyecto de API con una carpeta por capa. Separarlo en varios proyectos haría que el compilador vigile las dependencias, pero añade ceremonia que este tamaño no necesita.
- Las reglas puras de citas viven en `Dominio/ReglasCita.cs`, sin base de datos ni HTTP. Por eso se prueban en milisegundos.
- La configuración entra por `IConfiguration` (user-secrets en local, variables de entorno en un despliegue). Así, el despliegue no exigirá cambiar código.

## Modelo de datos

```mermaid
erDiagram
    ROL ||--o{ USUARIO : tiene
    USUARIO ||--o| MEDICO : "puede ser"
    MEDICO ||--o{ HORARIO_ATENCION : atiende
    MEDICO ||--o{ CITA : recibe
    PACIENTE ||--o{ CITA : agenda
    USUARIO ||--o{ CITA : registra
    PACIENTE ||--o{ ENTRADA_HISTORIAL : posee
    MEDICO ||--o{ ENTRADA_HISTORIAL : escribe
    CITA |o--o| ENTRADA_HISTORIAL : origina
```

| Tabla | Datos principales | Restricciones |
|---|---|---|
| Roles | Nombre | Nombre único |
| Usuarios | Nombre, correo, hash de contraseña, activo | Correo único |
| Medicos | Usuario, especialidad, registro profesional | Un médico por usuario; registro único |
| HorariosAtencion | Día, hora de inicio, hora de fin | Fin > inicio |
| Pacientes | Cédula, nombres, apellidos, nacimiento, contacto, versión | Cédula única; la versión cambia sola en cada modificación |
| Citas | Médico, paciente, inicio, fin, motivo, estado | Fin > inicio; índice único filtrado por médico e inicio en citas no canceladas |
| EntradasHistorial | Paciente, médico, cita, diagnóstico, tratamiento, notas | Una entrada por cita; no se edita ni se borra |

Las citas se guardan en UTC. Los horarios son hora local de la clínica. La zona se configura en un solo lugar, `Clinica:ZonaHoraria` (`America/Guayaquil`). La API la usa para sus reglas y la entrega al iniciar sesión, y la interfaz muestra las horas en ella.

## Reglas de citas

1. No empiezan en el pasado.
2. Duran entre 15 y 120 minutos, en múltiplos de 15.
3. Caben completas en un bloque de atención del médico.
4. No se solapan con otra cita no cancelada del mismo médico. Que una termine a las 10:00 y otra empiece a las 10:00 sí es válido.
5. Solo se reprograma o cancela una cita `Programada` que aún no empieza.

**Solicitudes simultáneas.** Consultar y luego insertar no basta: dos solicitudes pueden consultar a la vez, ver el hueco libre e insertar ambas. Aquí, reservar y reprogramar abren una transacción y bloquean primero la fila del médico (`UPDLOCK`), como `select_for_update()` en Django. La segunda solicitud espera y, al consultar, ya ve la cita de la primera. SQL Server no tiene restricciones de exclusión como PostgreSQL; el índice único filtrado es una segunda barrera para dos citas con el mismo inicio.

**Dos personas editan el mismo paciente.** Aquí no se bloquea a nadie, porque un formulario puede quedar abierto varios minutos. Cada paciente tiene una versión (`rowversion`) que SQL Server cambia en cada modificación. Al guardar se envía la versión que se leyó. Si ya no es la actual, la API responde 409, no guarda nada y la pantalla lo explica. Sin versión responde 422.

## Permisos

| Acción | Administrador | Recepción | Médico |
|---|:-:|:-:|:-:|
| Ver pacientes | Todos | Todos | Solo los suyos |
| Crear y editar pacientes | Sí | Sí | No |
| Ver médicos y horarios | Sí | Sí | Sí |
| Crear y editar médicos y horarios | Sí | No | No |
| Ver citas | Todas | Todas | Solo las suyas |
| Reservar, reprogramar y cancelar | Sí | Sí | No |
| Leer historial clínico | Sí | **No** | Solo de sus pacientes |
| Escribir en el historial | No | No | Solo de sus pacientes |

"Sus pacientes" son los que tienen al menos una cita no cancelada con ese médico. Que el administrador lea el historial es una decisión de esta versión: el encargo no lo prohibía, pero conviene revisarla con criterio de mínimo privilegio.

## Hitos

1. Base: repositorio, contenedor de SQL Server y secretos locales.
2. Modelo, migración y seed.
3. JWT, roles y errores con ProblemDetails.
4. Pacientes, médicos, horarios, citas e historial, con pruebas xUnit.
5. Verificación con solicitudes reales: 401, 403, reglas y concurrencia.
6. Interfaz en Angular, probada en el navegador.
7. README, capturas y arranque desde cero.
