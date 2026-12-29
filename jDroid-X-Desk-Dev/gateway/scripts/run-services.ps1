# ============================================================================
# jDroid-X Master Enterprise Background Ingress Supervisor (PowerShell Native)
# 100% Zero-VBScript, Zero-Console, High-Reliability Orchestrator
# ============================================================================
param(
    [switch]$Silent,
    [switch]$Restart,
    [switch]$MutexHeld
)

$bridgeRoot = Split-Path -Parent $PSScriptRoot
$ws = if ((Split-Path -Leaf $bridgeRoot) -in @('gateway', 'DeskBridge')) { Split-Path -Parent $bridgeRoot } else { $bridgeRoot }
$log = "$ws\scripts\startup.log"
Set-Location $ws

# Load dynamic configuration aligned with InstallationManager.GetUserDataDirectory()
# (dev workspace database.json first when running inside source repo; %LOCALAPPDATA% for end-user installs)
$tunnelId = "ad79a58a-f017-49a0-a560-7f654565a482"
$tunnelPort = 7700
$appEnv = ([string]$env:APP_ENV).Trim().ToLower()
$isDevWorkspace = if ($appEnv -eq 'development' -or $appEnv -eq 'dev') {
    $true
} elseif ($appEnv -eq 'production' -or $appEnv -eq 'prd') {
    $false
} else {
    (Test-Path "$ws\compile_native.bat") -or (Test-Path "$ws\Native\5_Forms\MainForm.cs")
}
if ([string]::IsNullOrWhiteSpace($env:APP_ENV)) {
    $env:APP_ENV = if ($isDevWorkspace) { 'development' } else { 'production' }
}
foreach ($secKey in @('BRIDGE_AUTH_TOKEN', 'HMAC_SECRET', 'BRIDGE_EDGE_URL')) {
    if ([string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($secKey, 'Process'))) {
        $uVal = [Environment]::GetEnvironmentVariable($secKey, 'User')
        if (-not [string]::IsNullOrWhiteSpace($uVal)) {
            [Environment]::SetEnvironmentVariable($secKey, $uVal, 'Process')
        }
    }
}
$localDbPath = Join-Path $env:LOCALAPPDATA "jDroid-X-Desk\database.json"
$wsDbPath = "$ws\database.json"
$dbJsonPath = if ($isDevWorkspace -and (Test-Path $wsDbPath)) { $wsDbPath } elseif (Test-Path $localDbPath) { $localDbPath } elseif (Test-Path $wsDbPath) { $wsDbPath } else { $null }
if ($dbJsonPath) {
    try {
        $dbCfg = Get-Content $dbJsonPath -Raw | ConvertFrom-Json
        if ($dbCfg.settings -and $dbCfg.settings.connection) {
            if ($dbCfg.settings.connection.tunnelId) { $tunnelId = $dbCfg.settings.connection.tunnelId }
            if ($dbCfg.settings.connection.localPort -gt 0) { $tunnelPort = [int]$dbCfg.settings.connection.localPort }
            elseif ($dbCfg.settings.connection.tunnelPort -gt 0) { $tunnelPort = [int]$dbCfg.settings.connection.tunnelPort }
        }
    } catch {}
}

function Log-Message([string]$msg) {
    $timestamp = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
    Add-Content -Path $log -Value "[$timestamp] $msg" -ErrorAction SilentlyContinue
}

# Single-flight OS Mutex guard so concurrent cold-boot/health callers never race
$createdSvcMutex = $false
$svcMutex = $null
if (-not $MutexHeld) {
    $svcMutex = New-Object System.Threading.Mutex($true, "Global\jDroid-X-Desk-ServiceLauncher-Mutex-2026", [ref]$createdSvcMutex)
    if (-not $createdSvcMutex) {
        try {
            if (-not $svcMutex.WaitOne(4000)) { exit 0 }
        } catch { exit 0 }
    }
}

try {
Log-Message "Ingress Supervisor Triggered (Silent=$Silent, Restart=$Restart)"

# 0. Handle Restart Request
if ($Restart) {
    Log-Message "Restart requested: terminating existing Node, Cloudflare, and Tray processes"
    if ($tunnelId) {
    Get-CimInstance Win32_Process -Filter "Name='cloudflared.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -match [regex]::Escape($tunnelId) } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
}
    Get-NetTCPConnection -LocalPort $tunnelPort -State Listen -ErrorAction SilentlyContinue | ForEach-Object {
        Stop-Process -Id $_.OwningProcess -Force -ErrorAction SilentlyContinue
    }
    Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -match 'tray_icon\.ps1' } | ForEach-Object {
        Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue
    }
    Start-Sleep -Seconds 1
}

# 1. Wait for network/DNS readiness (up to 10s)
$netReady = $false
for ($i = 0; $i -lt 10; $i++) {
    try {
        $ip = [System.Net.Dns]::GetHostAddresses("cloudflare.com")
        if ($ip) { $netReady = $true; break }
    } catch {}
    Start-Sleep -Seconds 1
}
Log-Message "Network Ready: $netReady"

# 2. Ensure Node Gateway ($tunnelPort) is running
$nodeListening = $false
try {
    $tcp = New-Object System.Net.Sockets.TcpClient
    $tcp.Connect("127.0.0.1", $tunnelPort)
    $nodeListening = $true
    $tcp.Close()
} catch {}

function Start-HiddenProcess {
    param(
        [string]$FilePath,
        [string]$Arguments,
        [string]$WorkingDirectory
    )
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $FilePath
    $psi.Arguments = $Arguments
    if ($WorkingDirectory) { $psi.WorkingDirectory = $WorkingDirectory }
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden
    [void][System.Diagnostics.Process]::Start($psi)
}

if (-not $nodeListening) {
    Log-Message "Starting Node.js Gateway on Port $tunnelPort (Hidden)"
    $nodeBin = "node.exe"
    if (Test-Path "C:\jDroid-X-AI-Tools\NodeJS\node.exe") {
        $nodeBin = "C:\jDroid-X-AI-Tools\NodeJS\node.exe"
    }
    $serverScript = if (Test-Path "$bridgeRoot\server.js") { "$bridgeRoot\server.js" } else { "$ws\server.js" }
    Start-HiddenProcess -FilePath $nodeBin -Arguments "`"$serverScript`"" -WorkingDirectory $ws
    
    # Wait up to 3 seconds for port ready
    for ($w = 0; $w -lt 6; $w++) {
        Start-Sleep -Milliseconds 500
        try {
            $checkTcp = New-Object System.Net.Sockets.TcpClient
            $checkTcp.Connect("127.0.0.1", $tunnelPort)
            $checkTcp.Close()
            Log-Message "Node.js Gateway is active on Port $tunnelPort"
            break
        } catch {}
    }
} else {
    Log-Message "Node.js Gateway already active on Port $tunnelPort"
}

# 3. Ensure Cloudflare Edge Tunnel is running (ONLY when a dynamic $tunnelId is configured; skip cleanly for offline/LAN-only PRD)
if ([string]::IsNullOrWhiteSpace($tunnelId)) {
    Log-Message "Cloudflare Tunnel ID not configured - running in local/LAN-only mode (skipping named tunnel)."
} else {
    $cfProc = Get-CimInstance Win32_Process -Filter "Name='cloudflared.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -match [regex]::Escape($tunnelId) } | Select-Object -First 1
    if (-not $cfProc) {
        Log-Message "Starting Cloudflare Edge Tunnel ($tunnelId -> :$tunnelPort)"
        $cfBin = if (Test-Path "$bridgeRoot\cloudflared.exe") { "$bridgeRoot\cloudflared.exe" } else { "$ws\cloudflared.exe" }
        if (-not (Test-Path $cfBin)) { $cfBin = "cloudflared.exe" }
        $cfgPath = "$env:USERPROFILE\.cloudflared\config.yml"
        if (Test-Path $cfgPath) {
            Start-HiddenProcess -FilePath $cfBin -Arguments "--config `"$cfgPath`" tunnel run $tunnelId" -WorkingDirectory $ws
        } else {
            Start-HiddenProcess -FilePath $cfBin -Arguments "tunnel --protocol http2 --url http://127.0.0.1:$tunnelPort" -WorkingDirectory $ws
        }
        Log-Message "Cloudflare Edge Tunnel launched via Start-Process"
    } else {
        Log-Message "Cloudflare Tunnel already active (PID: $($cfProc.ProcessId))"
    }
}

# 4. System Tray Icon is unified inside jDroid-X-Desk.exe; only fall back to tray_icon.ps1 if native exe is completely absent
$nativeExeExists = Test-Path "$ws\jDroid-X-Desk.exe"
$nativeTrayRunning = Get-Process -Name "jDroid-X-Desk" -ErrorAction SilentlyContinue
if (-not $nativeExeExists -and -not $nativeTrayRunning) {
    $trayRunning = Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -match 'tray_icon\.ps1' }
    if (-not $trayRunning) {
        Log-Message "Starting fallback System Tray notification supervisor"
        $trayScript = if (Test-Path "$bridgeRoot\scripts\tray_icon.ps1") { "$bridgeRoot\scripts\tray_icon.ps1" } else { "$ws\scripts\tray_icon.ps1" }
        if (Test-Path $trayScript) {
            Start-HiddenProcess -FilePath "powershell.exe" -Arguments "-STA -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$trayScript`" -WorkspaceDir `"$ws`"" -WorkingDirectory $ws
        }
    }
}

# 5. Open Desktop App Window (if not silent mode)
if (-not $Silent) {
    $launchUrl = "http://localhost:$tunnelPort/jdroid-x-desk/index.html"
    $browserBin = $null
    
    $candidates = @(
        "$env:ProgramFiles(x86)\Microsoft\Edge\Application\msedge.exe",
        "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe",
        "$env:ProgramFiles\Google\Chrome\Application\chrome.exe",
        "$env:ProgramFiles(x86)\Google\Chrome\Application\chrome.exe",
        "$env:LocalAppData\Google\Chrome\Application\chrome.exe",
        "$env:LocalAppData\Microsoft\Edge\Application\msedge.exe"
    )
    
    foreach ($cand in $candidates) {
        if ($cand -and (Test-Path $cand)) {
            $browserBin = $cand
            break
        }
    }
    
    if ($browserBin) {
        Log-Message "Launching Desktop Window via $browserBin"
        Start-Process $browserBin -ArgumentList @("--app=$launchUrl", "--window-size=940,600")
    } else {
        Log-Message "Launching Desktop Window via default browser"
        Start-Process $launchUrl
    }
}

Log-Message "Ingress Sequence Completed Successfully"
} finally {
    if ($svcMutex) {
        try { $svcMutex.ReleaseMutex() } catch {}
        try { $svcMutex.Dispose() } catch {}
    }
}
