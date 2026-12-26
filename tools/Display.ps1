#requires -Version 7
[CmdletBinding()]
param(
    [ValidateSet('launcher','preview')][string]$Mode = 'launcher',
    [string]$Trial,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
if (!$Trial) {
    $config = Join-Path (Split-Path $PSScriptRoot) installation.json
    $Trial = if (Test-Path -LiteralPath $config) {
        (Get-Content -LiteralPath $config -Raw | ConvertFrom-Json).Trial
    } else { "$env:LOCALAPPDATA\XIVHeadless\Windowless" }
}
$Trial = (Resolve-Path -LiteralPath $Trial).Path
$meta = Get-Content -LiteralPath "$Trial/trial.json" -Raw | ConvertFrom-Json
if (!$meta.Windowless) { throw 'Windowless profile required.' }
$viewer = "$PSScriptRoot/../artifacts/SurfaceTrial/Preview/XIVHeadless.Preview.exe"
if (!(Test-Path -LiteralPath $viewer)) {throw 'Build the preview with build/Build-Windowless.ps1 first.'}
if ($Mode -eq 'preview') {
    if ($ValidateOnly) {return}
    $game = @(Get-Process -Name ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq "$Trial\Client\game\ffxiv_dx11.exe")
    if ($game.Count -ne 1) {throw 'XIVHeadless.cmd の切替モードでゲームを起動してください。'}
    & $viewer $game[0].Id
    exit $LASTEXITCODE
}
if (!$ValidateOnly) {
    if (Get-Process -Name ffxiv_dx11,XIVLauncher -ErrorAction SilentlyContinue) {throw 'ゲームとランチャーを終了してから実行してください。'}
    & "$PSScriptRoot/Update-TrialRenderer.ps1" -Trial $Trial
}
& "$PSScriptRoot/Start-Trial.ps1" -Mode Warp -Trial $Trial -Display $Mode -ValidateOnly:$ValidateOnly
