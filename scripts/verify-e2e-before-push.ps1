param(
    [int]$RelayPort = 8088,
    [int]$GatewayPort = 7700,
    [string]$TargetDeskId = "370-328-437"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$failures = 0
function Pass($msg) { Write-Host "[PASS] $msg" -ForegroundColor Green }
function Warn($msg) { Write-Host "[WARN] $msg" -ForegroundColor Yellow }
function Fail($msg) { Write-Host "[FAIL] $msg" -ForegroundColor Red; $script:failures++ }

Write-Host "=== jDroid-X-Desk Pre-Push E2E Verification Gate ===" -ForegroundColor Cyan

# 1. Binary, Authenticode & version.json Parity
$exePath = Join-Path $root "jDroid-X-Desk.exe"
$verPath = Join-Path $root "version.json"
if (!(Test-Path $exePath) -or !(Test-Path $verPath)) {
    Fail "Missing jDroid-X-Desk.exe or version.json"
} else {
    $fi = Get-Item $exePath
    $hash = (Get-FileHash $exePath -Algorithm SHA256).Hash.ToLower()
    $sig = (Get-AuthenticodeSignature $exePath).Status
    $vj = Get-Content $verPath -Raw | ConvertFrom-Json

    if ($sig -eq "Valid") { Pass "Authenticode signature Valid" } else { Fail "Authenticode signature is $sig" }
    if ($fi.Length -eq $vj.exeSize -and $hash -eq $vj.sha256.ToLower()) {
        Pass "version.json parity OK (v$($vj.version), $($fi.Length) bytes)"
    } else {
        Fail "version.json mismatch: exe=$($fi.Length)/$hash vs json=$($vj.exeSize)/$($vj.sha256)"
    }
}

# 2. Local Native Relay (8088) Check
$relayUp = $false
try {
    $ping8088 = Invoke-RestMethod -Uri "http://127.0.0.1:$RelayPort/api/ping" -TimeoutSec 3
    if ($ping8088.success) {
        $relayUp = $true
        Pass "Local Native Relay ($RelayPort) /api/ping OK"
    } else {
        Fail "Local Native Relay ($RelayPort) /api/ping returned success=false"
    }
} catch {
    Warn "Local Native Relay ($RelayPort) is not running right now (start jDroid-X-Desk.exe to run live probes)"
}

if ($relayUp) {
    try {
        $ver8088 = Invoke-RestMethod -Uri "http://127.0.0.1:$RelayPort/api/version" -TimeoutSec 3
        $vj = Get-Content $verPath -Raw | ConvertFrom-Json
        if ($ver8088.version -eq $vj.version -and $ver8088.exeSize -eq $vj.exeSize) {
            Pass "Running 8088 /api/version matches compiled binary (v$($ver8088.version))"
        } else {
            Fail "Running 8088 /api/version mismatch: running v$($ver8088.version) ($($ver8088.exeSize)) vs disk v$($vj.version) ($($vj.exeSize))"
        }
    } catch {
        Fail "8088 /api/version failed: $_"
    }
}

# 3. Local Node Gateway (7700) Frame Round-Trip & PING-Only Non-Hang Test
$gwUp = $false
try {
    $devs7700 = Invoke-RestMethod -Uri "http://127.0.0.1:$GatewayPort/api/relay/devices" -TimeoutSec 3
    $gwUp = $true
    Pass "Local Gateway ($GatewayPort) /api/relay/devices OK (count=$($devs7700.count))"
} catch {
    Warn "Local Gateway ($GatewayPort) not reachable: $_"
}

if ($gwUp) {
    # 3a. Synthetic binary push_bin -> pull_bin round-trip
    $testId = "JDX-TEST-9999"
    $fakeJpg = [byte[]](0xFF, 0xD8, 0xFF, 0xE0) + [System.Text.Encoding]::ASCII.GetBytes(("JDXTEST" * 20)) + [byte[]](0xFF, 0xD9)
    try {
        $wc = New-Object System.Net.WebClient
        $wc.Headers.Add("Content-Type", "application/octet-stream")
        $null = $wc.UploadData("http://127.0.0.1:$GatewayPort/api/relay/push_bin?targetId=$testId", "POST", $fakeJpg)
        $pulledBytes = $wc.DownloadData("http://127.0.0.1:$GatewayPort/api/relay/pull_bin/$testId")
        if ($pulledBytes.Length -eq $fakeJpg.Length) {
            Pass "Gateway ($GatewayPort) push_bin -> pull_bin round-trip OK ($($fakeJpg.Length) bytes)"
        } else {
            Fail "Gateway ($GatewayPort) pull_bin mismatch (len=$($pulledBytes.Length) vs $($fakeJpg.Length))"
        }
    } catch {
        Fail "Gateway ($GatewayPort) binary frame round-trip failed: $_"
    }

    # 3b. Bounded JDXD stream_bin read test (must return JDXD header within 2s)
    try {
        $req = [System.Net.HttpWebRequest]::Create("http://127.0.0.1:$GatewayPort/api/relay/stream_bin/$testId")
        $req.Timeout = 2500
        $req.ReadWriteTimeout = 2500
        $resp = $req.GetResponse()
        $stream = $resp.GetResponseStream()
        $buf = New-Object byte[] 8
        $read = $stream.Read($buf, 0, 8)
        $magic = if ($read -ge 4) { [System.Text.Encoding]::ASCII.GetString($buf, 0, 4) } else { "" }
        $resp.Close()
        if ($magic -eq "JDXD") {
            Pass "Gateway ($GatewayPort) stream_bin returned JDXD keyframe header immediately"
        } else {
            Fail "Gateway ($GatewayPort) stream_bin returned '$magic' instead of 'JDXD'"
        }
    } catch {
        Fail "Gateway ($GatewayPort) stream_bin bounded read failed: $_"
    }
}

# 4. LAN Discovery & Target Desk2 (370-328-437) Reachability Check
if ($relayUp) {
    try {
        $disc = Invoke-RestMethod -Uri "http://127.0.0.1:$RelayPort/api/discovered-desks" -TimeoutSec 3
        $cleanTarget = $TargetDeskId.Replace("-", "")
        $found = $false
        foreach ($d in $disc.desks) {
            $dId = ([string]$d.deskId).Replace("-", "")
            if ($dId -eq $cleanTarget) {
                $found = $true
                $ep = if ($d.lanEndpoint) { $d.lanEndpoint } else { $d.endpoint }
                Pass "Desk2 ($TargetDeskId) discovered on LAN at $ep"
                try {
                    $d2Ver = Invoke-RestMethod -Uri "$ep/api/version" -TimeoutSec 2
                    Pass "Desk2 ($TargetDeskId) reachable directly on LAN (v$($d2Ver.version), $($d2Ver.exeSize) bytes)"
                } catch {
                    Warn "Desk2 ($TargetDeskId) discovered at $ep but /api/version failed: $_"
                }
                break
            }
        }
        if (-not $found) {
            Warn "Desk2 ($TargetDeskId) not yet in 8088/api/discovered-desks (count=$($disc.count))"
        }
    } catch {
        Warn "8088/api/discovered-desks check failed: $_"
    }
}

# 5. Runtime Log Check
$todayLog = Join-Path $root ("logs\runtime_" + (Get-Date -Format "yyyy-MM-dd") + ".log")
if (Test-Path $todayLog) {
    $recent = Get-Content $todayLog -Tail 20
    $timeouts = ($recent | Select-String "CONN_TIMEOUT").Count
    if ($timeouts -gt 0) {
        Warn "Recent CONN_TIMEOUT entries found in $todayLog ($timeouts in last 20 lines)"
    } else {
        Pass "Runtime log present with 0 CONN_TIMEOUT in last 20 lines"
    }
} else {
    Warn "No runtime log yet at $todayLog"
}

Write-Host "`n=== Verification Summary: $failures failure(s) ===" -ForegroundColor Cyan
if ($failures -gt 0) { exit 1 }
exit 0
