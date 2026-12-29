# jDroid-X Startup Installer (Delegates to native --tray when available, else tunnel batch)
$startup = [System.Environment]::GetFolderPath('Startup')
$vbsPath = Join-Path $startup 'jdroid-x-tunnel-startup.vbs'
$bridgeDir = Split-Path -Parent $PSScriptRoot
$rootDir = if ((Split-Path -Leaf $bridgeDir) -in @('gateway', 'DeskBridge')) { Split-Path -Parent $bridgeDir } else { $bridgeDir }
$exePath = Join-Path $rootDir 'jDroid-X-Desk.exe'
$batPath = Join-Path $PSScriptRoot "jdroid-x-desk-tunnel.bat"

if (Test-Path $exePath) {
    $vbsContent = "Set WshShell = CreateObject(`"WScript.Shell`")`r`nWshShell.Run Chr(34) & `"$exePath`" & Chr(34) & `" --tray`", 0, False`r`n"
} else {
    $vbsContent = "Set WshShell = CreateObject(`"WScript.Shell`")`r`nWshShell.Run `"cmd.exe /c `" & Chr(34) & `"$batPath`" & Chr(34), 0, False`r`n"
}
[System.IO.File]::WriteAllText($vbsPath, $vbsContent)

if (Test-Path $vbsPath) {
    Write-Host "[SUCCESS] jDroid-X Tunnel Startup Launcher installed at: $vbsPath"
}
else {
    Write-Host "[ERROR] Could not install startup launcher."
}
