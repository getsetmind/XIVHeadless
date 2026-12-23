#requires -Version 7
[CmdletBinding()]
param([string]$Trial = "$env:LOCALAPPDATA\XIVHeadless\Trial")
$ErrorActionPreference = 'Stop'
$Trial = (Resolve-Path -LiteralPath $Trial).Path
$meta = Get-Content "$Trial/trial.json" -Raw | ConvertFrom-Json
if ($meta.Windowless) {
    $setup = (Resolve-Path "$PSScriptRoot/../artifacts/SurfaceTrial/Renderer/ReShade Setup.exe").Path
    $build = (Resolve-Path "$PSScriptRoot/../artifacts/SurfaceTrial/Renderer/ReShade64.dll").Path
} else {
    $setup = (Resolve-Path "$PSScriptRoot/../artifacts/ReShade/bin/AnyCPU/Release/ReShade Setup.exe").Path
    $build = (Resolve-Path "$PSScriptRoot/../artifacts/ReShade/bin/x64/Release/ReShade64.dll").Path
}
$exe = Join-Path $Trial 'Client\game\ffxiv_dx11.exe'
$installed = Join-Path $Trial 'Client\game\dxgi.dll'
if ($meta.GameRoot -eq "$Trial\Client" -or $meta.GameRoot -eq '' -or !(Test-Path "$Trial\Profile\dalamudConfig.json")) {
    throw 'Not a test client'
}
if (Get-Process -Name ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq $exe) {throw 'The trial is running'}
if ((Get-FileHash $installed).Hash -ne $meta.Renderer) {throw 'Test renderer has been modified'}
if ((Get-FileHash $build).Hash -eq $meta.Renderer) {Write-Host 'Test renderer already current'; return}
$p = Start-Process -FilePath $setup -ArgumentList @('--headless','--api','dxgi','--state','update',('"' + $exe + '"')) -PassThru -Wait -WindowStyle Hidden -WorkingDirectory $Trial -RedirectStandardOutput "$Trial\update.log" -RedirectStandardError "$Trial\update-errors.log"
if ($p.ExitCode -ne 0) {throw "Test update failed. Check $Trial\update.log"}
if ((Get-FileHash $installed).Hash -ne (Get-FileHash $build).Hash) {throw 'Renderer mismatch'}
$meta.Renderer = (Get-FileHash $installed).Hash
$meta | ConvertTo-Json | Set-Content -LiteralPath "$Trial/trial.json" -Encoding utf8NoBOM
'Updated the isolated test renderer.'
