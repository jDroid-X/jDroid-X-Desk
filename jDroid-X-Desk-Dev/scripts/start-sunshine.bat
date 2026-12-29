@echo off
if exist "%ProgramFiles%\LizardByte\Sunshine\sunshine.exe" (
    start "" "%ProgramFiles%\LizardByte\Sunshine\sunshine.exe"
) else (
    start https://localhost:47990
)
exit /b 0
