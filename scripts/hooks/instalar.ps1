# Prepara las copias locales. -SoloHooks sigue siendo válido para comandos anteriores.
param([switch]$SoloHooks, [switch]$ClonarFront)
$ErrorActionPreference = 'Stop'
$back = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$front = Join-Path (Split-Path $back -Parent) 'ArquitecturaBaseMutitenantFront'
if ($ClonarFront -and -not (Test-Path -LiteralPath $front)) {
    git clone -c core.longpaths=true https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront.git $front
    if ($LASTEXITCODE) { throw 'No se pudo clonar el front.' }
}

$repos = @($back)
if ($ClonarFront -or (Test-Path -LiteralPath (Join-Path $front '.git'))) { $repos += $front }
foreach ($repo in $repos) {
    $script = Join-Path $repo 'scripts/hooks/activar.mjs'
    if (!(Test-Path -LiteralPath (Join-Path $repo '.git')) -or !(Test-Path -LiteralPath $script -PathType Leaf)) {
        throw "Falta el clon o su activador en $repo. Revisá la versión."
    }
    node $script
    if ($LASTEXITCODE) { throw "Revisá los hooks en $repo." }
}
