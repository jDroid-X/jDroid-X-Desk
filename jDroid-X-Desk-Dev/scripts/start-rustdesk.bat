@echo off
if exist "%ProgramFiles%\RustDesk\rustdesk.exe" (
    start "" "%ProgramFiles%\RustDesk\rustdesk.exe"
) else (
    start https://rustdesk.com
)
exit /b 0
