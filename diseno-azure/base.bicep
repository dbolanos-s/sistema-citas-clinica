// DISEÑO SIN VALIDAR NI DESPLEGAR. Nunca se ejecutó en Azure. Ver README.md de esta carpeta.
// Base, claves, identidades, logs y presupuesto. Ver principal.bicep.
param ubicacion string
param proyecto string
param ambiente string
param correoAlertas string
param presupuesto int
param inicioPresupuesto string
param sujetoGitHub string
@secure()
param claveJwt string
@secure()
param contrasenaDemo string

var nombre = '${proyecto}-${ambiente}'
// Algunos nombres son únicos en todo Azure. Este sufijo es siempre el mismo para el mismo grupo.
var unico = take(uniqueString(resourceGroup().id), 6)

// ---------- Identidades: nadie usa contraseña ----------

@description('La API: lee y escribe datos.')
resource idApp 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-${nombre}-app'
  location: ubicacion
}

@description('El comando "migrar": administra la base.')
resource idMigrador 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-${nombre}-migrador'
  location: ubicacion
}

@description('GitHub Actions: despliega la aplicación, y nada más.')
resource idGitHub 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-${nombre}-github'
  location: ubicacion
}

// OIDC: Azure acepta un pase firmado por GitHub, que dura minutos, solo si viene de este repositorio y ambiente.
resource confianzaGitHub 'Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials@2024-11-30' = {
  parent: idGitHub
  name: 'github-${ambiente}'
  properties: {
    issuer: 'https://token.actions.githubusercontent.com'
    subject: sujetoGitHub
    audiences: ['api://AzureADTokenExchange']
  }
}

// ---------- Logs ----------

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: 'log-${nombre}'
  location: ubicacion
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    // Tope duro: 0,1 GB al día son unos 3 GB al mes, por debajo de los 5 gratuitos. Al llegar, deja de guardar.
    workspaceCapping: { dailyQuotaGb: json('0.1') }
  }
}

resource entorno 'Microsoft.App/managedEnvironments@2026-07-01' = {
  name: 'cae-${nombre}'
  location: ubicacion
  properties: {
    // Solo el perfil Consumption, sin red privada: los demás cobran 0,10 dólares por hora aunque no se usen.
    workloadProfiles: [{ name: 'Consumption', workloadProfileType: 'Consumption' }]
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
  }
}

// ---------- Base de datos ----------

resource servidorSql 'Microsoft.Sql/servers@2025-01-01' = {
  name: 'sql-${nombre}-${unico}'
  location: ubicacion
  properties: {
    minimalTlsVersion: '1.2'
    administrators: {
      administratorType: 'ActiveDirectory'
      azureADOnlyAuthentication: true // No existe ninguna contraseña de SQL que robar.
      principalType: 'Application'
      login: idMigrador.name
      sid: idMigrador.properties.principalId
      tenantId: tenant().tenantId
    }
  }
}

resource baseDeDatos 'Microsoft.Sql/servers/databases@2025-01-01' = {
  parent: servidorSql
  name: 'SistemaCitas'
  location: ubicacion
  sku: { name: 'GP_S_Gen5', tier: 'GeneralPurpose', family: 'Gen5', capacity: 1 }
  properties: {
    useFreeLimit: true
    // NO cambiar a BillOverUsage: empezaría a cobrar y Azure no permite deshacerlo.
    freeLimitExhaustionBehavior: 'AutoPause'
    maxSizeBytes: 34359738368
    minCapacity: json('0.5')
    autoPauseDelay: 15
    requestedBackupStorageRedundancy: 'Local'
  }
}

// 0.0.0.0 significa "servicios de Azure", no "todo internet". Aun así hace falta una de las identidades de arriba.
// Cerrarlo del todo exige una red privada, que tiene costo fijo.
resource soloAzure 'Microsoft.Sql/servers/firewallRules@2025-01-01' = {
  parent: servidorSql
  name: 'ServiciosDeAzure'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

// ---------- Claves ----------

resource almacen 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: 'kv-${uniqueString(resourceGroup().id)}' // Máximo 24 caracteres.
  location: ubicacion
  properties: {
    tenantId: tenant().tenantId
    sku: { family: 'A', name: 'standard' }
    enableRbacAuthorization: true
    softDeleteRetentionInDays: 7
  }

  resource jwt 'secrets' = {
    name: 'jwt-clave'
    properties: { value: claveJwt }
  }
  resource demo 'secrets' = {
    name: 'contrasena-demo'
    properties: { value: contrasenaDemo }
  }
}

// ---------- Permisos: cada identidad, solo lo que necesita ----------

var rol = {
  leerSecretos: '4633458b-17de-408a-b874-0445c86b69e6' // Key Vault Secrets User
  desplegarApp: '358470bc-b998-42bd-ab17-a7e34c199c0f' // Container Apps Contributor
  desplegarTareas: '4e3d2b60-56ae-4dc6-a233-09c8e5a82e68' // Container Apps Jobs Contributor
  asignarIdentidad: 'f1a07417-d97a-45cb-824c-7a7467783830' // Managed Identity Operator
}

// La API solo lee la clave JWT; quien carga los datos, solo la contraseña de demostración. GitHub no lee ninguna.
resource appLeeJwt 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: almacen::jwt
  name: guid(almacen::jwt.id, idApp.id, rol.leerSecretos)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', rol.leerSecretos)
    principalId: idApp.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource leenDemo 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for i in range(0, 2): {
    scope: almacen::demo
    name: guid(almacen::demo.id, i == 0 ? idApp.id : idMigrador.id, rol.leerSecretos)
    properties: {
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', rol.leerSecretos)
      principalId: i == 0 ? idApp.properties.principalId : idMigrador.properties.principalId
      principalType: 'ServicePrincipal'
    }
  }
]

resource gitHubDespliega 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for r in [rol.desplegarApp, rol.desplegarTareas, rol.asignarIdentidad]: {
    name: guid(resourceGroup().id, idGitHub.id, r)
    properties: {
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', r)
      principalId: idGitHub.properties.principalId
      principalType: 'ServicePrincipal'
    }
  }
]

// ---------- Aviso de gasto ----------

resource avisoDeGasto 'Microsoft.Consumption/budgets@2026-06-01' = {
  name: 'presupuesto-${nombre}'
  properties: {
    category: 'Cost'
    amount: presupuesto
    timeGrain: 'Monthly'
    timePeriod: { startDate: inicioPresupuesto }
    notifications: {
      primerCentavo: {
        enabled: true
        operator: 'GreaterThanOrEqualTo'
        threshold: 1 // 1 %: con un presupuesto de 1 dólar, un centavo.
        thresholdType: 'Actual'
        contactEmails: [correoAlertas]
      }
      superado: {
        enabled: true
        operator: 'GreaterThanOrEqualTo'
        threshold: 100
        thresholdType: 'Actual'
        contactEmails: [correoAlertas]
      }
    }
  }
}

output clienteGitHub string = idGitHub.properties.clientId
