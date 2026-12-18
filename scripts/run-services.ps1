# ============================================================================
# jDroid-X Master Enterprise Background Ingress Supervisor (PowerShell Native)
# 100% Zero-VBScript, Zero-Console, High-Reliability Orchestrator
# ============================================================================
param(
    [switch]$Silent,
    [switch]$Restart
)

$ws = "c:\Users\jiten\jAnitGravity\jDroid-X-Desk"
$log = "$ws\scripts\startup.log"
Set-Location $ws

function Log-Message([string]$msg) {
    $timestamp = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
    Add-Content -Path $log -Value "[$timestamp] $msg" -ErrorAction SilentlyContinue
}

Log-Message "Ingress Supervisor Triggered (Silent=$Silent, Restart=$Restart)"

# 0. Handle Restart Request
if ($Restart) {
    Log-Message "Restart requested: terminating existing Node, Cloudflare, and Tray processes"
    Get-CimInstance Win32_Process -Filter "Name='cloudflared.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -match $tunnelId } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    Get-NetTCPConnection -LocalPort 7700 -State Listen -ErrorAction SilentlyContinue | ForEach-Object {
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

# 2. Ensure Node Gateway (Port 7700) is running
$nodeListening = $false
try {
    $tcp = New-Object System.Net.Sockets.TcpClient
    $tcp.Connect("127.0.0.1", 7700)
    $nodeListening = $true
    $tcp.Close()
} catch {}

if (-not $nodeListening) {
    Log-Message "Starting Node.js Gateway on Port 7700 (Hidden)"
    $nodeBin = "node.exe"
    if (Test-Path "C:\jDroid-X-AI-Tools\NodeJS\node.exe") {
        $nodeBin = "C:\jDroid-X-AI-Tools\NodeJS\node.exe"
    }
    Start-Process -FilePath $nodeBin -ArgumentList "server.js" -WorkingDirectory $ws -WindowStyle Hidden
    
    # Wait up to 3 seconds for port ready
    for ($w = 0; $w -lt 6; $w++) {
        Start-Sleep -Milliseconds 500
        try {
            $checkTcp = New-Object System.Net.Sockets.TcpClient
            $checkTcp.Connect("127.0.0.1", 7700)
            $checkTcp.Close()
            Log-Message "Node.js Gateway is active on Port 7700"
            break
        } catch {}
    }
} else {
    Log-Message "Node.js Gateway already active on Port 7700"
}

# 3. Ensure Cloudflare Edge Tunnel is running (Dynamic config from database.json)
$tunnelId = "ad79a58a-f017-49a0-a560-7f654565a482"
$tunnelPort = 7700
$dbJsonPath = "$ws\database.json"
if (Test-Path $dbJsonPath) {
    try {
        $dbCfg = Get-Content $dbJsonPath -Raw | ConvertFrom-Json
        if ($dbCfg.settings -and $dbCfg.settings.connection) {
            if ($dbCfg.settings.connection.tunnelId) { $tunnelId = $dbCfg.settings.connection.tunnelId }
            if ($dbCfg.settings.connection.tunnelPort) { $tunnelPort = [int]$dbCfg.settings.connection.tunnelPort }
        }
    } catch {}
}
$cfProc = Get-CimInstance Win32_Process -Filter "Name='cloudflared.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -match $tunnelId }
if (-not $cfProc) {
    Log-Message "Starting Cloudflare Edge Tunnel ($tunnelId -> :$tunnelPort)"
    $cfBin = "$ws\cloudflared.exe"
    if (-not (Test-Path $cfBin)) { $cfBin = "cloudflared.exe" }
    $cfgPath = "$env:USERPROFILE\.cloudflared\config.yml"
    
    if (Test-Path $cfgPath) {
        Start-Process -FilePath $cfBin -ArgumentList @("--config", $cfgPath, "tunnel", "run", $tunnelId) -WorkingDirectory $ws -WindowStyle Hidden
    } else {
        Start-Process -FilePath $cfBin -ArgumentList @("tunnel", "--protocol", "http2", "--url", "http://127.0.0.1:$tunnelPort") -WorkingDirectory $ws -WindowStyle Hidden
    }
    Log-Message "Cloudflare Edge Tunnel launched via Start-Process"
} else {
    Log-Message "Cloudflare Tunnel already active (PID: $($cfProc.Id))"
}

# 4. System Tray Icon is unified inside jDroid-X-Desk.exe (only fallback to tray_icon.ps1 if native exe is absent)
$nativeTrayRunning = Get-Process -Name "jDroid-X-Desk" -ErrorAction SilentlyContinue
if (-not $nativeTrayRunning) {
    $trayRunning = Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -match 'tray_icon\.ps1' }
    if (-not $trayRunning) {
        Log-Message "Starting fallback System Tray notification supervisor"
        $trayScript = "$ws\scripts\tray_icon.ps1"
        if (Test-Path $trayScript) {
            Start-Process powershell.exe -ArgumentList @("-STA", "-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", $trayScript, "-WorkspaceDir", $ws) -WindowStyle Hidden
        }
    }
}

# 5. Open Desktop App Window (if not silent mode)
if (-not $Silent) {
    $launchUrl = "http://localhost:7700/jdroid-x-desk/index.html"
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
