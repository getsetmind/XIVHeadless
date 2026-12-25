@echo off
setlocal
set "cli=%~dp0src\Observer\bin\Release\net10.0-windows\xh.exe"
if not exist "%cli%" set "cli=%~dp0artifacts\SurfaceTrial\Observer\xh.exe"
if not exist "%cli%" (
    echo Build first: dotnet build "%~dp0XIVHeadless.slnx" -c Release
    exit /b 1
)
"%cli%" %*
exit /b %errorlevel%
