<#
  DISEÑO SIN VALIDAR NI EJECUTAR. Con -Aplicar crearía recursos que pueden costar dinero.

  Prepara Azure una sola vez: grupo de recursos, base, claves, identidades, logs y aviso de gasto.
  Sin -Aplicar solo MUESTRA lo que crearía. Antes ejecuta "az login" (la contraseña la escribes tú, en el navegador).

  Ver:      .\diseno-azure\preparar-azure.ps1 -Region eastus2 -Correo tu@correo
  Crear:    .\diseno-azure\preparar-azure.ps1 -Region eastus2 -Correo tu@correo -Aplicar
#>
param(
    [Parameter(Mandatory)][string]$Region,
    [Parameter(Mandatory)][string]$Correo,
    [string]$Repositorio = 'dbolanos-s/sistema-citas-clinica',
    [switch]$Aplicar
)
$ErrorActionPreference = 'Stop'

function New-Clave([int]$Bytes) {
    $datos = New-Object byte[] $Bytes
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($datos); $rng.Dispose()
    return ([Convert]::ToBase64String($datos) -replace '[^A-Za-z0-9]', '')
}

$cuenta = az account show -o json | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'Primero inicia sesión con: az login' }
Write-Host "Suscripción: $($cuenta.name)"
$limite = az rest --method get --url "https://management.azure.com/subscriptions/$($cuenta.id)?api-version=2022-12-01" --query subscriptionPolicies.spendingLimit -o tsv
Write-Host "Límite de gasto: $limite"
if ($limite -ne 'On') { throw 'Esta suscripción no tiene activado el límite de gasto: podría cobrarte. No se continúa.' }

# Los repositorios creados desde julio de 2026 se identifican ante Azure con números que no cambian ni se reutilizan.
$repo = Invoke-RestMethod "https://api.github.com/repos/$Repositorio"
$dueno, $nombre = $Repositorio -split '/'
$sujeto = "repo:$dueno@$($repo.owner.id)/$nombre@$($repo.id):environment:demo"
$contrasenaDemo = 'Cabida-' + (New-Clave 8)

# Los secretos van en un archivo temporal, no en la línea de comandos, que otros programas pueden leer.
$archivo = Join-Path ([IO.Path]::GetTempPath()) "azure-$([guid]::NewGuid()).json"
$valores = @{ ubicacion = $Region; correoAlertas = $Correo; sujetoGitHub = $sujeto; claveJwt = (New-Clave 64); contrasenaDemo = $contrasenaDemo }
$parametros = @{}
foreach ($k in $valores.Keys) { $parametros[$k] = @{ value = $valores[$k] } }
$json = @{ '$schema' = 'https://schema.management.azure.com/schemas/2019-04-01/deploymentParameters.json#'; contentVersion = '1.0.0.0'; parameters = $parametros } | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText($archivo, $json)
try {
    $comunes = @('-n', 'cabida-base', '-l', $Region, '-f', (Join-Path $PSScriptRoot 'principal.bicep'), '-p', "@$archivo")
    if (-not $Aplicar) {
        az deployment sub what-if @comunes
        if ($LASTEXITCODE -ne 0) { throw 'Azure rechazó la plantilla.' }
        Write-Host "`nNo se creó nada. Para crearlo, repite con -Aplicar."
        return
    }
    foreach ($p in 'Microsoft.App', 'Microsoft.OperationalInsights', 'Microsoft.Sql', 'Microsoft.KeyVault', 'Microsoft.ManagedIdentity', 'Microsoft.Consumption') {
        Write-Host "Activando $p…"
        az provider register -n $p --wait
        if ($LASTEXITCODE -ne 0) { throw "No se pudo activar $p." }
    }
    $salida = az deployment sub create @comunes --query properties.outputs -o json | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0) { throw 'Falló la creación. Revisa el mensaje de arriba.' }
    Write-Host "`nListo. En GitHub, crea el ambiente 'demo' con estas VARIABLES (ninguna es secreta):"
    Write-Host "  AZURE_CLIENT_ID       = $($salida.clienteGitHub.value)"
    Write-Host "  AZURE_TENANT_ID       = $($cuenta.tenantId)"
    Write-Host "  AZURE_SUBSCRIPTION_ID = $($cuenta.id)"
    Write-Host "  AZURE_GRUPO           = $($salida.grupo.value)"
    Write-Host "  CONTRASENA_DEMO       = $contrasenaDemo   (será pública)"
    Write-Host "Y en el repositorio, la variable DESPLIEGUE_ACTIVO = true."
}
finally { Remove-Item $archivo -Force -ErrorAction SilentlyContinue }
