@echo off
setlocal
cd /d "%~dp0.."
echo Opens the test launcher for manual setup. Re-check auto-login at your next sign-in.
pwsh.exe -NoProfile -File "%~dp0..\tools\Start-Switch.ps1" -ManualLogin
if errorlevel 1 (
    pause
    exit /b 1
)
