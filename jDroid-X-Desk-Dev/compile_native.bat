@echo off
setlocal
cd /d "%~dp0"

set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe

if not exist "%CSC%" (
    echo [ERROR] .NET Framework csc.exe compiler not found at %CSC%
    exit /b 1
)

:: Terminate running instance to prevent CS0016 file lock
taskkill /F /IM jDroid-X-Desk.exe >nul 2>&1

:: Auto-bump AssemblyVersion + version.json on production builds (set NO_BUMP=1 to skip)
if "%~1"=="" if not "%NO_BUMP%"=="1" if exist "%~dp0scripts\bump-version.ps1" (
    echo [0/3] Auto-bumping version in AssemblyInfo.cs and version.json...
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\bump-version.ps1" -Mode Bump
)

echo [1/3] Generating C# compiler arguments file...
(
    echo /target:winexe
    echo /platform:anycpu
    echo /optimize+
    echo /debug-
    echo /win32manifest:app.manifest
    echo /win32icon:assets\app.ico
    echo /r:System.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Web.Extensions.dll,System.Net.dll,System.Data.dll,System.Xml.dll,System.Core.dll
    echo /res:database.json,database.json
    echo /res:version.json,version.json
    echo /res:config\tier-features-registry.json,config.tier-features-registry.json
    echo /res:gateway\services\colab-relay-service.py,colab_relay_server.py
    echo /res:jDroid-X-Enterprise.cer,jDroid_X_Enterprise.cer
    echo /res:jDroid-X-Desk.exe.config,jDroid_X_Desk.exe.config
    echo /res:app.manifest,app.manifest
    echo /res:assets\app.ico,assets.app.ico
    echo /res:assets\jdroidxlogo_trans.png,assets.jdroidxlogo_trans.png
    echo /res:assets\jdroid-x-desk-presentation.png,assets.jdroid_x_desk_presentation.png
    echo /res:scripts\configure-smart-app-control.bat,configure_smart_app_control.bat
    echo /res:scripts\trust-root-cert.bat,trust_root_cert.bat
    echo /res:TRUST_ENTERPRISE_CERT_AS_ADMIN.bat,TRUST_ENTERPRISE_CERT_AS_ADMIN.bat
    if "%~1"=="" (
        echo /out:jDroid-X-Desk.exe
    ) else (
        echo /out:%~1
    )
) > native_compile.rsp

(
    for /R "Native" %%F in (*.cs) do (
        echo %%F
    )
) >> native_compile.rsp

echo [2/3] Compiling jDroid-X-Desk Modular Native Solution...
"%CSC%" @native_compile.rsp
set RESULT=%ERRORLEVEL%

del native_compile.rsp 2>nul

if %RESULT% EQU 0 (
    echo [SUCCESS] Compilation Succeeded.
    if exist "%~dp0scripts\sign-exe.ps1" (
        echo [3/3] Authenticode Signing ^& Integrity Whitelist...
        if "%~1"=="" (
            powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\sign-exe.ps1" -TargetExe "%~dp0jDroid-X-Desk.exe" -Force
            if exist "%~dp0scripts\bump-version.ps1" (
                powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\bump-version.ps1" -Mode Sync -TargetExe "%~dp0jDroid-X-Desk.exe"
            )
        ) else (
            powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\sign-exe.ps1" -TargetExe "%~dp0%~1" -Force
        )
    )
) else (
    echo [ERROR] Compilation Failed with error code %RESULT%
    if "%~1"=="" if not "%NO_BUMP%"=="1" if exist "%~dp0scripts\bump-version.ps1" (
        powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\bump-version.ps1" -Mode Rollback
    )
)

exit /b %RESULT%
