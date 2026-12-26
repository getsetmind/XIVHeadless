@echo off
setlocal
cd /d "%~dp0.."
echo WARP trial. After entering the world, press Ctrl+C here to restore rendering.
pwsh.exe -NoProfile -File "%~dp0..\tools\Play.ps1" -Mode Warp -Hold
if errorlevel 1 (
    pause
    exit /b 1
)
