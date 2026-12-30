#requires -Version 7
param(
    [switch]$TestOnly,
    [string]$GameRoot,
    [ValidateSet('Auto','Shared','Compact')][string]$DataMode = 'Auto'
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/App/tools/Language.ps1"
. "$PSScriptRoot/App/build/InstallData.ps1"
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
$plan = Get-DataPlan $trial $GameRoot $DataMode $TestOnly
if (!$plan) {exit 2}
$compact = $plan.Mode -eq 'Compact'
$pending = Join-Path $root 'compact-install.json'
$stage = Join-Path $PSScriptRoot App
if (!$plan.Existing -and $compact) {
    . "$stage/tools/CompactAssets.ps1"
    Assert-CompactLocation $trial
    $drive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($trial))
    if ($drive.DriveFormat -ne 'NTFS') {
        throw (Get-XhText '軽量版の保存先には NTFS が必要です。' 'Compact requires an NTFS destination.' '轻量版需要 NTFS 目标卷。')
    }
    Write-Host (Get-InstallSpace $drive)
    if (!$plan.Source -or $plan.Download) {
        . "$stage/build/Download.ps1"
        if (!$plan.Source) {
            $plan.Source = Select-DownloadLocation
            if (!$plan.Source) {exit 2}
            $plan.Download = $true
        }
        Save-CompactPlan $pending $plan
        $reader = Initialize-Download -Stage $stage -Source $plan.Source -TestOnly:$TestOnly
    }
}
Write-Host "FFXIV  $($plan.Mode)  $($plan.Source)"
# Prepare the launcher in staging. A failed download must not displace a working installation.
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
    @{Trial=$trial; UseInstalledLauncher=[bool]$compatible; DataMode=$plan.Mode} | ConvertTo-Json | Set-Content -LiteralPath "$app\installation.json" -Encoding utf8NoBOM
    if (!$plan.Existing) {
        $options = @{Windowless=$true; GameRoot=$plan.Source; Trial=$trial; Compact=$compact}
        if ($plan.Resume) {$options.Resume=$true} else {$options.McpDll=''}
        if ($plan.Download) {$options.PatchReader = $reader}
        if ($compact -and !$plan.Download) {Save-CompactPlan $pending $plan}
        & "$app\tools\New-Trial.ps1" @options
        & "$app\tools\Display.ps1" -ValidateOnly
    } else {
        & "$app\tools\Update-TrialRenderer.ps1" -Trial $trial -Validate {
            & "$app\tools\Display.ps1" -ValidateOnly
        }
    }
} catch {
    if (!$plan.Existing -and (Test-Path -LiteralPath $trial)) {
        if ($compact -and (Test-Path -LiteralPath "$trial/compact-progress.json") -and !(Test-Path -LiteralPath "$trial/trial.json")) {
            Write-Warning (Get-XhText '同じセットアップを再実行すると、軽量版の作成を再開します。' 'Run the same installer again to resume the compact copy.' '重新运行同一安装程序可继续创建轻量版。')
        } else {
            [IO.Directory]::Move($trial,"$root\Incomplete-$([guid]::NewGuid())")
            if (!$plan.Download) {[IO.File]::Delete($pending)}
        }
    }
    if ($moved) { [IO.Directory]::Move($app,"$PSScriptRoot\App") }
    if ($existing) { [IO.Directory]::Move($backup,$app) }
    throw
}
if ($compact) {[IO.File]::Delete($pending)}
if ($plan.Download) {
    try {Remove-DownloadWorkspace $plan.Source}
    catch {Write-Warning (Get-XhText "一時ファイルが残っています。 $_" "Temporary files remain. $_" "仍有临时文件。 $_")}
}
$menu = if ($TestOnly) {"$root\TestMenu"} else {Join-Path ([Environment]::GetFolderPath('Programs')) 'XIVHeadless'}
$null = [IO.Directory]::CreateDirectory($menu)
$shell = New-Object -ComObject WScript.Shell
$preview = Join-Path $menu 'XIVHeadless Preview.lnk'
if ($compact -and (Test-Path -LiteralPath $preview -PathType Leaf) -and
    $shell.CreateShortcut($preview).TargetPath -eq "$app\Preview.cmd") {
    [IO.File]::Delete($preview)
}
$shortcuts = if ($compact) {'XIVHeadless','Observe'} else {'XIVHeadless','Preview','Observe'}
foreach ($name in $shortcuts) {
    $link = $shell.CreateShortcut("$menu\XIVHeadless$(if ($name -ne 'XIVHeadless') {" $name"}).lnk")
    $link.TargetPath = "$app\$name.cmd"
    $link.WorkingDirectory = $app
    $link.Save()
}
Write-Host (Get-XhText 'スタートメニューの XIVHeadless から起動できます。通常のゲームとランチャーを終了してからお使いください。' "Close the game and launcher, then open XIVHeadless from Start." "请关闭游戏和启动器，然后从开始菜单打开 XIVHeadless。")
