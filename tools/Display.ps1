#requires -Version 7
[CmdletBinding()]
param(
    [ValidateSet('launcher','preview')][string]$Mode = 'launcher',
    [string]$Trial,
    [ValidateSet('switchable','fixed')][string]$Display,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Language.ps1"
. "$PSScriptRoot/DisplayMode.ps1"
$config = Join-Path (Split-Path $PSScriptRoot) installation.json
$installation = if (Test-Path -LiteralPath $config) { Get-Content -LiteralPath $config -Raw | ConvertFrom-Json }
if (!$Trial) { $Trial = $installation.Trial ?? "$env:LOCALAPPDATA\XIVHeadless\Windowless" }
$Trial = (Resolve-Path -LiteralPath $Trial).Path
$meta = Get-Content -LiteralPath "$Trial/trial.json" -Raw | ConvertFrom-Json
if (!$meta.Windowless) { throw 'Windowless profile required.' }
if ($meta.Compact) {
    if ($Mode -ne 'launcher' -or ($Display -and $Display -ne 'fixed')) {
        throw 'Compact trials require fixed headless mode.'
    }
    $Display = 'fixed'
}
$viewer = "$PSScriptRoot/../artifacts/SurfaceTrial/Preview/XIVHeadless.Preview.exe"
if (!$meta.Compact -and !(Test-Path -LiteralPath $viewer)) {throw 'Build the preview with build/Build-Windowless.ps1 first.'}
if ($Mode -eq 'preview') {
    if ($ValidateOnly) {return}
    $game = @(Get-Process -Name ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq "$Trial\Client\game\ffxiv_dx11.exe")
    if ($game.Count -ne 1) {throw (Get-XhText 'XIVHeadless.cmd の切替モードでゲームを起動してください。' "Start XIVHeadless in Switchable mode first." "请先以可切换模式启动 XIVHeadless。")}
    & $viewer $game[0].Id
    exit $LASTEXITCODE
}
if (!$Display) {
    $Display = Get-DisplayMode $Trial
    if (!$ValidateOnly) {
        if (Get-Process -Name ffxiv_dx11,XIVLauncher -ErrorAction SilentlyContinue) {throw (Get-XhText 'ゲームとランチャーを終了してから実行してください。' "Close the game and launcher first." "请先关闭游戏和启动器。")}
        $Display = Select-DisplayMode $Display
        if (!$Display) {return}
    }
}
& "$PSScriptRoot/Start-Trial.ps1" -Mode Warp -Trial $Trial -Display $Display -UpdateRenderer -ValidateOnly:$ValidateOnly -InstalledLauncher:([bool]$installation.UseInstalledLauncher)
if (!$ValidateOnly) { Set-Content -LiteralPath "$Trial/display-mode.txt" -Value $Display -Encoding utf8NoBOM }
