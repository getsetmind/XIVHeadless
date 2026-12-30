#requires -Version 7
# Runs before App is published. The one-time build lives inside Setup-<guid>.
function Select-DownloadLocation {
    $dialog = [Windows.Forms.FolderBrowserDialog]::new()
    $dialog.Description = Get-XhText 'パッチの一時保存先を選択してください。外付けドライブも使えます。完了後に専用の作業フォルダーを削除します。' 'Choose temporary space for patch files. An external drive is fine. Setup removes its working folder when finished.' '请选择补丁的临时保存位置。可以使用外置硬盘。安装完成后将移除专用工作目录。'
    $dialog.UseDescriptionForTitle = $true
    try {
        if ($dialog.ShowDialog() -ne 'OK') {return}
        $work = Join-Path $dialog.SelectedPath ('XIVHeadless-Patches-' + [guid]::NewGuid().ToString('N'))
        Assert-CompactLocation $work
        $null = New-Item -ItemType Directory -Path $work
        Set-Content -LiteralPath "$work/.xivheadless" -Value (Split-Path $work -Leaf) -Encoding utf8NoBOM
        Join-Path $work 'Client'
    } finally { $dialog.Dispose() }
}

function Get-DownloadWorkspace([string]$Source) {
    $work = Split-Path $Source
    $name = Split-Path $work -Leaf
    if ($name -cnotmatch '^XIVHeadless-Patches-[a-f0-9]{32}$' -or (Split-Path $Source -Leaf) -cne 'Client' -or
        !(Test-Path -LiteralPath "$work/.xivheadless" -PathType Leaf) -or
        (Get-Content -LiteralPath "$work/.xivheadless" -Raw).Trim() -cne $name) {
        throw "Expected the temporary patch folder: $work"
    }
    Assert-CompactLocation $Source
    return $work
}

function Start-PatchDownload([string]$Launcher, [string]$Work) {
    # Keep the launcher's private settings on this PC even when the user
    # selected removable storage for the patch cache.
    $profile = Join-Path (Split-Path $Launcher) 'SetupProfile'
    $null = [IO.Directory]::CreateDirectory($profile)
    $settings = @{
        GamePath="$Work\Client"; PatchPath="$Work\Patches"
        AutologinEnabled=$false; UniqueIdCacheEnabled=$false; OtpServerEnabled=$false
        AskBeforePatchInstall=$true; InGameAddonEnabled=$false; KeepPatches=$false
        Language=(Get-XhText Japanese English English)
        LauncherLanguage=(Get-XhText Japanese English SimplifiedChinese)
    }
    $settings | ConvertTo-Json | Set-Content -LiteralPath "$profile/launcherConfigV3.json" -Encoding utf8NoBOM
    $start = [Diagnostics.ProcessStartInfo]::new($Launcher)
    $start.UseShellExecute = $false
    $start.WorkingDirectory = Split-Path $Launcher
    $start.Environment['XIVHEADLESS_SETUP_WORK'] = $Work
    $start.Environment['XL_NOAUTOUPDATE'] = 'true'
    foreach ($arg in '--roamingPath',$profile,'--noautologin') {$start.ArgumentList.Add($arg)}
    Write-Host (Get-XhText '取得用の XIVLauncher で手動ログインし、新規ダウンロードを承認してください。ゲームは起動しません。' 'Sign in to the setup launcher and approve the initial download. Setup will not start the game.' '请在安装专用的 XIVLauncher 中手动登录并确认下载。安装程序不会启动游戏。')
    $process = [Diagnostics.Process]::Start($start)
    try {
        $process.WaitForExit()
        if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath "$Work/patches.json" -PathType Leaf)) {
            throw (Get-XhText '取得を中断しました。同じセットアップから再開できます。' 'Download interrupted. Run this installer again to resume.' '下载已中断。请重新运行此安装程序继续。')
        }
    } finally { $process.Dispose() }
}

function Initialize-Download([string]$Stage, [string]$Source, [switch]$TestOnly) {
    $work = Get-DownloadWorkspace $Source
    foreach ($folder in 'Client\boot','Client\game','Patches') {
        $path = Join-Path $work $folder
        Assert-CompactLocation $path
        $null = [IO.Directory]::CreateDirectory($path)
    }
    $tools = Join-Path (Split-Path $Stage) 'Download'
    if (!$TestOnly) {
        Write-Host (Get-XhText '初回取得用の XIVLauncher とパッチ読込ツールをビルドしています。' 'Building the one-time download launcher and patch reader.' '正在构建首次下载专用的启动器和补丁读取工具。')
        $log = Join-Path $work 'build.log'
        try {
            & "$Stage/build/Build-SurfaceLauncher.ps1" -Destination $tools -DownloadSources "$Stage/build/Download" -CompactDll "$Stage/artifacts/SurfaceTrial/Compact/XIVHeadless.Compact.dll" 1> $log
        } catch {throw "Download launcher build failed ($log). $_"}
    }
    if (!(Test-Path -LiteralPath "$work/patches.json" -PathType Leaf)) {
        if ($TestOnly) {throw 'Test mode never opens the login window.'}
        Start-PatchDownload "$tools/XIVLauncher.exe" $work
    }
    $reader = Join-Path $tools 'Reader/XIVHeadless.PatchSource.exe'
    if (!(Test-Path -LiteralPath "$work/catalog.json" -PathType Leaf)) {
        & $reader prepare "$Source\game" | Out-Host
        if ($LASTEXITCODE) {throw "Unable to prepare game patches in $work"}
    }
    return $reader
}

function Remove-DownloadWorkspace([string]$Source) {
    $work = Get-DownloadWorkspace $Source
    $expected = 'Client','Patches','.xivheadless','build.log','patches.json','catalog.bin','catalog.json'
    # First inspect the entire private tree. A redirected directory must
    # never cause setup to clean up files in a different game installation.
    $dirs = [Collections.Generic.List[string]]::new()
    $files = [Collections.Generic.List[string]]::new()
    $dirs.Add($work)
    for ($i=0; $i -lt $dirs.Count; $i++) {
        foreach ($entry in Get-ChildItem -LiteralPath $dirs[$i] -Force -ErrorAction Stop) {
            if (($i -eq 0 -and $entry.Name -notin $expected -and
                 $entry.Name -cnotmatch '^(catalog\.bin|patches\.json|catalog\.json)\.[a-f0-9]{32}(\.tmp)?$') -or
                !$entry.FullName.StartsWith($work + '\', [StringComparison]::OrdinalIgnoreCase) -or
                ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "Check temporary files in $work"
            }
            if ($entry.PSIsContainer) {$dirs.Add($entry.FullName)} else {$files.Add($entry.FullName)}
        }
    }
    foreach ($file in $files) {[IO.File]::Delete($file)}
    for ($i=$dirs.Count-1; $i -ge 0; $i--) {[IO.Directory]::Delete($dirs[$i])}
}
