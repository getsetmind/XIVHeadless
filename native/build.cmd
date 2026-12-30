@echo off
setlocal
cd /d "%~dp0"
if not defined VSCMD_VER (
  for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSROOT=%%i"
)
if not defined VSCMD_VER call "%VSROOT%\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64
if errorlevel 1 exit /b 1
if not exist out mkdir out
set "FLAGS=/nologo /std:c++20 /EHsc /W4 /WX /O2 /Fo:out\"
cl %FLAGS% /Fe:out\composition.exe probes\composition.cpp d3d11.lib dxgi.lib
if errorlevel 1 exit /b 1
cl %FLAGS% /Fe:out\caps.exe probes\caps.cpp d3d11.lib dxgi.lib
if errorlevel 1 exit /b 1
cl %FLAGS% /Iprotocol /Irenderer /Fe:out\probe.exe probes\probe.cpp d3d11.lib dxgi.lib d3dcompiler.lib user32.lib
if errorlevel 1 exit /b 1
cl %FLAGS% /Iprotocol /Fe:out\XIVHeadless.Session.exe session\session.cpp user32.lib gdi32.lib
exit /b %errorlevel%
