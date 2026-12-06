@echo off
TITLE jDroid-X-Desk Stage 5 Full-Stack Verification Suite
cd /d "%~dp0.."

echo [1/3] Compiling Native C# Solution (jDroid-X-Desk.exe)...
call scripts\test_compile.bat
IF %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Native compilation failed.
    exit /b 1
)

echo [2/3] Executing Native C# Smoke Test (jDroid-X-Desk.exe --test)...
jDroid-X-Desk.exe --test

echo [3/3] Running Full-Stack Automated Verification (Node.js Gateway + Native Suite)...
node test.js
IF %ERRORLEVEL% EQU 0 (
    ECHO [SUCCESS] All verification tests passed.
) ELSE (
    ECHO [ERROR] Verification suite detected failures.
)
