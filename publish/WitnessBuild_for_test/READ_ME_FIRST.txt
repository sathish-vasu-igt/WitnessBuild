WitnessBuild - Test Build
=========================

HOW TO RUN:
  1. Unzip the whole folder to e.g. C:\WitnessBuild
  2. Double-click  Install_and_Run.bat
     ( it will check for .NET 8 Desktop Runtime,
       offer to download + install it if missing,
       then start WitnessBuild.exe )

REQUIREMENTS:
  - Windows 10 build 19041 or later, 64-bit
  - Microsoft PowerPoint (Office 2016+ recommended)
  - .NET 8 Desktop Runtime (installer offers to fetch this for you)
  - Internet access on first run if runtime not yet installed

MANUAL .NET INSTALL (if Install_and_Run.bat cannot reach the internet):
  https://dotnet.microsoft.com/download/dotnet/8.0
  -> "Desktop Runtime 8.0.x - Windows x64 Installer"

NOTES:
  - Windows SmartScreen may warn "unrecognized publisher" on first launch.
    Click "More info" -> "Run anyway".
  - Configure Jenkins URL, credentials and Linux host on first launch
    (Settings UI auto-saves to appsettings.json).
  - Logs / evidence are written to the folder set in appsettings.json
    under "sysdev_dir\runs\^<timestamp^>\".
