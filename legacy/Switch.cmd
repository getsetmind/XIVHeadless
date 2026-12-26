@echo off
setlocal
cd /d "%~dp0.."
pwsh.exe -NoProfile -File "%~dp0..\tools\Start-Switch.ps1"
if errorlevel 1 (
    pause
    exit /b 1
)
