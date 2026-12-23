#requires -Version 7
[CmdletBinding()]
param([switch]$NoRestore, [switch]$ManagedOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dest = Join-Path $root 'artifacts/SurfaceTrial'
if (Get-Process -Name ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq "$env:LOCALAPPDATA\XIVHeadless\Windowless\Client\game\ffxiv_dx11.exe") {
    throw 'Exit the windowless trial before replacing its plugin.'
}
if (!$ManagedOnly) {
    if (!(Test-Path -LiteralPath "$root/artifacts/ReShade/bin/Win32/Release/ReShade32.dll")) {
        & "$PSScriptRoot/Build-Renderer.ps1" -Platform Win32
    }
    & "$PSScriptRoot/Build-Renderer.ps1" -Platform x64 -Windowless
    & "$PSScriptRoot/Build-Setup.ps1" -Windowless
    & "$root/native/build.cmd"
    if ($LASTEXITCODE) {throw 'Native probe build failed'}
}
$extra = @()
if ($NoRestore) { $extra += '--no-restore' }
if (!$ManagedOnly -and !$NoRestore) {
    dotnet restore "$root/tests/Graphics" --nologo
    if ($LASTEXITCODE) {throw 'Test component restore failed'}
}
foreach ($component in 'Plugin','Observer') {
    dotnet build "$root/src/$component" -c Release --nologo -o "$dest/$component" @extra
    if ($LASTEXITCODE) {throw "Failed to build $component"}
}
if (!(Test-Path -LiteralPath "$dest/Plugin/ECommons.dll")) {
    throw 'Character selection helper unavailable. Build XIVHeadless with ECommons first.'
}
if (!$ManagedOnly) { & "$PSScriptRoot/Test-Surface.ps1" -Exercise }
Write-Host "Windowless components built in $dest. No launcher or game was started."
