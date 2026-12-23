# Diseño para Azure (sin validar ni desplegar)

> **Aquí no hay nada en marcha.** Estos archivos nunca se validaron con las herramientas de Azure ni se ejecutaron. No existen recursos, URL pública ni costos. El proyecto se demuestra en local, sin gasto: ver [docs/despliegue.md](../docs/despliegue.md).

Muestran cómo se llevaría la aplicación a la nube. Pueden tener errores que solo aparecerían al usarlos.

| Archivo | Qué describe |
|---|---|
| `principal.bicep` y `base.bicep` | Base de datos, claves, identidades, logs y aviso de gasto |
| `app.bicep` | La aplicación, la tarea que migra la base y la que recarga los datos |
| `preparar-azure.ps1` | El script que los aplicaría una sola vez |
| `desplegar.yml` | El flujo de GitHub: pruebas → publicar → crear la versión sin visitas → migrar → comprobar → mover las visitas |
| `volver.yml` | El flujo que devolvería las visitas a la versión anterior |

Los dos flujos están fuera de `.github/workflows`, así que **GitHub no los ejecuta**. Para usarlos, además, `pruebas.yml` tendría que aceptar llamadas de otro flujo y guardar las imágenes probadas.

**Ideas principales:** GitHub entraría en Azure con OIDC, sin claves guardadas. Se publicarían las mismas imágenes que se probaron. La versión nueva se comprobaría antes de recibir visitas. Todo estaría en un solo grupo de recursos: borrarlo eliminaría el proyecto entero.

Precios en dólares, sin impuestos, consultados el 22-12-2026 en la [API pública de precios](https://learn.microsoft.com/en-us/rest/api/cost-management/retail-prices/azure-retail-prices) (región East US). Los totales son **estimaciones**, nada está medido.

## Qué se crearía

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

## Alternativas comparadas

La **A** es la que describen estos archivos.

| | A. Container Apps (la diseñada) | B. App Service gratuito | C. App Service B1 |
|---|---|---|---|
| Aplicación | Se apaga sin visitas | F1: 60 minutos de CPU al día | Siempre encendida |
| Base | Azure SQL gratuita | Azure SQL gratuita | Azure SQL gratuita |
| **Costo mensual estimado** | **0**, dentro de los límites | 0 | **12,41** (0,017 por hora) |
| Peor caso | Cerca de 34, con un visitante permanente | 0: al llegar al límite, se detiene | 12,41. Se cobra aunque esté detenida |
| Primera visita | Cerca de 1 minuto, por la base | Cerca de 1 minuto, por la base | Cerca de 1 minuto, por la base |
| Vuelta atrás | Cambiar el tráfico a la versión anterior, que sigue disponible | Volver a desplegar | Volver a desplegar |
| Duda | Regiones admitidas en cuentas de estudiante | La documentación consultada no confirma que F1 admita contenedores propios | — |

Mantener la base siempre despierta exigiría Azure SQL Basic: unos 4,90 más al mes.

## Límites gratuitos

| Servicio | Gratis al mes | Alcanza para | Al superarlo |
|---|---|---|---|
| [Container Apps](https://learn.microsoft.com/en-us/azure/container-apps/billing) | 180.000 vCPU-s y 360.000 GiB-s | Unas 100 horas encendida, con 0,5 vCPU y 1 GiB | Se cobra por segundo |
| [Azure SQL](https://learn.microsoft.com/en-us/azure/azure-sql/database/free-offer) | 100.000 vCore-s y 32 GB | Unas 55 horas despierta, con el mínimo de 0,5 vCore | **Se pausa hasta el mes siguiente**, si se elige así. No se cobra |
| [Log Analytics](https://azure.microsoft.com/en-us/pricing/details/monitor/) | 5 GB | Mucho más de lo que escribe esta demo | 2,30 por GB. Se pone un tope diario |
| Key Vault | — | 0,03 por 10.000 operaciones | Centavos |
| [Imágenes públicas en GitHub](https://docs.github.com/en/billing/concepts/product-billing/github-packages) | Gratis | Sin registro de Azure, que costaría unos 5 al mes | — |

## Riesgos de cobro

- **La opción "seguir cobrando" de Azure SQL** no se puede deshacer. Con ella, la base siempre despierta costaría cerca de 190 al mes. La plantilla fija `AutoPause`.
- **Container Apps cobra 0,10 por hora (unos 73 al mes)** por el entorno si se usa un perfil dedicado, una red privada con *private endpoint* o mantenimiento planificado. La plantilla no usa ninguno.
- **Una alerta de presupuesto avisa, no detiene.** Los topes reales son una sola réplica, la pausa de la base y el límite de crédito de la cuenta.
- **`preparar-azure.ps1` se detiene** si la suscripción no tiene activado el límite de gasto.
