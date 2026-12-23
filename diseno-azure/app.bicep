// DISEÑO SIN VALIDAR NI DESPLEGAR. Nunca se ejecutó en Azure. Ver README.md de esta carpeta.
// La aplicación y sus dos tareas. La despliega .github/workflows/desplegar.yml en cada cambio de main.
// No contiene claves: apunta a Key Vault, y Azure las entrega a los contenedores.
param proyecto string = 'cabida'
param ambiente string = 'demo'
param ubicacion string = resourceGroup().location

@description('Commit de las imágenes que se despliegan.')
param version string
@description('Nombre de la versión nueva: letras minúsculas, números y guiones.')
param sufijo string
@description('La versión que atiende ahora. Conserva todas las visitas hasta que la nueva esté comprobada. Vacía la primera vez.')
param revisionActiva string = ''
param registro string = 'ghcr.io/dbolanos-s/sistema-citas-clinica'

@description('La suma debe ser 0,5 vCPU y 1 GiB, una de las combinaciones admitidas.')
param recursosApi object = { cpu: json('0.4'), memory: '0.8Gi' }
param recursosWeb object = { cpu: json('0.1'), memory: '0.2Gi' }

var nombre = '${proyecto}-${ambiente}'
var unico = take(uniqueString(resourceGroup().id), 6)
var imagenApi = '${registro}/api:${version}'

resource entorno 'Microsoft.App/managedEnvironments@2026-07-01' existing = { name: 'cae-${nombre}' }
resource idApp 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = { name: 'id-${nombre}-app' }
resource idMigrador 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = { name: 'id-${nombre}-migrador' }

var servidorSql = 'sql-${nombre}-${unico}${environment().suffixes.sqlServerHostname}'
var urlClaves = 'https://kv-${uniqueString(resourceGroup().id)}${environment().suffixes.keyvaultDns}/secrets'
// Sin contraseña: la conexión usa la identidad del contenedor.
var conexion = 'Server=${servidorSql};Database=SistemaCitas;Authentication=Active Directory Managed Identity;Encrypt=True;Connect Timeout=30;User Id='

resource app 'Microsoft.App/containerApps@2026-07-01' = {
  name: 'ca-${nombre}'
  location: ubicacion
  identity: { type: 'UserAssigned', userAssignedIdentities: { '${idApp.id}': {} } }
  properties: {
    environmentId: entorno.id
    workloadProfileName: 'Consumption'
    configuration: {
      // Varias versiones a la vez: la anterior queda lista y volver a ella es mover las visitas.
      activeRevisionsMode: 'Multiple'
      maxInactiveRevisions: 5
      ingress: {
        external: true
        targetPort: 8080
        allowInsecure: false // http:// redirige a https://
        traffic: empty(revisionActiva)
          ? [{ latestRevision: true, weight: 100 }]
          : [{ revisionName: revisionActiva, weight: 100 }]
      }
      secrets: [{ name: 'jwt-clave', keyVaultUrl: '${urlClaves}/jwt-clave', identity: idApp.id }]
    }
    template: {
      revisionSuffix: sufijo
      // Se apaga sin visitas. El máximo de 1 es también un tope de gasto.
      scale: { minReplicas: 0, maxReplicas: 1 }
      // Los dos contenedores viajan juntos: se despliegan y se revierten como una sola versión.
      containers: [
        {
          name: 'web'
          image: '${registro}/web:${version}'
          resources: recursosWeb
          env: [{ name: 'API_DESTINO', value: '127.0.0.1:8081' }]
        }
        {
          name: 'api'
          image: imagenApi
          resources: recursosApi
          env: [
            { name: 'ConnectionStrings__SistemaCitas', value: '${conexion}${idApp.properties.clientId}' }
            { name: 'Jwt__Clave', secretRef: 'jwt-clave' }
            { name: 'Proxy__Saltos', value: '2' } // La entrada de Azure y Nginx.
            { name: 'Demo__Activa', value: 'true' }
          ]
          // Preguntan por /salud/viva, que no toca la base: /salud/lista la mantendría despierta y gastaría su límite.
          probes: [
            { type: 'Startup', httpGet: { path: '/salud/viva', port: 8081 }, periodSeconds: 3, failureThreshold: 10, timeoutSeconds: 3 }
            { type: 'Liveness', httpGet: { path: '/salud/viva', port: 8081 }, periodSeconds: 30, timeoutSeconds: 5 }
          ]
        }
      ]
    }
  }
}

resource migrar 'Microsoft.App/jobs@2026-07-01' = {
  name: 'job-${nombre}-migrar'
  location: ubicacion
  identity: { type: 'UserAssigned', userAssignedIdentities: { '${idMigrador.id}': {} } }
  properties: {
    environmentId: entorno.id
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual' // Lo inicia el flujo de despliegue.
      replicaTimeout: 600
      replicaRetryLimit: 0
      manualTriggerConfig: { parallelism: 1, replicaCompletionCount: 1 }
      secrets: [{ name: 'contrasena-demo', keyVaultUrl: '${urlClaves}/contrasena-demo', identity: idMigrador.id }]
    }
    template: {
      containers: [
        {
          name: 'migrar'
          image: imagenApi
          args: ['migrar']
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [
            { name: 'ConnectionStrings__SistemaCitas', value: '${conexion}${idMigrador.properties.clientId}' }
            { name: 'UsuarioApi__Nombre', value: idApp.name }
            { name: 'UsuarioApi__ClientId', value: idApp.properties.clientId }
            { name: 'Seed__ContrasenaDemo', secretRef: 'contrasena-demo' }
          ]
        }
      ]
    }
  }
}

// La demo es de solo lectura, pero la agenda se calcula desde "hoy": sin esto, en una semana estaría vacía.
resource restablecer 'Microsoft.App/jobs@2026-07-01' = {
  name: 'job-${nombre}-restablecer'
  location: ubicacion
  identity: { type: 'UserAssigned', userAssignedIdentities: { '${idApp.id}': {} } }
  properties: {
    environmentId: entorno.id
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Schedule'
      replicaTimeout: 600
      replicaRetryLimit: 1
      scheduleTriggerConfig: { cronExpression: '0 8 * * *', parallelism: 1, replicaCompletionCount: 1 } // 8:00 UTC = 3:00 en Guayaquil.
      secrets: [{ name: 'contrasena-demo', keyVaultUrl: '${urlClaves}/contrasena-demo', identity: idApp.id }]
    }
    template: {
      containers: [
        {
          name: 'restablecer'
          image: imagenApi
          args: ['restablecer']
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [
            { name: 'ConnectionStrings__SistemaCitas', value: '${conexion}${idApp.properties.clientId}' }
            { name: 'Demo__Activa', value: 'true' }
            { name: 'Seed__ContrasenaDemo', secretRef: 'contrasena-demo' }
          ]
        }
      ]
    }
  }
}

output direccion string = 'https://${app.properties.configuration.ingress.fqdn}'
