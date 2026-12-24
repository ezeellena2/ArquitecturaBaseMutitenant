param([Parameter(Mandatory)][string[]]$Report)

# Reescribe api-test-durations.json con los segundos de cada clase de los informes de xUnit de la integración entera: el
# ejecutable de tests con -result-xml, o dotnet test con --report-xunit-xml, o los del CI, uno por parte (el artefacto
# informes-integracion-<parte>). ApiTestCollectionFactory pesa con eso cada colección, ApiTestCollectionOrderer larga
# primero las más lentas y repartir-clases.mjs reparte las clases entre los trabajos del CI; una clase que no figura pesa
# sus casos al promedio.
#
#   pwsh -NoProfile -File tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Support/update-api-test-durations.ps1 -Report informe.xml
#   & ./tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Support/update-api-test-durations.ps1 -Report ((Get-ChildItem informes -Recurse -Filter *.xml -File).FullName)
#   (los informes de todas las partes, desde una sesión de PowerShell: pwsh -File no pasa un arreglo a -Report)
$ErrorActionPreference = 'Stop'
$prefix = 'ArquitecturaBaseMultitenant.Api.IntegrationTests.'
$seconds = @{}
# El CI reparte por clase: una clase en dos informes es un informe repetido o dos corridas mezcladas, que sumarían dos
# veces sus segundos y torcerían el reparto.
$reportOf = @{}
foreach ($test in $Report | ForEach-Object { ([xml](Get-Content -LiteralPath $_ -Raw)).SelectNodes('//test') }) {
    $type = [string]$test.type
    if (-not $type.StartsWith($prefix, [StringComparison]::Ordinal)) { continue }
    $name = $type.Substring($prefix.Length)
    $file = $test.OwnerDocument
    if ($reportOf.ContainsKey($name) -and -not [object]::ReferenceEquals($reportOf[$name], $file)) { throw "La clase $name está en dos informes: pasá un solo informe por parte, de la misma corrida." }
    $reportOf[$name] = $file
    # Un cast de PowerShell lee el número sin la cultura de la máquina: «0.01», no «0,01».
    $seconds[$name] = [double]$seconds[$name] + [double]$test.time
}
if ($seconds.Count -eq 0) { throw "El informe no tiene tests de $prefix" }

[string[]]$names = $seconds.Keys
[Array]::Sort($names, [StringComparer]::Ordinal)
$ordered = [ordered]@{}
foreach ($name in $names) { $ordered[$name] = [int][Math]::Round($seconds[$name]) }
$target = Join-Path $PSScriptRoot 'api-test-durations.json'
$ordered | ConvertTo-Json | Set-Content -LiteralPath $target -Encoding utf8NoBOM
"$($names.Count) clases en $target"
