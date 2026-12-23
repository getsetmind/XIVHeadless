@echo off
setlocal
cd /d "%~dp0"
if not defined VSCMD_VER (
  for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSROOT=%%i"
)
if not defined VSCMD_VER call "%VSROOT%\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64
if errorlevel 1 exit /b 1
if not exist out mkdir out
cl /nologo /std:c++20 /EHsc /W4 /WX /O2 /Fo:out\ /Fe:out\composition.exe composition.cpp d3d11.lib dxgi.lib
if errorlevel 1 exit /b 1
cl /nologo /std:c++20 /EHsc /W4 /WX /O2 /Fo:out\ /Fe:out\caps.exe caps.cpp d3d11.lib dxgi.lib
if errorlevel 1 exit /b 1
cl /nologo /std:c++20 /EHsc /W4 /WX /O2 /Fo:out\ /Fe:out\probe.exe probe.cpp d3d11.lib dxgi.lib d3dcompiler.lib user32.lib
exit /b %errorlevel%
