# Installs the Store version locally from the "package" folder made by build-msix.cmd, without signing.
# Needs Developer Mode: Settings -> System -> For developers -> Developer Mode = On.
# Close the normal ShRePlay (tray -> Exit) first.
$ErrorActionPreference = 'Stop'
$store = Split-Path -Parent $MyInvocation.MyCommand.Path
$manifest = Join-Path $store 'package\AppxManifest.xml'
if (-not (Test-Path $manifest)) { Write-Host "Run build-msix.cmd first." -ForegroundColor Red; exit 1 }
Get-AppxPackage -Name '*ShRePlay*' | Remove-AppxPackage -ErrorAction SilentlyContinue
Add-AppxPackage -Register $manifest
Write-Host "Installed. Start ShRePlay from the Start menu." -ForegroundColor Green
