# Instala la guarda de main en esta PC (una vez por clon). Ver scripts/hooks/README.md.
#   pwsh scripts/hooks/instalar.ps1
# - Activa los hooks del repo (core.hooksPath): formato antes del commit y subida de main después.
# - Registra la tarea «ArquitecturaBase · sincronizar main», que cada 15 minutos trae GitHub y sube main en el back y,
#   si está al lado, en el front. Corre oculta (conhost --headless) mientras la sesión de Windows está abierta.
$ErrorActionPreference = 'Stop'
$back = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$front = Join-Path (Split-Path $back -Parent) 'ArquitecturaBaseMutitenantFront'
$bash = Join-Path (Split-Path (Split-Path (Get-Command git).Source -Parent) -Parent) 'bin\bash.exe'
if (-not (Test-Path $bash)) { throw "No encuentro el bash de Git en $bash." }

git -C $back config core.hooksPath scripts/hooks

$script = (Join-Path $back 'scripts\hooks\sincronizar-main.sh') -replace '\\', '/'
$repos = @($back) + @($front | Where-Object { Test-Path (Join-Path $_ '.git') })
$comando = ($repos | ForEach-Object { "bash '$script' '$($_ -replace '\\', '/')'" }) -join '; '
$accion = New-ScheduledTaskAction -Execute 'conhost.exe' -Argument "--headless `"$bash`" -lc `"$comando`""
$disparo = New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Minutes 15)
$ajustes = New-ScheduledTaskSettingsSet -StartWhenAvailable -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 10)
Register-ScheduledTask -TaskName 'ArquitecturaBase · sincronizar main' -Action $accion -Trigger $disparo -Settings $ajustes `
    -Description 'Trae GitHub y sube main en el back y el front (scripts/hooks/sincronizar-main.sh).' -Force | Out-Null

Write-Output "Hooks activos en $back; tarea cada 15 minutos para: $($repos -join ', ')."
