#requires -Version 7
param([switch]$TestOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$app = Join-Path $root 'App'
$trial = Join-Path $root 'Windowless'
$backup = Join-Path $root ('Previous-' + [guid]::NewGuid())
$existing = Test-Path -LiteralPath $app
if ($existing -and !(Test-Path -LiteralPath "$app\tools\Display.ps1")) {throw "既存フォルダーを確認してください。 $app"}
if (Get-Process ffxiv_dx11,XIVLauncher,xh,XIVHeadless.Preview -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith("$root\",[StringComparison]::OrdinalIgnoreCase) }) {
    throw 'インストール版のゲーム、ランチャー、地図、プレビューを終了してください。'
}
function Find-Game {
    $pf = [Environment]::GetFolderPath('ProgramFilesX86')
    $steam = Get-ItemPropertyValue 'HKCU:\Software\Valve\Steam' SteamPath -ErrorAction SilentlyContinue
    $paths = @("$pf\SquareEnix\FINAL FANTASY XIV - A Realm Reborn",
               "$pf\Steam\steamapps\common\FINAL FANTASY XIV Online")
    if ($steam) { $paths += "$steam\steamapps\common\FINAL FANTASY XIV Online" }
    foreach ($path in $paths) {
        if ((Test-Path -LiteralPath "$path\game\ffxiv_dx11.exe") -and (Test-Path -LiteralPath "$path\boot")) {return $path}
    }
    if ($TestOnly) {throw 'No default game installation found.'}
    Add-Type -AssemblyName System.Windows.Forms
    $picker = [Windows.Forms.FolderBrowserDialog]::new()
    $picker.Description = 'FF14 のインストール先を選択してください（boot と game があるフォルダー）'
    $picker.UseDescriptionForTitle = $true
    try {
        if ($picker.ShowDialog() -ne 'OK') {throw 'キャンセルしました。'}
        $path = $picker.SelectedPath
        if (Test-Path -LiteralPath "$path\ffxiv_dx11.exe") {return Split-Path $path}
        return $path
    } finally { $picker.Dispose() }
}
$fresh = !(Test-Path -LiteralPath $trial)
if ($fresh) { $game = Find-Game; Write-Host "FF14  $game" }
elseif (!(Test-Path -LiteralPath "$trial\trial.json")) {throw "既存の設定を確認してください。 $trial"}
if ($existing) { [IO.Directory]::Move($app,$backup) }
$moved = $false
try {
    [IO.Directory]::Move("$PSScriptRoot\App",$app)
    $moved = $true
    @{Trial=$trial} | ConvertTo-Json | Set-Content -LiteralPath "$app\installation.json" -Encoding utf8NoBOM
    if ($fresh) {
        & "$app\tools\New-Trial.ps1" -Windowless -GameRoot $game -Trial $trial -McpDll ''
    } else {
        & "$app\tools\Update-TrialRenderer.ps1" -Trial $trial
    }
    & "$app\tools\Display.ps1" -ValidateOnly
} catch {
    if ($fresh -and (Test-Path -LiteralPath $trial)) {
        [IO.Directory]::Move($trial,"$root\Incomplete-$([guid]::NewGuid())")
    }
    if ($moved) { [IO.Directory]::Move($app,"$PSScriptRoot\App") }
    if ($existing) { [IO.Directory]::Move($backup,$app) }
    throw
}
$menu = if ($TestOnly) {"$root\TestMenu"} else {Join-Path ([Environment]::GetFolderPath('Programs')) 'XIVHeadless'}
$null = [IO.Directory]::CreateDirectory($menu)
$shell = New-Object -ComObject WScript.Shell
foreach ($name in 'XIVHeadless','Preview','Observe') {
    $link = $shell.CreateShortcut("$menu\XIVHeadless$(if ($name -ne 'XIVHeadless') {" $name"}).lnk")
    $link.TargetPath = "$app\$name.cmd"
    $link.WorkingDirectory = $app
    $link.Save()
}
Write-Host 'スタートメニューの XIVHeadless から起動できます。通常のゲームとランチャーを終了してからお使いください。'
