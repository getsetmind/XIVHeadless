@echo off
setlocal
cd /d "%~dp0.."
echo Experimental WARP composition. Sign in manually. There will be no game window.
echo Ctrl+C resumes rendering only. To request game exit, run ExitWindowless.cmd.
pwsh.exe -NoProfile -File "%~dp0..\tools\Play.ps1" -Windowless -Hold
if errorlevel 1 (
    pause
    exit /b 1
)
