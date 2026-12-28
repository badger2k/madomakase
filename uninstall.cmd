@echo off
rem Double-click (or run) to remove it again.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0uninstall.ps1" %*
set code=%errorlevel%
echo.
pause
exit /b %code%
