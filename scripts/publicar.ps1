<#
.SYNOPSIS
    Publica la central y el agente listos para copiar a las máquinas.

.DESCRIPTION
    Genera dos carpetas dentro de dist\:
      - central: CyberCafe.Desktop
      - agente:  CyberCafe.Agent

    Por defecto publica para Windows x64 sin incluir el runtime de .NET.
    Usa -SelfContained si las PCs no tienen .NET instalado.

.EXAMPLE
    .\publicar.ps1

.EXAMPLE
    .\publicar.ps1 -SelfContained

.EXAMPLE
    .\publicar.ps1 -Runtime win-x64 -Configuration Debug
#>
[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64', 'linux-x64', 'linux-arm64', 'osx-x64', 'osx-arm64')]
    [string]$Runtime = 'win-x64',

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [switch]$SelfContained
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$centralOut = Join-Path $dist 'central'
$agentOut = Join-Path $dist 'agente'

$selfContainedValue = if ($SelfContained) { 'true' } else { 'false' }

$commonArgs = @(
    'publish',
    '--configuration', $Configuration,
    '--runtime', $Runtime,
    '--self-contained', $selfContainedValue,
    '-p:PublishSingleFile=false',
    '-p:PublishTrimmed=false'
)

function Publish-Project {
    param(
        [string]$Project,
        [string]$Output,
        [string]$Label
    )

    if (Test-Path $Output) {
        Remove-Item $Output -Recurse -Force
    }

    New-Item -ItemType Directory -Path $Output -Force | Out-Null

    Write-Host "Publicando $Label..." -ForegroundColor Cyan
    & dotnet @commonArgs $Project --output $Output

    if ($LASTEXITCODE -ne 0) {
        throw "Falló la publicación de $Label."
    }
}

Write-Host "CyberCafé · publicación ($Runtime, $Configuration, self-contained=$selfContainedValue)" -ForegroundColor White
Write-Host ""

Publish-Project `
    -Project (Join-Path $root 'src/CyberCafe.Desktop/CyberCafe.Desktop.csproj') `
    -Output $centralOut `
    -Label 'central'

Publish-Project `
    -Project (Join-Path $root 'src/CyberCafe.Agent/CyberCafe.Agent.csproj') `
    -Output $agentOut `
    -Label 'agente'

Write-Host ""
Write-Host "Listo." -ForegroundColor Green
Write-Host "  Central: $centralOut"
Write-Host "  Agente:  $agentOut"
Write-Host ""
Write-Host "Siguiente paso: copia dist\central a la PC del dueño y dist\agente a cada PC cliente." -ForegroundColor Gray
Write-Host "No olvides abrir el puerto 5080 en la central con abrir-puerto-firewall.ps1." -ForegroundColor Gray
