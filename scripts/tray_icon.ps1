# ==============================================================================
# jDroid-X Desk - Enterprise System Tray Notification Runner
# Sits silently in the right-bottom Windows notification system tray (hidden area)
# Provides 1-click console restore, status telemetry, and service controls
# ==============================================================================
param(
    [string]$WorkspaceDir = ""
)

Add-Content "scripts\tray_entry.log" "Entered at $(Get-Date)"

if (-not $WorkspaceDir -or -not (Test-Path $WorkspaceDir)) {
    $WorkspaceDir = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
}
Set-Location -Path $WorkspaceDir

# 1. OS-Enforced File Lock (Zero Collision, 100% Deterministic Single Instance)
$lockPath = Join-Path $env:TEMP "jdroid_x_tray.lock"
try {
    $lockStream = [System.IO.File]::Open($lockPath, [System.IO.FileMode]::OpenOrCreate, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
} catch {
    # Another instance is already running and holds the lock. Exit silently.
    Exit 0
}

Add-Content (Join-Path $WorkspaceDir "scripts\tray_entry.log") "Tray Icon loop initialized successfully at $(Get-Date)"

try {
    Add-Type -AssemblyName System.Windows.Forms -ErrorAction Stop
    Add-Type -AssemblyName System.Drawing -ErrorAction Stop

    $NotifyIcon = New-Object System.Windows.Forms.NotifyIcon

    # Load high-res jDroid-X application icon
    $icoPath = Join-Path $WorkspaceDir "assets\app.ico"
    $exePath = Join-Path $WorkspaceDir "jDroid-X-Desk.exe"
    if (Test-Path $icoPath) {
        try {
            $NotifyIcon.Icon = New-Object System.Drawing.Icon($icoPath)
        } catch {
            $NotifyIcon.Icon = [System.Drawing.SystemIcons]::Application
        }
    } elseif (Test-Path $exePath) {
        try {
            $NotifyIcon.Icon = [System.Drawing.Icon]::ExtractAssociatedIcon($exePath)
        } catch {
            $NotifyIcon.Icon = [System.Drawing.SystemIcons]::Application
        }
    } else {
        $NotifyIcon.Icon = [System.Drawing.SystemIcons]::Application
    }

    $NotifyIcon.Text = "jDroid-X Desk (desk.jdroid-x.com : HTTP 200)"
    $NotifyIcon.Visible = $True

    # Helper: Open Application in Standalone Desktop Window
    $OpenAppAction = {
        $appUrl = "http://localhost:7700/jdroid-x-desk/index.html"
        $edge86 = "$env:ProgramFiles(x86)\Microsoft\Edge\Application\msedge.exe"
        $edge64 = "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
        $chrome64 = "$env:ProgramFiles\Google\Chrome\Application\chrome.exe"
        $chrome86 = "$env:ProgramFiles(x86)\Google\Chrome\Application\chrome.exe"

        if (Test-Path $edge86) {
            Start-Process $edge86 -ArgumentList "--app=$appUrl"
        } elseif (Test-Path $edge64) {
            Start-Process $edge64 -ArgumentList "--app=$appUrl"
        } elseif (Test-Path $chrome64) {
            Start-Process $chrome64 -ArgumentList "--app=$appUrl"
        } elseif (Test-Path $chrome86) {
            Start-Process $chrome86 -ArgumentList "--app=$appUrl"
        } else {
            Start-Process $appUrl
        }
    }

    # Left-Click / Double-Click opens the desktop window
    $NotifyIcon.Add_DoubleClick($OpenAppAction)
    $NotifyIcon.Add_Click({
        param($sender, $e)
        if ($e.Button -eq [System.Windows.Forms.MouseButtons]::Left) {
            & $OpenAppAction
        }
    })

    # Context Menu (Right Click)
    $ContextMenu = New-Object System.Windows.Forms.ContextMenu

    # Title Banner (Disabled)
    $HeaderItem = New-Object System.Windows.Forms.MenuItem
    $HeaderItem.Text = "jDroid-X Desk • Online (Port 7700)"
    $HeaderItem.Enabled = $False
    $ContextMenu.MenuItems.Add($HeaderItem) | Out-Null

    $Sep0 = New-Object System.Windows.Forms.MenuItem("-")
    $ContextMenu.MenuItems.Add($Sep0) | Out-Null

    # Open Console
    $OpenItem = New-Object System.Windows.Forms.MenuItem
    $OpenItem.Text = "Open jDroid-X Desk"
    $OpenItem.DefaultItem = $True
    $OpenItem.Add_Click($OpenAppAction)
    $ContextMenu.MenuItems.Add($OpenItem) | Out-Null

    # Copy Desk ID
    $CopyIdItem = New-Object System.Windows.Forms.MenuItem
    $deskId = "381-422-623"
    $idFile = Join-Path $WorkspaceDir "local_desk_identity.json"
    if (Test-Path $idFile) {
        try {
            $idJson = Get-Content $idFile -Raw | ConvertFrom-Json
            if ($idJson.deskId) { $deskId = $idJson.deskId }
        } catch {}
    }
    $CopyIdItem.Text = "Copy Desk ID ($deskId)"
    $CopyIdItem.Add_Click({
        [System.Windows.Forms.Clipboard]::SetText($deskId)
        $NotifyIcon.ShowBalloonTip(2000, "Desk ID Copied", "Your Desk ID $deskId copied to clipboard.", [System.Windows.Forms.ToolTipIcon]::Info)
    })
    $ContextMenu.MenuItems.Add($CopyIdItem) | Out-Null

    # Copy Public URL
    $CopyUrlItem = New-Object System.Windows.Forms.MenuItem
    $CopyUrlItem.Text = "Copy Public URL (desk.jdroid-x.com)"
    $CopyUrlItem.Add_Click({
        [System.Windows.Forms.Clipboard]::SetText("https://desk.jdroid-x.com")
        $NotifyIcon.ShowBalloonTip(2000, "Public URL Copied", "https://desk.jdroid-x.com copied to clipboard.", [System.Windows.Forms.ToolTipIcon]::Info)
    })
    $ContextMenu.MenuItems.Add($CopyUrlItem) | Out-Null

    $Sep1 = New-Object System.Windows.Forms.MenuItem("-")
    $ContextMenu.MenuItems.Add($Sep1) | Out-Null

    # Restart Services
    $RestartItem = New-Object System.Windows.Forms.MenuItem
    $RestartItem.Text = "Restart All Services"
    $RestartItem.Add_Click({
        $psPath = Join-Path $WorkspaceDir "scripts\run-services.ps1"
        if (Test-Path $psPath) {
            Start-Process "powershell.exe" -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", $psPath, "-Restart") -WindowStyle Hidden
            $NotifyIcon.ShowBalloonTip(2000, "jDroid-X Services", "Services are restarting in the background...", [System.Windows.Forms.ToolTipIcon]::Info)
        }
    })
    $ContextMenu.MenuItems.Add($RestartItem) | Out-Null

    # Autostart on Windows Boot (Unattended Access Host)
    $regRunPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
    $regRunName = "jDroid-X Desk"
    $psPath = Join-Path $WorkspaceDir "scripts\run-services.ps1"
    $runCmd = "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$psPath`" -Silent"

    $AutoStartItem = New-Object System.Windows.Forms.MenuItem
    $isAutoStartOn = $False
    try {
        $existingRun = (Get-ItemProperty -Path $regRunPath -Name $regRunName -ErrorAction SilentlyContinue).$regRunName
        if ($existingRun) { $isAutoStartOn = $True }
    } catch {}

    $AutoStartItem.Text = "Start with Windows (24/7 Host)"
    $AutoStartItem.Checked = $isAutoStartOn
    $AutoStartItem.Add_Click({
        try {
            $existingRun = (Get-ItemProperty -Path $regRunPath -Name $regRunName -ErrorAction SilentlyContinue).$regRunName
            if ($existingRun) {
                Remove-ItemProperty -Path $regRunPath -Name $regRunName -ErrorAction SilentlyContinue
                $AutoStartItem.Checked = $False
                $NotifyIcon.ShowBalloonTip(2000, "Autostart Disabled", "jDroid-X Desk will not launch automatically on Windows boot.", [System.Windows.Forms.ToolTipIcon]::Info)
            } else {
                Set-ItemProperty -Path $regRunPath -Name $regRunName -Value $runCmd -Type String
                $AutoStartItem.Checked = $True
                $NotifyIcon.ShowBalloonTip(2000, "Autostart Enabled", "jDroid-X Desk will start silently on Windows boot.", [System.Windows.Forms.ToolTipIcon]::Info)
            }
        } catch {
            $NotifyIcon.ShowBalloonTip(2000, "Autostart Notice", "Registry update: $_", [System.Windows.Forms.ToolTipIcon]::Warning)
        }
    })
    $ContextMenu.MenuItems.Add($AutoStartItem) | Out-Null

    # Stop & Exit
    $ExitItem = New-Object System.Windows.Forms.MenuItem
    $ExitItem.Text = "Stop All Services && Exit"
    $ExitItem.Add_Click({
        # Stop node gateway on 7700
        try {
            $portProcs = Get-NetTCPConnection -LocalPort 7700 -ErrorAction SilentlyContinue | Select-Object -ExpandProperty OwningProcess -Unique
            foreach ($p in $portProcs) { Stop-Process -Id $p -Force -ErrorAction SilentlyContinue }
        } catch {}

        # Stop cloudflared
        try {
            Stop-Process -Name "cloudflared" -Force -ErrorAction SilentlyContinue
        } catch {}

        $NotifyIcon.Visible = $False
        if ($lockStream) { $lockStream.Close(); $lockStream.Dispose() }
        if ($appContext) { $appContext.ExitThread() }
        [System.Windows.Forms.Application]::Exit()
        Exit 0
    })
    $ContextMenu.MenuItems.Add($ExitItem) | Out-Null

    $NotifyIcon.ContextMenu = $ContextMenu

    # Show brief startup balloon
    $NotifyIcon.ShowBalloonTip(3000, "jDroid-X Desk Active", "Running silently in background. Click to open.", [System.Windows.Forms.ToolTipIcon]::Info)

    # Note: Process supervision is unified in server.js ProcessSupervisor (no duplicate tray watchdog)

    # Message Loop with Dedicated Application Context (Keeps alive indefinitely)
    $appContext = New-Object System.Windows.Forms.ApplicationContext
    [System.Windows.Forms.Application]::Run($appContext)

} catch {
    $_ | Out-File (Join-Path $WorkspaceDir "scripts\tray_err.log")
    Exit 0
} finally {
    if ($lockStream) {
        $lockStream.Close()
        $lockStream.Dispose()
    }
}
