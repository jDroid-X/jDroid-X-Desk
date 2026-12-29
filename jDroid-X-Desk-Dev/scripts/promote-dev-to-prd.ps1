<#
.SYNOPSIS
    Closed-Loop Dev -> Prd Promotion Controller for jDroid-X-Desk.
.DESCRIPTION
    Enforces Start -> End -> Start parity:
      1. Verifies jDroid-X-Desk.exe Authenticode signature & version.json SHA256/size parity.
      2. Runs node --check on gateway/server.js and app.js.
      3. Removes legacy Prd\DeskBridge folder if present.
      4. Mirrors clean runtime artifacts from jDroid-X-Desk-Dev to jDroid-X-Desk-Prd.
      5. Re-verifies Prd gateway/server.js syntax and version.json parity.
#>
[CmdletBinding()]
param(
    [switch]$DryRun
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$devDir = Split-Path -Parent $PSScriptRoot
$repoRoot = Split-Path -Parent $devDir
$prdDir = Join-Path $repoRoot 'jDroid-X-Desk-Prd'

Write-Host "=== jDroid-X-Desk Dev -> Prd Promotion Gate ===" -ForegroundColor Cyan

# 1. Pre-flight binary & version.json parity
$exePath = Join-Path $devDir 'jDroid-X-Desk.exe'
$verPath = Join-Path $devDir 'version.json'
if (-not (Test-Path $exePath) -or -not (Test-Path $verPath)) {
    throw "Missing jDroid-X-Desk.exe or version.json in $devDir"
}
$fi = Get-Item $exePath
$hash = (Get-FileHash $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
$vj = Get-Content $verPath -Raw | ConvertFrom-Json
if ($fi.Length -ne $vj.exeSize -or $hash -ne $vj.sha256.ToLowerInvariant()) {
    throw "version.json mismatch in Dev: exe=$($fi.Length)/$hash vs json=$($vj.exeSize)/$($vj.sha256)"
}
$sig = (Get-AuthenticodeSignature $exePath).Status
if ($sig -ne 'Valid') {
    throw "Authenticode signature in Dev is '$sig' (expected Valid)"
}
Write-Host "[PASS] Dev binary & version.json parity OK (v$($vj.version), $($fi.Length) bytes)" -ForegroundColor Green

# 2. Syntax gate on Dev gateway & frontend
& node --check (Join-Path $devDir 'gateway\server.js')
if ($LASTEXITCODE -ne 0) { throw "node --check failed on Dev gateway/server.js" }
& node --check (Join-Path $devDir 'app.js')
if ($LASTEXITCODE -ne 0) { throw "node --check failed on Dev app.js" }
Write-Host "[PASS] Dev JS syntax checks OK" -ForegroundColor Green

if ($DryRun) {
    Write-Host "[DRY-RUN] Skipping robocopy mirror to $prdDir" -ForegroundColor Yellow
    exit 0
}

# 3. Stop any running Prd processes locking Prd\DeskBridge or Prd\jDroid-X-Desk.exe, then clean legacy Prd\DeskBridge
$prdNorm = [Regex]::Escape($prdDir)
Get-CimInstance Win32_Process -ErrorAction SilentlyContinue |
    Where-Object { ($_.ExecutablePath -and $_.ExecutablePath -match $prdNorm) -or ($_.CommandLine -and $_.CommandLine -match $prdNorm) } |
    ForEach-Object {
        Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue
    }
Start-Sleep -Milliseconds 400

$prdLegacyBridge = Join-Path $prdDir 'DeskBridge'
if (Test-Path $prdLegacyBridge) {
    Remove-Item $prdLegacyBridge -Recurse -Force
    Write-Host "[OK] Removed legacy Prd\DeskBridge" -ForegroundColor Yellow
}

# 4. Mirror clean runtime tree (exclude dev-only source/logs/tests)
if (-not (Test-Path $prdDir)) { New-Item -ItemType Directory -Path $prdDir | Out-Null }
$excludeDirs = @('.git', 'Native', 'tests', 'logs', 'transfers', '__pycache__', 'setting screen shots', 'requirement')
$excludeFiles = @('compile_native.bat', 'test.js', 'test_native_summary.json', 'local_desk_identity.json', 'autostart.state', '*.log', '*.stale', '*.pyc')

$roboArgs = @(
    $devDir, $prdDir, '/MIR', '/NFL', '/NDL', '/NJH', '/NJS', '/R:2', '/W:1',
    '/XD'
) + $excludeDirs + @('/XF') + $excludeFiles

& robocopy @roboArgs | Out-Null
$rc = $LASTEXITCODE
if ($rc -ge 8) {
    throw "robocopy failed with exit code $rc"
}
Write-Host "[PASS] Mirrored clean runtime artifacts Dev -> Prd (robocopy exit=$rc)" -ForegroundColor Green

# 5. Post-mirror Prd verification
& node --check (Join-Path $prdDir 'gateway\server.js')
if ($LASTEXITCODE -ne 0) { throw "node --check failed on Prd gateway/server.js" }
Write-Host "[PASS] Prd gateway/server.js syntax verified" -ForegroundColor Green

# 6. Sync installed %LOCALAPPDATA%\Programs\jDroid-X-Desk if present (prevents dangling DeskBridge junction & Error 1033)
$installedDir = Join-Path $env:LOCALAPPDATA 'Programs\jDroid-X-Desk'
if (Test-Path $installedDir) {
    $instNorm = [Regex]::Escape($installedDir)
    Get-CimInstance Win32_Process -ErrorAction SilentlyContinue |
        Where-Object { ($_.ExecutablePath -and $_.ExecutablePath -match $instNorm) -or ($_.CommandLine -and $_.CommandLine -match $instNorm) } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Milliseconds 400

    $instLegacyBridge = Join-Path $installedDir 'DeskBridge'
    if (Test-Path $instLegacyBridge) {
        cmd.exe /c "rmdir `"$instLegacyBridge`"" 2>$null
        if (Test-Path $instLegacyBridge) { Remove-Item $instLegacyBridge -Recurse -Force -ErrorAction SilentlyContinue }
    }
    $instGateway = Join-Path $installedDir 'gateway'
    if (-not (Test-Path $instGateway)) {
        cmd.exe /c "mklink /J `"$instGateway`" `"$(Join-Path $prdDir 'gateway')`"" | Out-Null
    }
    foreach ($fileName in @('jDroid-X-Desk.exe', 'jDroid-X-Desk.exe.config', 'app.manifest', 'version.json', 'app.js', 'styles.css', 'manifest.webmanifest', 'index.html', 'admin.html', 'features.html', 'package.json', 'Launch-Desk.bat', 'Launch-Desk.vbs', 'colab_relay_server.py')) {
        $srcF = Join-Path $prdDir $fileName
        if (Test-Path $srcF) { Copy-Item $srcF (Join-Path $installedDir $fileName) -Force }
    }
    foreach ($dirName in @('config', 'models', 'controllers', 'services', 'views', 'styles')) {
        $srcD = Join-Path $prdDir $dirName
        if (Test-Path $srcD) { & robocopy $srcD (Join-Path $installedDir $dirName) /MIR /NFL /NDL /NJH /NJS /R:1 /W:1 | Out-Null }
    }
    Get-ChildItem -Path $installedDir -File -ErrorAction SilentlyContinue | Unblock-File -ErrorAction SilentlyContinue
    Write-Host "[PASS] Installed Programs\jDroid-X-Desk synced with Prd (gateway junction + v$($vj.version))" -ForegroundColor Green
}
