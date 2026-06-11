@echo off
REM ============================================================
REM   WitnessBuild - Install .NET 8 Desktop Runtime (if needed)
REM                  and launch the application
REM ============================================================
setlocal EnableDelayedExpansion
title WitnessBuild Launcher
color 0B

set "APP_DIR=%~dp0"
set "APP_EXE=%APP_DIR%WitnessBuild.exe"

if not exist "%APP_EXE%" (
    echo [ERROR] WitnessBuild.exe not found in:
    echo         %APP_DIR%
    echo Make sure you unzipped the whole folder before running this.
    pause
    exit /b 1
)

echo.
echo === Checking for .NET 8 Desktop Runtime (x64) ===
echo.

REM ---- Probe: is the Microsoft.WindowsDesktop.App 8.x runtime installed? ----
set "DOTNET_OK="
where dotnet >nul 2>&1
if %ERRORLEVEL%==0 (
    for /f "delims=" %%L in ('dotnet --list-runtimes 2^>nul ^| findstr /R /C:"Microsoft.WindowsDesktop.App 8\."') do (
        set "DOTNET_OK=1"
    )
)

if defined DOTNET_OK (
    echo [OK] .NET 8 Desktop Runtime is installed.
    goto :launch
)

echo [MISSING] .NET 8 Desktop Runtime ^(x64^) was not detected.
echo.
echo This application needs the Microsoft .NET 8 Desktop Runtime to run.
echo It is a free download from Microsoft, about 55 MB.
echo Source: https://dotnet.microsoft.com/download/dotnet/8.0
echo.
set /p ANSWER=Download and install it now? [Y/N]: 
if /i not "%ANSWER%"=="Y" (
    echo.
    echo Skipping install. The application will not run without the runtime.
    pause
    exit /b 2
)

REM ---- Download installer ----
set "DL_URL=https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe"
set "DL_FILE=%TEMP%\windowsdesktop-runtime-8.0-win-x64.exe"

echo.
echo Downloading from: %DL_URL%
echo Saving to       : %DL_FILE%
echo.

powershell -NoProfile -ExecutionPolicy Bypass -Command ^
    "$ProgressPreference='Continue'; try { Invoke-WebRequest -Uri '%DL_URL%' -OutFile '%DL_FILE%' -UseBasicParsing; exit 0 } catch { Write-Host $_.Exception.Message -ForegroundColor Red; exit 1 }"

if not exist "%DL_FILE%" (
    echo [ERROR] Download failed. Check your internet connection / proxy.
    echo You can download manually from:
    echo   https://dotnet.microsoft.com/download/dotnet/8.0
    pause
    exit /b 3
)

echo.
echo === Running installer ^(may prompt for admin / UAC^) ===
echo.
"%DL_FILE%" /install /passive /norestart
set "RC=%ERRORLEVEL%"

del /q "%DL_FILE%" 2>nul

if not "%RC%"=="0" if not "%RC%"=="3010" (
    echo [ERROR] Installer exited with code %RC%.
    echo If it says "another version is already installed" you can ignore it.
    pause
)

REM ---- Re-check ----
set "DOTNET_OK="
for /f "delims=" %%L in ('dotnet --list-runtimes 2^>nul ^| findstr /R /C:"Microsoft.WindowsDesktop.App 8\."') do (
    set "DOTNET_OK=1"
)
if not defined DOTNET_OK (
    echo [WARN] Runtime still not detected. A reboot or new shell may be required.
    echo Trying to launch anyway...
)

:launch
echo.
echo === Starting WitnessBuild ===
echo.
start "" "%APP_EXE%"
exit /b 0
