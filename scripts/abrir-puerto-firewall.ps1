#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Abre (o elimina) la regla de firewall para que los agentes se conecten a la central.

.DESCRIPTION
    Crea una regla de entrada TCP para el puerto de la central CyberCafé.
    Por defecto usa el puerto 5080 y el perfil de red Privada.

.EXAMPLE
    .\abrir-puerto-firewall.ps1

.EXAMPLE
    .\abrir-puerto-firewall.ps1 -Port 5090

.EXAMPLE
    .\abrir-puerto-firewall.ps1 -Remove
#>
[CmdletBinding()]
param(
    [int]$Port = 5080,

    [ValidateSet('Private', 'Domain', 'Public', 'Any')]
    [string]$Profile = 'Private',

    [switch]$Remove
)

$ErrorActionPreference = 'Stop'

if ($Port -lt 1 -or $Port -gt 65535) {
    throw "El puerto debe estar entre 1 y 65535."
}

$ruleName = "CyberCafe Central (TCP $Port)"
$existing = Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue

if ($Remove) {
    if ($null -eq $existing) {
        Write-Host "No existe la regla '$ruleName'. Nada que eliminar." -ForegroundColor Yellow
        return
    }

    $existing | Remove-NetFirewallRule
    Write-Host "Regla eliminada: $ruleName" -ForegroundColor Green
    return
}

if ($null -ne $existing) {
    Write-Host "La regla ya existe. Se actualizará: $ruleName" -ForegroundColor Yellow
    $existing | Remove-NetFirewallRule
}

New-NetFirewallRule `
    -DisplayName $ruleName `
    -Description 'Permite que CyberCafe.Agent se conecte con la central en la red local.' `
    -Direction Inbound `
    -Action Allow `
    -Protocol TCP `
    -LocalPort $Port `
    -Profile $Profile `
    -EdgeTraversalPolicy Block | Out-Null

Write-Host "Regla creada: $ruleName (perfil $Profile)" -ForegroundColor Green
Write-Host ""
Write-Host "Comprobaciones útiles:" -ForegroundColor Cyan
Write-Host "  Get-NetTCPConnection -LocalPort $Port -State Listen"
Write-Host "  Test-NetConnection <IP-de-la-central> -Port $Port   (desde una PC cliente)"
Write-Host ""
Write-Host "Recuerda que la central debe estar abierta para que el puerto escuche." -ForegroundColor Gray
