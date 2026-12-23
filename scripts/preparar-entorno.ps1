<#
  Prepara los secretos locales. No modifica nada fuera de tu equipo.
    1. Crea .env con claves aleatorias (si ya existe, lo respeta y solo agrega las que falten).
    2. Copia los valores que necesita la API a "dotnet user-secrets".

  Uso:  .\scripts\preparar-entorno.ps1 -AceptoEulaSqlServer
#>
param([switch]$AceptoEulaSqlServer)

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$rutaEnv = Join-Path $raiz '.env'
$proyecto = Join-Path $raiz 'backend/src/SistemaCitas.Api'

function New-ClaveAleatoria([int]$Bytes) {
    $datos = New-Object byte[] $Bytes
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($datos)
    $rng.Dispose()
    # Solo letras y números: evita problemas de escape en .env y en la cadena de conexión.
    return ([Convert]::ToBase64String($datos) -replace '[^A-Za-z0-9]', '')
}

if (-not (Test-Path $rutaEnv)) {
    if (-not $AceptoEulaSqlServer) {
        throw 'Lee la licencia (https://go.microsoft.com/fwlink/?linkid=857698) y repite con -AceptoEulaSqlServer si la aceptas.'
    }
    $texto = [IO.File]::ReadAllText((Join-Path $raiz '.env.example'))
    $texto = $texto -replace '(?m)^ACCEPT_EULA=.*$', 'ACCEPT_EULA=Y'
    $texto = $texto -replace '(?m)^MSSQL_SA_PASSWORD=.*$', ('MSSQL_SA_PASSWORD=Aa1' + (New-ClaveAleatoria 24))
    $texto = $texto -replace '(?m)^SQL_API_PASSWORD=.*$', ('SQL_API_PASSWORD=Aa1' + (New-ClaveAleatoria 24))
    $texto = $texto -replace '(?m)^JWT_CLAVE=.*$', ('JWT_CLAVE=' + (New-ClaveAleatoria 64))
    [IO.File]::WriteAllText($rutaEnv, $texto)
    Write-Host 'Creado .env con claves aleatorias.'
} else {
    Write-Host '.env ya existe; se usan sus valores.'
    if ([IO.File]::ReadAllText($rutaEnv) -notmatch '(?m)^SQL_API_PASSWORD=') {
        [IO.File]::AppendAllText($rutaEnv, "`nSQL_API_PASSWORD=Aa1" + (New-ClaveAleatoria 24) + "`n")
        Write-Host 'Agregada SQL_API_PASSWORD, que usa docker-compose.completo.yml.'
    }
}

$valores = @{}
foreach ($linea in [IO.File]::ReadAllLines($rutaEnv)) {
    if ($linea -match '^\s*([A-Z_]+)=(.*)$') { $valores[$Matches[1]] = $Matches[2].Trim() }
}

$conexion = 'Server=127.0.0.1,1433;Database=SistemaCitas;User Id=sa;Password=' + $valores['MSSQL_SA_PASSWORD'] + ';TrustServerCertificate=True'
$secretos = @{
    'ConnectionStrings:SistemaCitas' = $conexion
    'Jwt:Clave'                      = $valores['JWT_CLAVE']
    'Seed:ContrasenaDemo'            = $valores['SEED_CONTRASENA_DEMO']
}
foreach ($clave in $secretos.Keys) {
    dotnet user-secrets set $clave $secretos[$clave] --project $proyecto | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No se pudo guardar $clave en user-secrets." }
}
Write-Host 'Secretos de la API guardados con dotnet user-secrets.'
