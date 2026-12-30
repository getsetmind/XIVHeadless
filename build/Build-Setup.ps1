#requires -Version 7
[CmdletBinding()]
param([switch]$Windowless, [string]$RendererDirectory)
$ErrorActionPreference = 'Stop'
if ($RendererDirectory -and !$Windowless) {throw 'A separate renderer directory requires -Windowless.'}
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'artifacts'
$dir = if ($Windowless) { "$out/SurfaceBuild/ReShade" } else { "$out/ReShade" }
if (!(Test-Path -LiteralPath "$dir/bin/x64/Release/ReShade64.dll")) {throw 'Build the x64 renderer first'}
$win32 = (Resolve-Path -LiteralPath "$out/ReShade/bin/Win32/Release/ReShade32.dll").Path
if ($Windowless) {
    $null = New-Item -ItemType Directory -Force "$dir/bin/Win32/Release"
    Copy-Item -LiteralPath $win32 -Destination "$dir/bin/Win32/Release" -Force
}
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find 'MSBuild\Current\Bin\MSBuild.exe' | Select-Object -First 1
if (!$msbuild) {throw 'MSBuild required'}
$fx = "$out/net48/build/.NETFramework/v4.8"
if (!(Test-Path "$fx/mscorlib.dll")) {
    $zip = "$out/ref48.zip"
    Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/microsoft.netframework.referenceassemblies.net48/1.0.3/microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg' -OutFile $zip
    if ((Get-FileHash $zip).Hash -ne '8A7E348538E7EB91351696911689F49E3D4F63F8BAB517432BBE159B8B1104A2') {throw 'Unexpected reference archive'}
    Expand-Archive -Path $zip -DestinationPath "$out/net48" -Force
}
& $msbuild "$dir\setup\ReShade Setup.csproj" -nologo -t:Rebuild -v:minimal -p:Configuration=Release -p:Platform=AnyCPU "-p:SolutionDir=$dir\" -p:ImportDirectoryBuildProps=false "-p:CustomAfterMicrosoftCommonTargets=$out\net48\build\Microsoft.NETFramework.ReferenceAssemblies.net48.targets"
if ($LASTEXITCODE) {throw 'Setup build failed'}
if ($Windowless) {
    $dest = if ($RendererDirectory) { [IO.Path]::GetFullPath($RendererDirectory) } else { Join-Path $out 'SurfaceTrial/Renderer' }
    $null = New-Item -ItemType Directory -Force $dest
    foreach ($file in 'AnyCPU/Release/ReShade Setup.exe','x64/Release/ReShade64.dll') {
        Copy-Item -LiteralPath "$dir/bin/$file" -Destination $dest -Force
    }
}
Get-Item "$dir/bin/AnyCPU/Release/ReShade Setup.exe"
