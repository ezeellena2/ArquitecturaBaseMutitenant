# Instala la guarda de main en esta PC (una vez por clon). Ver scripts/hooks/README.md.
#   pwsh scripts/hooks/instalar.ps1
# - Activa los hooks de ambos clones. Con -SoloHooks no cambia la tarea de sincronización.
# - Registra la tarea «ArquitecturaBase · sincronizar main», que cada 15 minutos trae GitHub y sube main en el back y,
#   si está al lado, en el front. Corre oculta (conhost --headless) mientras la sesión de Windows está abierta.
param([switch]$SoloHooks)
$ErrorActionPreference = 'Stop'
$back = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$front = Join-Path (Split-Path $back -Parent) 'ArquitecturaBaseMutitenantFront'
$repos = @($back) + @($front | Where-Object { Test-Path (Join-Path $_ '.git') })
foreach ($repo in $repos) {
    if (-not (Test-Path -LiteralPath (Join-Path $repo 'scripts/hooks/pre-commit') -PathType Leaf)) {
        throw "Falta scripts/hooks/pre-commit en $repo."
    }
    git -C $repo config --local core.hooksPath scripts/hooks
    if ($LASTEXITCODE -ne 0) { throw "No se pudieron activar los hooks en $repo." }
    Write-Output "Hooks activos en $repo."
}
if ($SoloHooks) { return }

$bash = Join-Path (Split-Path (Split-Path (Get-Command git).Source -Parent) -Parent) 'bin\bash.exe'
if (-not (Test-Path $bash)) { throw "No encuentro el bash de Git en $bash." }

$script = (Join-Path $back 'scripts\hooks\sincronizar-main.sh') -replace '\\', '/'
$comando = ($repos | ForEach-Object { "bash '$script' '$($_ -replace '\\', '/')'" }) -join '; '
$accion = New-ScheduledTaskAction -Execute 'conhost.exe' -Argument "--headless `"$bash`" -lc `"$comando`""
$disparo = New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Minutes 15)
$ajustes = New-ScheduledTaskSettingsSet -StartWhenAvailable -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 10)
Register-ScheduledTask -TaskName 'ArquitecturaBase · sincronizar main' -Action $accion -Trigger $disparo -Settings $ajustes `
    -Description 'Trae GitHub y sube main en el back y el front (scripts/hooks/sincronizar-main.sh).' -Force | Out-Null

Write-Output "Tarea cada 15 minutos para: $($repos -join ', ')."
