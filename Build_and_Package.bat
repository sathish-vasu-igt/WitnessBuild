@echo off
REM ============================================================
REM   WitnessBuild - One-click build + package for distribution
REM   Produces:  publish\WitnessBuild_for_test\          (folder)
REM              publish\WitnessBuild_for_test.zip       (zip to share)
REM ============================================================
setlocal EnableDelayedExpansion
title WitnessBuild - Build ^& Package
color 0A

pushd "%~dp0"

set "MSBUILD=C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe"
set "CONFIG=Debug"
set "TFM=net8.0-windows10.0.19041.0"
set "BUILD_OUT=bin\%CONFIG%\%TFM%"
set "STAGE=publish\WitnessBuild_for_test"
set "ZIP=publish\WitnessBuild_for_test.zip"

if not exist "%MSBUILD%" (
    echo [ERROR] MSBuild not found at:
    echo         %MSBUILD%
    echo Edit this script and set MSBUILD to your Visual Studio 2022 path.
    pause
    exit /b 1
)

echo.
echo === [1/4] Building %CONFIG% configuration ===
echo.
REM Clear the obj cache - prior Publish attempts can pin RID-specific targets
REM that fail to restore behind the corporate NuGet proxy.
if exist "obj" rmdir /s /q "obj"

REM Restore + Build with empty RuntimeIdentifier (framework-dependent) so the
REM build does NOT request Microsoft.*.App.Runtime.win-x64 packages.
"%MSBUILD%" WitnessBuild.csproj /t:Restore /p:Configuration=%CONFIG% /p:RuntimeIdentifier= /v:minimal /nologo
if errorlevel 1 (
    echo.
    echo [ERROR] NuGet restore failed. See messages above.
    popd
    pause
    exit /b 2
)
"%MSBUILD%" WitnessBuild.csproj /t:Build /p:Configuration=%CONFIG% /p:RuntimeIdentifier= /v:minimal /nologo
if errorlevel 1 (
    echo.
    echo [ERROR] Build failed. See messages above.
    popd
    pause
    exit /b 2
)

if not exist "%BUILD_OUT%\WitnessBuild.exe" (
    echo [ERROR] Build succeeded but WitnessBuild.exe not found in:
    echo         %BUILD_OUT%
    popd
    pause
    exit /b 3
)

echo.
echo === [2/4] Staging redistributable folder ===
echo.
if exist "%STAGE%" rmdir /s /q "%STAGE%"
if exist "%ZIP%"   del /q "%ZIP%"
if not exist "publish" mkdir "publish"
xcopy "%BUILD_OUT%" "%STAGE%\" /E /I /Y /Q >nul
if errorlevel 1 (
    echo [ERROR] Copy failed.
    popd
    pause
    exit /b 4
)

REM Strip *.pdb (debug symbols not needed by recipient)
for /r "%STAGE%" %%F in (*.pdb) do del /q "%%F" 2>nul

REM Include the launcher / runtime installer next to the exe
if exist "Install_and_Run.bat" copy /y "Install_and_Run.bat" "%STAGE%\Install_and_Run.bat" >nul

REM Drop a short README for the recipient
> "%STAGE%\READ_ME_FIRST.txt" (
echo WitnessBuild - Test Build
echo =========================
echo.
echo HOW TO RUN:
echo   1. Unzip the whole folder to e.g. C:\WitnessBuild
echo   2. Double-click  Install_and_Run.bat
echo      ^( it will check for .NET 8 Desktop Runtime,
echo        offer to download + install it if missing,
echo        then start WitnessBuild.exe ^)
echo.
echo REQUIREMENTS:
echo   - Windows 10 build 19041 or later, 64-bit
echo   - Microsoft PowerPoint ^(Office 2016+ recommended^)
echo   - .NET 8 Desktop Runtime ^(installer offers to fetch this for you^)
echo   - Internet access on first run if runtime not yet installed
echo.
echo MANUAL .NET INSTALL ^(if Install_and_Run.bat cannot reach the internet^):
echo   https://dotnet.microsoft.com/download/dotnet/8.0
echo   -^> "Desktop Runtime 8.0.x - Windows x64 Installer"
echo.
echo NOTES:
echo   - Windows SmartScreen may warn "unrecognized publisher" on first launch.
echo     Click "More info" -^> "Run anyway".
echo   - Configure Jenkins URL, credentials and Linux host on first launch
echo     ^(Settings UI auto-saves to appsettings.json^).
echo   - Logs / evidence are written to the folder set in appsettings.json
echo     under "sysdev_dir\runs\^<timestamp^>\".
)

echo.
echo === [3/4] Creating zip archive ===
echo.
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
    "Add-Type -AssemblyName System.IO.Compression.FileSystem; [System.IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path '%STAGE%').Path, (Join-Path (Resolve-Path 'publish').Path 'WitnessBuild_for_test.zip'))"
if errorlevel 1 (
    echo [ERROR] Zip creation failed.
    popd
    pause
    exit /b 5
)

echo.
echo === [4/4] Done ===
echo.
for %%I in ("%ZIP%")   do set "ZIP_BYTES=%%~zI"
set /a ZIP_MB=%ZIP_BYTES%/1024/1024
echo Folder : %CD%\%STAGE%
echo Zip    : %CD%\%ZIP%   (~%ZIP_MB% MB)
echo.
echo Share the zip with your tester. They run "Install_and_Run.bat" inside it.
echo.
popd
pause
exit /b 0
