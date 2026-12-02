@echo off
rem Double-click this to check the PC side. No phone needed.
setlocal

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0selftest.ps1" %*
set EXITCODE=%ERRORLEVEL%

echo.
pause
exit /b %EXITCODE%
