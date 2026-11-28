<#
.SYNOPSIS
    Publica la central y el agente y genera el instalador con Inno Setup.

.DESCRIPTION
    1. Ejecuta publicar.ps1 (dist\central y dist\agente).
    2. Compila scripts\instalar.iss con ISCC.exe.
    El resultado queda en instalador\CyberCafe-Control v1.0.0.exe y se copia
    a Documentos con el mismo nombre.

.EXAMPLE
    .\scripts\compilar-instalador.ps1

.EXAMPLE
    .\scripts\compilar-instalador.ps1 -SelfContained
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [switch]$SelfContained
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $PSScriptRoot 'publicar.ps1'
$iss = Join-Path $PSScriptRoot 'instalar.iss'
$setupName = 'CyberCafe-Control v1.0.0.exe'

Write-Host 'Publicando aplicaciones...' -ForegroundColor Cyan
& $publish -Configuration $Configuration -SelfContained:$SelfContained

$iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
if (-not $iscc) {
    $programFilesX86 = [Environment]::GetEnvironmentVariable('ProgramFiles(x86)')
    $candidates = @()
    if ($programFilesX86) { $candidates += Join-Path $programFilesX86 'Inno Setup 6\ISCC.exe' }
    if ($env:ProgramFiles) { $candidates += Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe' }
    $iscc = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}

if (-not $iscc) {
    throw 'No se encontró ISCC.exe. Instala Inno Setup 6 desde https://jrsoftware.org/isinfo.php y vuelve a intentarlo.'
}

Write-Host 'Compilando instalador...' -ForegroundColor Cyan
& $iscc $iss

if ($LASTEXITCODE -ne 0) {
    throw 'Falló la compilación del instalador.'
}

$setup = Join-Path $root "instalador\$setupName"
$documents = [Environment]::GetFolderPath('MyDocuments')
if ($documents -and (Test-Path $setup)) {
    $documentsSetup = Join-Path $documents $setupName

    # Lumy pidió un solo instalador: se borra el nombre anterior si quedó.
    $legacyNames = @('CyberCafe-Setup.exe')
    foreach ($legacy in $legacyNames) {
        foreach ($folder in @((Join-Path $root 'instalador'), $documents)) {
            $legacyPath = Join-Path $folder $legacy
            if (Test-Path $legacyPath) {
                Remove-Item $legacyPath -Force
            }
        }
    }

    Copy-Item $setup $documentsSetup -Force
    Write-Host "Copiado a: $documentsSetup" -ForegroundColor Green
}

Write-Host ''
Write-Host "Listo: instalador\$setupName" -ForegroundColor Green
