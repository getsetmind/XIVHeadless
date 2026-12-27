#requires -Version 7
param([switch]$TestOnly)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/App/tools/Language.ps1"
$root = Split-Path $PSScriptRoot
$app = Join-Path $root 'App'
$trial = Join-Path $root 'Windowless'
$backup = Join-Path $root ('Previous-' + [guid]::NewGuid())
$existing = Test-Path -LiteralPath $app
if ($existing -and !(Test-Path -LiteralPath "$app\tools\Display.ps1")) {throw (Get-XhText "既存フォルダーを確認してください。 $app" "Check the existing folder at $app" "请检查现有文件夹 $app")}
if (Get-Process ffxiv_dx11,XIVLauncher,xh,XIVHeadless.Preview -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith("$root\",[StringComparison]::OrdinalIgnoreCase) }) {
    throw (Get-XhText 'インストール版のゲーム、ランチャー、地図、プレビューを終了してください。' "Close the installed game, launcher, observer and preview." "请关闭已安装的游戏、启动器、监控和预览程序。")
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
    $picker.Description = (Get-XhText 'FF14 のインストール先を選択してください（boot と game があるフォルダー）' "Choose the FFXIV folder containing boot and game." "请选择包含 boot 和 game 的游戏目录。")
    $picker.UseDescriptionForTitle = $true
    try {
        if ($picker.ShowDialog() -ne 'OK') {throw (Get-XhText 'キャンセルしました。' "Canceled." "已取消。")}
        $path = $picker.SelectedPath
        if (Test-Path -LiteralPath "$path\ffxiv_dx11.exe") {return Split-Path $path}
        return $path
    } finally { $picker.Dispose() }
}
$fresh = !(Test-Path -LiteralPath $trial)
if ($fresh) { $game = Find-Game; Write-Host "FF14  $game" }
elseif (!(Test-Path -LiteralPath "$trial\trial.json")) {throw (Get-XhText "既存の設定を確認してください。 $trial" "Check the existing profile at $trial" "请检查现有配置 $trial")}
# Prepare the launcher in staging. A failed download must not displace a working installation.
$stage = Join-Path $PSScriptRoot App
$installed = "$env:LOCALAPPDATA\XIVLauncher\current"
$compatible = $false
if (Test-Path -LiteralPath "$installed/XIVLauncher.exe") {
    try { $compatible = (& "$stage/tools/Test-LauncherSupport.ps1" -Directory $installed).CanRequestNoWait }
    catch { Write-Verbose "Cannot use the installed launcher: $_" }
}
if (!$compatible) {
    Write-Host (Get-XhText "XIVLauncher を本家ソースからビルドしています。数分かかります。" "Building XIVLauncher from upstream source. This may take a few minutes." "正在从上游源码构建 XIVLauncher，可能需要几分钟。")
    $log = Join-Path $root launcher-build.log
    try { & "$stage/build/Build-SurfaceLauncher.ps1" 1> $log }
    catch { throw "XIVLauncher build failed ($log). $_" }
    $local = & "$stage/tools/Test-LauncherSupport.ps1" -Directory "$stage/artifacts/SurfaceLauncher"
    if (!$local.CanRequestNoWait) { throw "Built launcher lacks --no-wait support." }
}
if ($existing) { [IO.Directory]::Move($app,$backup) }
$moved = $false
try {
    [IO.Directory]::Move("$PSScriptRoot\App",$app)
    $moved = $true
    @{Trial=$trial; UseInstalledLauncher=[bool]$compatible} | ConvertTo-Json | Set-Content -LiteralPath "$app\installation.json" -Encoding utf8NoBOM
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
Write-Host (Get-XhText 'スタートメニューの XIVHeadless から起動できます。通常のゲームとランチャーを終了してからお使いください。' "Close the game and launcher, then open XIVHeadless from Start." "请关闭游戏和启动器，然后从开始菜单打开 XIVHeadless。")
