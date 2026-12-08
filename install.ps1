# Copies Valheim Access into the Thunderstore Mod Manager profile's BepInEx plugins folder.
# Usage: powershell -ExecutionPolicy Bypass -File install.ps1 [-Profile Default] [-Uninstall]
param(
    [string]$Profile = "Default",
    [switch]$Uninstall
)
$ErrorActionPreference = "Stop"
$bep = Join-Path $env:APPDATA "Thunderstore Mod Manager\DataFolder\Valheim\profiles\$Profile\BepInEx"
if (-not (Test-Path $bep)) { throw "BepInEx not found at $bep. Install BepInExPack_Valheim in that profile first." }
$dest = Join-Path $bep "plugins\ValheimAccess"

if ($Uninstall) {
    if (Test-Path $dest) { Remove-Item -Recurse -Force $dest }
    Write-Output "Removed $dest"
    return
}

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item (Join-Path $here "build\ValheimAccess.dll") $dest -Force
Copy-Item (Join-Path $here "nvda\nvdaControllerClient.dll") $dest -Force
Write-Output "Installed to $dest"
