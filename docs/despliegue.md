# Despliegue

Cómo se empaqueta la aplicación, cómo cambia de versión sin perder datos y qué costaría tenerla en Azure.

> **Estado al 22-12-2026.** La aplicación completa funciona en contenedores en local, con las pruebas ejecutadas contra ellos. La infraestructura de Azure y el flujo de despliegue están **escritos, pero todavía no se han validado ni ejecutado en Azure**. No hay recursos creados ni URL pública.

## Levantar todo con un comando

Necesita Docker en marcha y las claves de `.env`, que crea el [paso 1 del README](../README.md#cómo-ejecutarlo-para-desarrollar). Si ya tenías `.env` de antes, repite ese paso: agrega la clave nueva y conserva las demás.

```powershell
docker compose -f docker-compose.completo.yml up --build --wait
```

Abre <http://localhost:8080> e ingresa con los [usuarios de demostración](../README.md#usuarios-de-demostración). Para detenerla y **borrar sus datos**:

```powershell
docker compose -f docker-compose.completo.yml down -v
```

No choca con el entorno de desarrollo: usa otra base, otro nombre y otro puerto.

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
| `UsuarioApi__Nombre` y `UsuarioApi__Contrasena` | Usuario limitado que crea `migrar`. En Azure, `UsuarioApi__ClientId` sustituye a la contraseña | La contraseña |
| `Proxy__Saltos` | Cuántos servidores hay delante: 0 en desarrollo, 1 con Nginx, 2 en Azure | No |
| `Demo__Activa` | Protege una demo pública (ver abajo) | No |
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

**Ensayado en local el 22-12-2026** con una versión 2 desechable que agregaba una columna:

| Paso | Resultado | Tiempo |
|---|---|--:|
| Pasar de v1 a v2, con migración | v2 en marcha, ingreso correcto | 26 s |
| Volver a v1 con la base de v2 | v1 en marcha, ingreso correcto | 18 s |
| Revertir también la base | v1 en marcha, ingreso correcto | No medido |

En Compose hay unos segundos de corte, porque un contenedor sustituye al otro.

## Demo pública

En una demo la contraseña es conocida, así que se supone que cualquiera entra. Lo que ya está hecho:

- **Aviso visible** en todas las páginas: datos ficticios, no ingresar datos reales.
- **Solo mirar.** Con `Demo__Activa=true`, la API rechaza toda escritura, salvo el ingreso. Vale para todas las rutas, también las que se agreguen después: una prueba las recorre. Los botones siguen a la vista y, al guardar, un mensaje lo explica.
- **`restablecer` cada noche.** Nadie puede cambiar los datos, pero las citas se calculan desde la fecha actual: sin esto, la agenda quedaría vacía en una semana.
- **Contraseña propia**, distinta a la de este repositorio.
- **Límite de intentos por visitante**, que no se esquiva inventando una dirección IP.

## Azure

Precios en dólares, sin impuestos, consultados el 22-12-2026 en la [API pública de precios](https://learn.microsoft.com/en-us/rest/api/cost-management/retail-prices/azure-retail-prices) (región East US). Los totales son **estimaciones**: no hay nada desplegado ni medido.

### Alternativas comparadas

Se eligió la **A**, con la condición de no gastar nada.

| | A. Container Apps (elegida) | B. App Service gratuito | C. App Service B1 |
|---|---|---|---|
| Aplicación | Se apaga sin visitas | F1: 60 minutos de CPU al día | Siempre encendida |
| Base | Azure SQL gratuita | Azure SQL gratuita | Azure SQL gratuita |
| **Costo mensual estimado** | **0**, dentro de los límites | 0 | **12,41** (0,017 por hora) |
| Peor caso | Cerca de 34, con un visitante permanente | 0: al llegar al límite, se detiene | 12,41. Se cobra aunque esté detenida |
| Primera visita | Cerca de 1 minuto, por la base | Cerca de 1 minuto, por la base | Cerca de 1 minuto, por la base |
| Vuelta atrás | Cambiar el tráfico a la versión anterior, que sigue disponible | Volver a desplegar | Volver a desplegar |
| Duda | Regiones admitidas en cuentas de estudiante | La documentación consultada no confirma que F1 admita contenedores propios | — |

Mantener la base siempre despierta exigiría Azure SQL Basic: unos 4,90 más al mes.

### Límites gratuitos

| Servicio | Gratis al mes | Alcanza para | Al superarlo |
|---|---|---|---|
| [Container Apps](https://learn.microsoft.com/en-us/azure/container-apps/billing) | 180.000 vCPU-s y 360.000 GiB-s | Unas 100 horas encendida, con 0,5 vCPU y 1 GiB | Se cobra por segundo |
| [Azure SQL](https://learn.microsoft.com/en-us/azure/azure-sql/database/free-offer) | 100.000 vCore-s y 32 GB | Unas 55 horas despierta, con el mínimo de 0,5 vCore | **Se pausa hasta el mes siguiente**, si se elige así. No se cobra |
| [Log Analytics](https://azure.microsoft.com/en-us/pricing/details/monitor/) | 5 GB | Mucho más de lo que escribe esta demo | 2,30 por GB. Se pone un tope diario |
| Key Vault | — | 0,03 por 10.000 operaciones | Centavos |
| [Imágenes públicas en GitHub](https://docs.github.com/en/billing/concepts/product-billing/github-packages) | Gratis | Sin registro de Azure, que costaría unos 5 al mes | — |

### Cuenta

[Azure for Students](https://learn.microsoft.com/en-us/azure/education-hub/about-azure-for-students) da 100 de crédito por un año, **sin tarjeta**, y se renueva mientras seas estudiante. Pide ser mayor de edad y verificar el correo institucional. Si el crédito se agota, la suscripción se desactiva en lugar de cobrar.

### Riesgos de cobro

- **La opción "seguir cobrando" de Azure SQL** no se puede deshacer. Con ella, la base siempre despierta costaría cerca de 190 al mes. La plantilla fija `AutoPause`.
- **Container Apps cobra 0,10 por hora (unos 73 al mes)** por el entorno si se usa un perfil dedicado, una red privada con *private endpoint* o mantenimiento planificado. La plantilla no usa ninguno.
- **Una alerta de presupuesto avisa, no detiene.** Los topes reales son una sola réplica, la pausa de la base y el límite de crédito de la cuenta.
- **`preparar-azure.ps1` se detiene** si la suscripción no tiene activado el límite de gasto.

### Qué se crea

```text
Navegador ──https──► Container App (0 o 1 copia)          ┌─► Azure SQL gratuita
                     ┌ Nginx + Angular ─► API ┐ ──────────┤     (se pausa a los 15 min)
                     └─ una sola versión ─────┘           └─► Key Vault (clave JWT)
                     tarea "migrar"       ← la inicia cada despliegue
                     tarea "restablecer"  ← cada noche, a las 3:00
                                 └─ logs ─► Log Analytics
```

| Recurso | Para qué | Costo esperado |
|---|---|--:|
| Grupo de recursos | Contiene todo. Borrarlo borra el proyecto | 0 |
| Entorno, aplicación y 2 tareas de Container Apps | Web, API, migraciones y restablecimiento | 0 dentro del límite |
| Servidor y base de Azure SQL | Datos | 0: se pausa al llegar al límite |
| Key Vault con 2 secretos | Clave JWT y contraseña de demostración | Menos de 0,01 |
| Log Analytics, con tope de 0,1 GB al día | Logs | 0 dentro del límite |
| 3 identidades y sus permisos | API, migrador y GitHub, sin contraseñas | 0 |
| Presupuesto de 1 dólar | Correo desde el primer centavo | 0 |

El restablecimiento diario despierta la base unos 15 minutos: gasta cerca del 15 % de su límite mensual (estimado).

### Ambientes

| Ambiente | Dónde | Datos |
|---|---|---|
| Desarrollo | Tu equipo, con `docker-compose.yml` | Ficticios |
| Ensayo | Contenedores completos, en tu equipo y en GitHub Actions | Ficticios y desechables |
| Demo | Azure | Ficticios, de solo lectura |

No hay un segundo ambiente en la nube porque compartiría los límites gratuitos. En su lugar, cada versión nueva se comprueba en Azure, en una dirección propia y **sin visitas**, antes de sustituir a la anterior. Comparten la base, y por eso las migraciones deben ser compatibles con la versión anterior. Si algún día hace falta otro ambiente, `principal.bicep` lo admite con `ambiente=pruebas`; el flujo de GitHub habría que adaptarlo.

### Cómo desplegar

**La primera vez:**

1. Inicia sesión. La contraseña la escribes en el navegador:

   ```powershell
   az login
   ```

2. Mira qué se crearía, sin crear nada:

   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/preparar-azure.ps1 -Region eastus2 -Correo TU_CORREO
   ```

3. Repite el comando con `-Aplicar`. Al final muestra las variables que hay que copiar al ambiente `demo` de GitHub.
4. En GitHub, limita el ambiente `demo` a la rama `main` y crea la variable del repositorio `DESPLIEGUE_ACTIVO` con el valor `true`.
5. El primer despliegue publicará las imágenes y fallará al descargarlas, porque GitHub las crea privadas. Haz públicos los paquetes `api` y `web` y vuelve a ejecutar los trabajos fallidos.

**Después**, cada cambio que llega a `main` se despliega solo:

```text
pruebas ─► autorizar ─► publicar imágenes ─► crear la versión sin visitas ─► migrar ─► comprobar ─► mover las visitas
```

Si un paso falla, los siguientes no se ejecutan y la versión anterior sigue atendiendo. Se publican **las mismas imágenes que se probaron**, etiquetadas con el commit. GitHub entra en Azure con OIDC: un pase que dura minutos, sin claves guardadas.

### Cómo volver atrás en Azure

En GitHub, pestaña **Actions** → **Volver a una versión anterior** → *Run workflow*. Mueve las visitas a la versión previa, que sigue disponible, y comprueba la salud y el ingreso. No toca la base.

### Ver los logs

En el portal de Azure, abre `log-cabida-demo` → **Logs**. Solicitudes con error de las últimas 24 horas:

```kusto
ContainerAppConsoleLogs_CL
| where TimeGenerated > ago(1d) and ContainerName_s == "api"
| extend d = parse_json(Log_s)
| where toint(d.State.Estado) >= 500
| project TimeGenerated, RevisionName_s, metodo = d.State.Metodo, ruta = d.State.Ruta, ms = d.State.Milisegundos
```

No hay un vigilante externo que visite la página cada pocos minutos: mantendría la base despierta y agotaría su límite.

### Cómo borrar todos los recursos

Borra la aplicación, la base **con todos sus datos**, las claves y los logs. No se puede deshacer.

```powershell
az group delete --name rg-cabida-demo
```

Comprueba que no quede nada:

```powershell
az resource list --resource-group rg-cabida-demo --output table
```

Debe responder que el grupo no existe. Azure conserva 7 días una copia recuperable del Key Vault, sin costo fijo. En GitHub, borra la variable `DESPLIEGUE_ACTIVO` y, si quieres, los paquetes `api` y `web`.
