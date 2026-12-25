@echo off
setlocal
pwsh.exe -NoProfile -File "%~dp0tools\Display.ps1" -Mode preview
if errorlevel 1 (
    pause
    exit /b 1
)
