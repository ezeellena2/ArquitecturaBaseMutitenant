<#
.SYNOPSIS
  Copia a la Api del multitenant los secretos que ya están cargados en los user-secrets de ArquitecturaBase.
  Los valores nunca se muestran: se leen y se escriben en el mismo paso.

.EXAMPLE
  ./scripts/secretos/importar-desde-arquitecturabase.ps1
#>
param(
    [string]$Origen  = (Join-Path $PSScriptRoot '..\..\..\ArquitecturaBase\src\ArquitecturaBase.Api'),
    [string]$Destino = (Join-Path $PSScriptRoot '..\..\src\ArquitecturaBaseMultitenant.Api')
)

$ErrorActionPreference = 'Stop'

# Las mismas claves que ArquitecturaBase (docs/operations/configuracion.md).
# La Base conserva HashKey en appsettings.Development.json; aquí sólo se escribe en user-secrets.
# Authentication:PlatformRecovery:HashKey es propia del multitenant y no existe en ArquitecturaBase.
$claves = @(
    'Authentication:Google:ClientSecret',
    'Authentication:LoginCode:HashKey',
    'Email:Smtp:Password',
    'WhatsApp:AccessToken',
    'WhatsApp:AppSecret',
    'WhatsApp:VerifyToken'
)

if (-not (Test-Path $Origen))  { throw "No encuentro el proyecto de origen: $Origen" }
if (-not (Test-Path $Destino)) { throw "No encuentro la Api del multitenant: $Destino (nace en la Etapa 0)" }

# $ErrorActionPreference no frena un comando nativo que falla: cada llamada a dotnet user-secrets mira $LASTEXITCODE.
$lineas = dotnet user-secrets list --project $Origen
if ($LASTEXITCODE -ne 0) { throw "No se pudieron leer los user-secrets del origen: $Origen" }
$copiadas = 0
foreach ($clave in $claves) {
    $linea = $lineas | Where-Object { $_.StartsWith("$clave = ") } | Select-Object -First 1
    if ($linea) {
        $valor = $linea.Substring($clave.Length + 3)
    }
    elseif ($clave -eq 'Authentication:LoginCode:HashKey') {
        $configuracionBase = Get-Content -LiteralPath (Join-Path $Origen 'appsettings.Development.json') -Raw | ConvertFrom-Json
        $valor = $configuracionBase.Authentication.LoginCode.HashKey
        Remove-Variable configuracionBase
    }
    if ([string]::IsNullOrWhiteSpace($valor)) {
        Write-Warning "No está en el origen: $clave"
        Remove-Variable valor -ErrorAction SilentlyContinue
        continue
    }
    dotnet user-secrets set $clave $valor --project $Destino | Out-Null
    $resultado = $LASTEXITCODE
    Remove-Variable valor
    if ($resultado -ne 0) { throw "No se pudo escribir $clave en los user-secrets de la Api." }
    Write-Host "Copiada: $clave"
    $copiadas++
}
Remove-Variable lineas

# La clave de los códigos de recuperación de operadores no existe en ArquitecturaBase: si falta, se genera una local
# (32 bytes aleatorios) y se escribe sin mostrarla. Si ya estaba, no se toca.
$clave = 'Authentication:PlatformRecovery:HashKey'
$lineasDestino = dotnet user-secrets list --project $Destino
# Una lectura fallida no prueba que la clave falte: generar otra encima invalidaría los códigos ya emitidos.
if ($LASTEXITCODE -ne 0) { throw "No se pudieron leer los user-secrets de la Api: $Destino" }
if ($lineasDestino | Where-Object { $_.StartsWith("$clave = ") }) {
    Write-Host "Ya estaba: $clave"
}
else {
    $bytes = New-Object byte[] 32
    $generador = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $generador.GetBytes($bytes)
    $generador.Dispose()
    dotnet user-secrets set $clave ([Convert]::ToBase64String($bytes)) --project $Destino | Out-Null
    $resultado = $LASTEXITCODE
    [Array]::Clear($bytes, 0, $bytes.Length)
    if ($resultado -ne 0) { throw "No se pudo escribir $clave en los user-secrets de la Api." }
    Write-Host "Generada: $clave (clave local nueva)"
}
Remove-Variable lineasDestino
Write-Host "`n$copiadas de $($claves.Count) secretos copiados. Verificá con: ./scripts/secretos/verificar.ps1"
