# Solo por pedido explícito en la PC que sincroniza main. No instala hooks.
$ErrorActionPreference = 'Stop'
$back = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$front = Join-Path (Split-Path $back -Parent) 'ArquitecturaBaseMutitenantFront'
$repos = @($back) + @($front | Where-Object { Test-Path (Join-Path $_ '.git') })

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
