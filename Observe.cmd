@echo off
setlocal
cd /d "%~dp0"
echo Open http://127.0.0.1:17351/ in your browser. Press Ctrl+C to stop.
call xh.cmd serve-all
if errorlevel 1 pause
