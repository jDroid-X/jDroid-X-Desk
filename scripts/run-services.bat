@echo off
:: jDroid-X Silent Background Service Launcher
cd /d "%~dp0.."
powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0run-services.ps1" %*
exit /b 0
