# Starts Valheim with the Thunderstore profile's BepInEx, the same way the mod manager does.
# Steam must be running.
param([string]$Profile = "Default")
$game = "C:\Program Files (x86)\Steam\steamapps\common\Valheim\valheim.exe"
$preloader = Join-Path $env:APPDATA "Thunderstore Mod Manager\DataFolder\Valheim\profiles\$Profile\BepInEx\core\BepInEx.Preloader.dll"
Start-Process -FilePath $game -WorkingDirectory (Split-Path $game) -ArgumentList @(
    "--doorstop-enabled", "true",
    "--doorstop-target-assembly", "`"$preloader`""
)
