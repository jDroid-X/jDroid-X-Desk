@echo off
TITLE Stop jDroid-X-Desk Server
cd /d "%~dp0.."
ECHO Stopping jDroid-X-Desk background services on ports 7700, 8088, 12345...

FOR %%T IN (7700 8088 12345) DO (
    FOR /F "tokens=5" %%P IN ('netstat -aon ^| findstr :%%T ^| findstr LISTENING') DO (
        IF NOT "%%P"=="0" (
            ECHO Killing process on port %%T PID: %%P
            taskkill /F /PID %%P >nul 2>&1
        )
    )
)
taskkill /F /IM jDroid-X-Desk.exe >nul 2>&1

ECHO Stopping background System Tray icon...
powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object CommandLine -Match 'tray_icon.ps1' | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }" >nul 2>&1

ECHO Server and System Tray stopped successfully.
ping 127.0.0.1 -n 2 >nul
