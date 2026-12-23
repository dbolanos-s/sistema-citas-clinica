# Despliegue

Cómo se empaqueta la aplicación, cómo se enciende y se apaga, y cómo cambia de versión sin perder datos.

**Es una demostración local, sin gasto.** No está publicada en internet.

| Funciona en local | Es solo diseño |
|---|---|
| Web, API y base en contenedores, con un comando | Publicarla en Azure |
| Comprobaciones de salud y logs sin datos personales | Desplegar automáticamente desde GitHub |
| Volver a la versión anterior | Monitoreo y alertas en la nube |
| Modo de solo lectura para demostraciones | Ambientes separados en la nube |
| Pruebas automáticas contra los contenedores | |

El diseño está en [diseno-azure](../diseno-azure/README.md). **No se validó ni se desplegó.**

## Levantar todo con un comando

Necesita Docker en marcha y las claves de `.env`, que crea el [paso 1 del README](../README.md#cómo-ejecutarlo-para-desarrollar). Si ya tenías `.env` de antes, repite ese paso: agrega la clave nueva y conserva las demás.

```powershell
docker compose -f docker-compose.completo.yml up --build --wait
```

Abre <http://localhost:8080> e ingresa con los [usuarios de demostración](../README.md#usuarios-de-demostración).

Para comprobar que todo responde, sin modificar datos (la contraseña es la del README):

```powershell
$env:URL='http://localhost:8080'; $env:CONTRASENA_DEMO='Demo.Clinica2027'; node scripts/verificar-despliegue.mjs
```

No choca con el entorno de desarrollo: usa otra base, otro nombre y otro puerto.

## Apagar todo

Apaga la aplicación y **conserva los datos** para la próxima vez:

```powershell
docker compose -f docker-compose.completo.yml down
```

Si además usaste el entorno de desarrollo, detén su base, que también conserva sus datos:

```powershell
docker compose stop
```

Para liberar la memoria, cierra Docker Desktop. Afecta a los contenedores de todos tus proyectos:

```powershell
docker desktop stop
```

Solo si quieres empezar de cero, agrega `-v` al primer comando: **borra la base de esta demostración** y no se puede deshacer.

## Arquitectura

```text
                     ┌─ web ──────────────┐      ┌─ api ─────────────┐      ┌─ db ──────────┐
Navegador ──8080──►  │ Nginx              │ ───► │ ASP.NET Core      │ ───► │ SQL Server    │
                     │ Angular compilado  │ /api │ sin consola       │      │ sin puerto    │
                     └────────────────────┘      └───────────────────┘      └──────▲────────┘
                                                  migrador: prepara la base y termina ┘
```

| Imagen | Contiene | Usuario | Tamaño comprimido |
|---|---|---|--:|
| `citas-web` | Nginx y los archivos de Angular | 101 | 23 MB |
| `citas-api` | .NET y la API, sobre Ubuntu *chiseled* (sin consola ni gestor de paquetes) | 1654 | 99 MB |

- **Código precompilado (ReadyToRun).** Con 0,2 vCPU, el primer ingreso bajó de 30 a 17 segundos. Con 0,4 vCPU, la API está viva en 4 s y ese primer ingreso tarda 8 s. Medido en local limitando el contenedor.
- **Varias etapas.** El SDK y Node compilan en una etapa que se descarta. El código fuente no llega a la imagen final.
- **`.dockerignore` es una lista de permitidos.** Excluye todo y admite solo lo necesario, así que un archivo nuevo con claves no entra por descuido.
- **Solo la web es visible.** Nginx reenvía `/api` y `/salud`. La API y la base no publican puertos.
- **Swagger no se publica** fuera de desarrollo.

## Configuración por ambiente

La misma imagen sirve para todos los ambientes. Lo que cambia entra por variables de entorno.

| Variable | Para qué | ¿Secreta? |
|---|---|:-:|
| `ConnectionStrings__SistemaCitas` | Conexión a la base | Sí |
| `Jwt__Clave` | Firma de las sesiones (32 caracteres o más) | Sí |
| `Seed__ContrasenaDemo` | Carga los datos ficticios con esa contraseña. Vacía: no carga nada | Sí |
| `UsuarioApi__Nombre` y `UsuarioApi__Contrasena` | Usuario limitado que crea `migrar`. `UsuarioApi__ClientId` es solo para el diseño de Azure | La contraseña |
| `Proxy__Saltos` | Cuántos servidores hay delante: 0 en desarrollo, 1 con Nginx | No |
| `Demo__Activa` | Deja la aplicación en solo lectura (ver abajo) | No |
| `Seguridad__IntentosLoginPorMinuto` | Límite por visitante. 10 si no se indica | No |
| `API_DESTINO` (web) | Dónde está la API | No |

Ninguna clave está en el código ni en las imágenes. La API se niega a arrancar si falta una obligatoria.

## Salud

| Ruta | Pregunta | Si falla |
|---|---|---|
| `/salud/viva` | ¿El proceso responde? No consulta la base | Conviene reiniciar el contenedor |
| `/salud/lista` | ¿La base responde y tiene las migraciones que esta versión necesita? | Reiniciar no ayuda: hay que mirar la base |

Las dos muestran la versión en marcha, que es el commit de la imagen. El motivo de un fallo solo va al log.

## Logs

La API y Nginx escriben una línea JSON por evento en la salida del contenedor.

```powershell
docker compose -f docker-compose.completo.yml logs -f api web
```

**Qué no contienen:** contraseñas, tokens, correos, cuerpos de las solicitudes ni parámetros de búsqueda (`?buscar=` lleva nombres y cédulas). Se cerraron dos fugas:

- Al repetir una cédula, SQL Server la incluye en su error y EF Core lo registraba completo.
- Los errores de Nginx copian la dirección con sus parámetros. Solo se registran los críticos; los demás se ven como estado 502 o 504.

Una prueba de integración y dos comprobaciones de los contenedores fallan si estos datos reaparecen.

## Base de datos

La API **no migra al arrancar**. Lo hace la misma imagen con otro comando, que termina al acabar:

| Comando | Qué hace |
|---|---|
| `migrar` | Aplica las migraciones pendientes, crea el usuario limitado y carga los datos ficticios si la base está vacía |
| `migrar NOMBRE` | Lleva la base a esa migración. Si es anterior, deshace las posteriores |
| `restablecer` | Borra todo y recarga los datos ficticios. Se niega si `Demo__Activa` no es `true` |

- **Permisos separados.** Solo `migrar` puede cambiar tablas. La API usa un usuario que lee y escribe datos, nada más.
- **Si la migración falla, la versión nueva no arranca.** El comando termina con código 1.
- **`migrar 0` está bloqueado**, porque borraría todas las tablas.

### ¿Se puede volver atrás?

Sí, pero no siempre hace falta tocar la base, y hacerlo puede perder datos.

**Regla: una migración nunca rompe la versión anterior.** Primero se agrega (una columna que admite vacío), se despliega, y lo viejo se borra en un despliegue posterior. Así basta con volver a la imagen anterior.

| Caso | Qué hacer |
|---|---|
| La versión nueva falla | Volver a la imagen anterior. La base se queda como está |
| También hay que revertir la base | Ejecutar `migrar NOMBRE_ANTERIOR` **con la imagen nueva**, que es la que sabe deshacer su cambio, y luego volver a la imagen anterior. Se pierde lo guardado en las columnas nuevas |

Para probarlo, crea dos versiones con nombre propio. Abre una terminal nueva: las variables duran hasta que la cierres.

```powershell
$env:VERSION='v1'; $env:IMAGEN_API='citas-api:v1'; $env:IMAGEN_WEB='citas-web:v1'; docker compose -f docker-compose.completo.yml up --build --wait
```

```powershell
$env:VERSION='v2'; $env:IMAGEN_API='citas-api:v2'; $env:IMAGEN_WEB='citas-web:v2'; docker compose -f docker-compose.completo.yml up --build --wait
```

Vuelve a la primera, sin compilar nada:

```powershell
$env:VERSION='v1'; $env:IMAGEN_API='citas-api:v1'; $env:IMAGEN_WEB='citas-web:v1'; docker compose -f docker-compose.completo.yml up --no-build --wait
```

<http://localhost:8080/salud/viva> muestra qué versión atiende.

**Ensayado en local el 22-12-2026** con una versión 2 desechable que agregaba una columna:

| Paso | Resultado | Tiempo |
|---|---|--:|
| Pasar de v1 a v2, con migración | v2 en marcha, ingreso correcto | 26 s |
| Volver a v1 con la base de v2 | v1 en marcha, ingreso correcto | 18 s |
| Revertir también la base | v1 en marcha, ingreso correcto | No medido |

En Compose hay unos segundos de corte, porque un contenedor sustituye al otro.

**Repetido el 23-12-2026** con los comandos de arriba, sin cambios en la base: pasar a v2 tardó 23 s y volver a v1, 22 s. Apagar y encender conservando los datos tarda unos 28 s.

> **Fallo encontrado en ese ensayo.** Al encender con datos guardados, SQL Server respondía `SELECT 1` antes de terminar de abrir `SistemaCitas`. Una vez, el migrador falló en ese momento y la aplicación no arrancó. Ahora la comprobación de salud espera a que todas las bases acepten conexiones.

## Modo de solo lectura

Sirve para enseñar la aplicación sin que nadie cambie los datos. Se activa al levantarla:

```powershell
$env:DEMO_ACTIVA='true'; docker compose -f docker-compose.completo.yml up --build --wait
```

- **La API rechaza toda escritura**, salvo el ingreso. Vale para todas las rutas, también las que se agreguen después: una prueba las recorre. Los botones siguen a la vista y, al guardar, un mensaje lo explica.
- **Los datos se recargan a mano.** Las citas se calculan desde la fecha en que se cargaron, así que la agenda se queda atrás con los días. En la misma terminal:

  ```powershell
  docker compose -f docker-compose.completo.yml run --rm restablecer
  ```

  Borra los datos de esta demostración y carga los ficticios de nuevo. Se niega si el modo no está activo.
- **Aviso visible** en todas las páginas, con cualquier modo: datos ficticios, no ingresar datos reales.
- **Límite de intentos de ingreso por visitante**, que no se esquiva inventando una dirección IP.
