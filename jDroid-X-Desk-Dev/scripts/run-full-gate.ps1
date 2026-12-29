<#
.SYNOPSIS
    Master Closed-Loop Gate (Start -> End -> Start) for jDroid-X-Desk & jDroid-X-DeskBridge.
.DESCRIPTION
    Executes in strict order:
      1. Native C# Compile & Authenticode Sign (unless -SkipCompile)
      2. JS Syntax & Edge Bridge Unit Tests + Isolated test.js + Worker bridge.test.js
      3. Dev -> Prd -> Installed Programs\jDroid-X-Desk Promotion
      4. Google Drive Sync (DeskBridge, Desk-Dev, Desk-Prd) with SHA256SUMS.txt
#>
[CmdletBinding()]
param(
    [switch]$SkipCompile,
    [switch]$SkipDriveSync
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$devDir = Split-Path -Parent $PSScriptRoot
$deskRepoRoot = Split-Path -Parent $devDir
$bridgeRoot = Join-Path (Split-Path -Parent $deskRepoRoot) 'jDroid-X-DeskBridge'

Write-Host "=== [1/4] Build Gate ===" -ForegroundColor Cyan
if (-not $SkipCompile) {
    Get-Process jDroid-X-Desk -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    & cmd.exe /c "`"$devDir\compile_native.bat`""
    if ($LASTEXITCODE -ne 0) { throw "compile_native.bat failed with exit $LASTEXITCODE" }
} else {
    Write-Host "[SKIP] -SkipCompile specified" -ForegroundColor Yellow
}

Write-Host "=== [2/4] Syntax & Unit/Integration Test Gate ===" -ForegroundColor Cyan
Set-Location $devDir
foreach ($jsFile in @('gateway\server.js', 'gateway\services\desk-identity-service.js', 'gateway\controllers\server-controller.js', 'app.js')) {
    & node --check $jsFile
    if ($LASTEXITCODE -ne 0) { throw "node --check failed on $jsFile" }
}
& node 'gateway\services\edge-bridge-client.test.js'
if ($LASTEXITCODE -ne 0) { throw "edge-bridge-client.test.js failed" }

& node 'test.js'
if ($LASTEXITCODE -ne 0) { throw "test.js failed" }

Set-Location (Join-Path $bridgeRoot 'worker')
& node --test 'test\bridge.test.js'
if ($LASTEXITCODE -ne 0) { throw "worker/test/bridge.test.js failed" }

Write-Host "=== [3/4] Dev -> Prd -> Installed Promotion Gate ===" -ForegroundColor Cyan
Set-Location $devDir
& powershell -NoProfile -ExecutionPolicy Bypass -File "$devDir\scripts\promote-dev-to-prd.ps1"
if ($LASTEXITCODE -ne 0) { throw "promote-dev-to-prd.ps1 failed" }

Write-Host "=== [4/4] Google Drive Sync Gate ===" -ForegroundColor Cyan
if (-not $SkipDriveSync) {
    $syncScript = Join-Path $bridgeRoot 'scripts\sync-to-gdrive.ps1'
    foreach ($cfg in @('drive-sync.config.json', 'drive-sync.dev.config.json', 'drive-sync.prd.config.json')) {
        & powershell -NoProfile -ExecutionPolicy Bypass -File $syncScript -ConfigPath (Join-Path $bridgeRoot "scripts\$cfg") -RunOnce
        if ($LASTEXITCODE -ne 0) { throw "Drive sync failed for $cfg" }
    }
} else {
    Write-Host "[SKIP] -SkipDriveSync specified" -ForegroundColor Yellow
}

Write-Host "=== ALL CLOSED-LOOP GATES PASSED ===" -ForegroundColor Green
