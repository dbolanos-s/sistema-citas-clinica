// DISEÑO SIN VALIDAR NI DESPLEGAR. Nunca se ejecutó en Azure. Ver README.md de esta carpeta.
// Punto de partida: crea el grupo de recursos y todo lo que cambia poco. Lo ejecuta una persona, una vez,
// con scripts/preparar-azure.ps1. La aplicación (app.bicep) la despliega GitHub Actions.
//
// Todo queda dentro de UN grupo de recursos: borrarlo elimina el proyecto entero.
targetScope = 'subscription'

@description('Región de Azure. Las cuentas de estudiante pueden admitir solo algunas.')
param ubicacion string

@description('Nombre corto del proyecto. Forma parte del nombre de cada recurso.')
@minLength(3)
@maxLength(10)
param proyecto string = 'cabida'

@description('Permite crear otra copia separada, por ejemplo "pruebas". Comparte los límites gratuitos de la suscripción.')
@maxLength(8)
param ambiente string = 'demo'

@description('Recibe los avisos de gasto.')
param correoAlertas string

@description('Dólares al mes a partir de los que se considera superado el presupuesto. Avisa, no detiene el gasto.')
param presupuesto int = 1

@description('Primer día del mes actual, en formato AAAA-MM-01. Lo exige Azure para el presupuesto.')
param inicioPresupuesto string = utcNow('yyyy-MM-01')

@description('Quién puede desplegar sin contraseña: el ambiente de GitHub, con los identificadores numéricos del dueño y del repositorio.')
param sujetoGitHub string

@secure()
@minLength(32)
param claveJwt string

@secure()
@minLength(12)
param contrasenaDemo string

resource grupo 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: 'rg-${proyecto}-${ambiente}'
  location: ubicacion
  tags: { proyecto: proyecto, ambiente: ambiente }
}

module base 'base.bicep' = {
  scope: grupo
  params: {
    ubicacion: ubicacion
    proyecto: proyecto
    ambiente: ambiente
    correoAlertas: correoAlertas
    presupuesto: presupuesto
    inicioPresupuesto: inicioPresupuesto
    sujetoGitHub: sujetoGitHub
    claveJwt: claveJwt
    contrasenaDemo: contrasenaDemo
  }
}

output grupo string = grupo.name
output clienteGitHub string = base.outputs.clienteGitHub
