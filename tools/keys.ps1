# Types keys into the running game and prints what the mod said.
# Usage: tools\keys.ps1 Down Down Enter "ctrl+F12"   (names: Up Down Left Right Enter Space Tab Esc Home End PgUp PgDn F1-F12, letters, digits)
[CmdletBinding(PositionalBinding = $false)]
param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Keys, [int]$DelayMs = 400)

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class KeySender {
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KEYBDINPUT ki; }
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    public static void Key(ushort scan, bool extended, bool up) {
        var i = new INPUT[1];
        i[0].type = 1;
        i[0].ki.wScan = scan;
        i[0].ki.dwFlags = 0x0008u | (extended ? 0x0001u : 0u) | (up ? 0x0002u : 0u);
        SendInput(1, i, Marshal.SizeOf(typeof(INPUT)));
    }
}
"@

$scan = @{
    Esc = 0x01; Tab = 0x0F; Enter = 0x1C; Space = 0x39; Backspace = 0x0E; Shift = 0x2A; Ctrl = 0x1D; Alt = 0x38
    F1 = 0x3B; F2 = 0x3C; F3 = 0x3D; F4 = 0x3E; F5 = 0x3F; F6 = 0x40; F7 = 0x41; F8 = 0x42; F9 = 0x43; F10 = 0x44; F11 = 0x57; F12 = 0x58
    Up = 0x48; Down = 0x50; Left = 0x4B; Right = 0x4D; Home = 0x47; End = 0x4F; PgUp = 0x49; PgDn = 0x51; Delete = 0x53
    A = 0x1E; B = 0x30; C = 0x2E; D = 0x20; E = 0x12; F = 0x21; G = 0x22; H = 0x23; I = 0x17; J = 0x24; K = 0x25; L = 0x26; M = 0x32
    N = 0x31; O = 0x18; P = 0x19; Q = 0x10; R = 0x13; S = 0x1F; T = 0x14; U = 0x16; V = 0x2F; W = 0x11; X = 0x2D; Y = 0x15; Z = 0x2C
    '1' = 0x02; '2' = 0x03; '3' = 0x04; '4' = 0x05; '5' = 0x06; '6' = 0x07; '7' = 0x08; '8' = 0x09; '9' = 0x0A; '0' = 0x0B
}
$extended = @('Up', 'Down', 'Left', 'Right', 'Home', 'End', 'PgUp', 'PgDn', 'Delete')

$p = Get-Process valheim -ErrorAction Stop | Select-Object -First 1
[KeySender]::ShowWindow($p.MainWindowHandle, 9) | Out-Null
[KeySender]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 300

$log = Join-Path $env:LOCALAPPDATA "Valheim Access\valheimaccess.log"
$start = (Get-Content $log).Count

foreach ($k in $Keys) {
    $mods = @()
    $name = $k
    if ($k -match '\+') { $parts = $k -split '\+'; $mods = $parts[0..($parts.Count - 2)]; $name = $parts[-1] }
    $name = (Get-Culture).TextInfo.ToTitleCase($name.ToLower())
    if ($name -match '^F\d+$' -or $name -match '^Pg') { $name = $name.ToUpper().Replace('PGUP', 'PgUp').Replace('PGDN', 'PgDn') }
    if (-not $scan.ContainsKey($name)) { Write-Output "unknown key $k"; continue }
    foreach ($m in $mods) { [KeySender]::Key($scan[(Get-Culture).TextInfo.ToTitleCase($m.ToLower())], $false, $false) }
    [KeySender]::Key($scan[$name], $extended -contains $name, $false)
    Start-Sleep -Milliseconds 60
    [KeySender]::Key($scan[$name], $extended -contains $name, $true)
    foreach ($m in $mods) { [KeySender]::Key($scan[(Get-Culture).TextInfo.ToTitleCase($m.ToLower())], $false, $true) }
    Start-Sleep -Milliseconds $DelayMs
}
Start-Sleep -Milliseconds 300
Get-Content $log | Select-Object -Skip $start
