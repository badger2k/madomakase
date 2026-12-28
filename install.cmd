@echo off
rem Double-click (or run) to install. Uses the built-in Windows PowerShell so it works on a fresh PC.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
set code=%errorlevel%
if not "%code%"=="0" (
    echo.
    pause
)
exit /b %code%
