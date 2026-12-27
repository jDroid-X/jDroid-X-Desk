@echo off
:: Canonical single-instance Mini Desk launcher
cd /d "%~dp0"
if exist "%~dp0jDroid-X-Desk.exe" (
    start "" "%~dp0jDroid-X-Desk.exe" --mini %*
) else (
    powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0DeskBridge\scripts\run-services.ps1" %*
)
exit /b 0
