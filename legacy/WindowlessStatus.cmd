@echo off
setlocal
cd /d "%~dp0.."
pwsh.exe -NoProfile -File "%~dp0..\tools\Windowless.ps1" -Action Status
pause
