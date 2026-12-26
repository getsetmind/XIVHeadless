#requires -Version 7
[CmdletBinding()]
param(
    [ValidateSet('launcher','preview')][string]$Mode = 'launcher',
    [string]$Trial,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Language.ps1"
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
    if ($game.Count -ne 1) {throw (Get-XhText 'XIVHeadless.cmd の切替モードでゲームを起動してください。' "Start XIVHeadless in Switchable mode first." "请先以可切换模式启动 XIVHeadless。")}
    & $viewer $game[0].Id
    exit $LASTEXITCODE
}
if (!$ValidateOnly) {
    if (Get-Process -Name ffxiv_dx11,XIVLauncher -ErrorAction SilentlyContinue) {throw (Get-XhText 'ゲームとランチャーを終了してから実行してください。' "Close the game and launcher first." "请先关闭游戏和启动器。")}
    & "$PSScriptRoot/Update-TrialRenderer.ps1" -Trial $Trial
}
& "$PSScriptRoot/Start-Trial.ps1" -Mode Warp -Trial $Trial -Display $Mode -ValidateOnly:$ValidateOnly
