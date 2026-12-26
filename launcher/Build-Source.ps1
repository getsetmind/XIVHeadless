#requires -Version 7
# From the extracted source archive, run ./launcher/Build-Source.ps1 on Windows x64 with .NET 10 SDK.
$ErrorActionPreference='Stop'
$root = Split-Path $PSScriptRoot
$options = @('-c','Release','--source','https://api.nuget.org/v3/index.json','--nologo',
    "-p:CustomAfterMicrosoftCommonTargets=$PSScriptRoot/SurfacePackages.targets",
    '-p:WarningsAsErrors=NU1903%3BNU1904','-p:XhDistribution=true')
Push-Location "$root/src"
try {
    dotnet build 'XIVLauncher.PatchInstaller/XIVLauncher.PatchInstaller.csproj' @options
    if ($LASTEXITCODE) {throw 'PatchInstaller failed'}
    dotnet publish 'XIVLauncher/XIVLauncher.csproj' @options -r win-x64 --self-contained -p:RuntimeFrameworkVersion=10.0.16 -o "$root/out"
    if ($LASTEXITCODE) {throw 'Launcher publish failed'}
} finally { Pop-Location }
