#requires -Version 7
# Data placement is decided once. The display mode is a separate launch setting.
function Test-GameSource([string]$Folder) {
    if (!$Folder) {return $false}
    foreach ($dir in 'boot','game/sqpack','game/movie') {
        if (!(Test-Path -LiteralPath "$Folder/$dir" -PathType Container)) {return $false}
    }
    foreach ($file in 'ffxiv_dx11.exe','ffxivgame.ver') {
        if (!(Test-Path -LiteralPath "$Folder/game/$file" -PathType Leaf)) {return $false}
    }
    return !(Test-Path -LiteralPath "$Folder/../trial.json" -PathType Leaf)
}

function Get-GameCandidates {
    $pf = [Environment]::GetFolderPath('ProgramFilesX86')
    "$pf\SquareEnix\FINAL FANTASY XIV - A Realm Reborn"
    # Non-default game libraries registered by the Windows installer.
    foreach ($view in 'SOFTWARE\WOW6432Node','SOFTWARE') {
        $keys = Get-ChildItem -LiteralPath "HKLM:\$view\Microsoft\Windows\CurrentVersion\Uninstall" -ErrorAction SilentlyContinue
        foreach ($key in $keys) {
            if ($key.GetValue('DisplayName') -notlike 'FINAL FANTASY XIV*') {continue}
            $path = $key.GetValue('InstallLocation')
            if ($path) {$path}
            $icon = $key.GetValue('DisplayIcon')
            if ($icon -match '^"?([A-Za-z]:\\.+)\\boot\\ffxivboot(?:64)?\.exe"?(?:,\d+)?$') {$Matches[1]}
        }
    }
    "$pf\Steam\steamapps\common\FINAL FANTASY XIV Online"
    $steam = Get-ItemPropertyValue 'HKCU:\Software\Valve\Steam' SteamPath -ErrorAction SilentlyContinue
    if ($steam) {"$steam\steamapps\common\FINAL FANTASY XIV Online"}
}

function Find-GameSource([string[]]$Candidates) {
    foreach ($path in $Candidates) {
        if ($path -match '^[A-Za-z]:[\\/]' -and (Test-GameSource $path)) {
            return [IO.Path]::TrimEndingDirectorySeparator((Resolve-Path -LiteralPath $path).Path)
        }
    }
}

function Get-InstallSpace([IO.DriveInfo]$Drive) {
    $free = '{0}  {1:F1} GiB' -f $Drive.Name, ($Drive.AvailableFreeSpace / 1GB)
    Get-XhText "保存先の空き容量  $free" "Free space on destination  $free" "目标磁盘可用空间  $free"
}

function New-DataPage([string]$Source, [IO.DriveInfo]$Drive) {
    Add-Type -AssemblyName System.Windows.Forms
    $page = [Windows.Forms.TaskDialogPage]::new()
    $page.Caption = 'XIVHeadless'
    $page.Heading = Get-XhText 'ゲームデータの保存方法' 'Game data' '游戏数据存储方式'
    $page.AllowCancel = $true
    if ($Source) {
        $page.Text = (Get-XhText '通常版の場所' 'FFXIV folder' '原游戏目录') + [Environment]::NewLine + $Source
        $shared = [Windows.Forms.TaskDialogCommandLinkButton]::new()
        $shared.Tag = 'Shared'
        $shared.Text = Get-XhText '通常版と共有する（推奨）' 'Share existing game data (recommended)' '与原游戏共享数据（推荐）'
        $shared.DescriptionText = Get-XhText '大きなデータを複製しません。プレビューを使えます。通常版もこの場所に残してください。' 'Uses the existing data and supports preview. Keep FFXIV in this folder.' '无需复制大型数据，支持预览。请保留此目录中的原游戏。'
        $page.Buttons.Add($shared)
    } else {
        $page.Text = Get-XhText '通常版が見つかりませんでした。別の場所にある場合はフォルダーを指定してください。' 'FFXIV was not found. If it is already installed, choose its folder.' '未找到原游戏。如果已安装，请指定游戏目录。'
    }
    $compact = [Windows.Forms.TaskDialogCommandLinkButton]::new()
    $compact.Tag = 'Compact'
    if ($Source) {
        $compact.Text = Get-XhText '通常版から軽量版を作る' 'Create a compact copy' '从原游戏创建轻量副本'
        $compact.DescriptionText = Get-XhText '完全ヘッドレス専用です。実測では作成前に約92 GiBの空きが必要で、完成後は約66 GiBを使います。' 'Independent, headless only. Tests required about 92 GiB free to start and used 66 GiB when complete.' '仅支持完全无窗口模式。实测开始前需约 92 GiB 可用空间，完成后占用约 66 GiB。'
    } else {
        $compact.Text = Get-XhText '軽量版を新規インストール（実験版）' 'Install compact from scratch (experimental)' '全新安装轻量版（实验性）'
        $compact.DescriptionText = Get-XhText 'XIVLauncher で手動ログインします。完全ヘッドレス専用です。保存先に約92 GiBを見込み、別途パッチの一時保存先を選びます。' 'Sign in manually through XIVLauncher. Headless only. Allow about 92 GiB free plus temporary space for patches.' '请在 XIVLauncher 手动登录。仅支持完全无窗口模式。建议预留约 92 GiB，并另选补丁临时目录。'
    }
    $compact.DescriptionText += [Environment]::NewLine + (Get-InstallSpace $Drive)
    $page.Buttons.Add($compact)
    $browse = [Windows.Forms.TaskDialogCommandLinkButton]::new()
    $browse.Tag = 'Browse'
    $browse.Text = Get-XhText '通常版のフォルダーを指定する…' 'Choose an FFXIV folder…' '选择原游戏目录…'
    $page.Buttons.Add($browse)
    $page.Buttons.Add([Windows.Forms.TaskDialogButton]::Cancel)
    $page.DefaultButton = $page.Buttons[0]
    return $page
}

function Select-GameSource {
    $picker = [Windows.Forms.FolderBrowserDialog]::new()
    $picker.Description = Get-XhText 'boot と game が入っている通常版のフォルダーを選択してください。' 'Choose the FFXIV folder containing boot and game.' '请选择包含 boot 和 game 的原游戏目录。'
    $picker.UseDescriptionForTitle = $true
    $picker.ShowNewFolderButton = $false
    try {
        if ($picker.ShowDialog() -ne 'OK') {return}
        $path = $picker.SelectedPath
        if (Test-Path -LiteralPath "$path/ffxiv_dx11.exe" -PathType Leaf) {$path = Split-Path $path}
        if (Test-GameSource $path) {return $path}
        $message = Get-XhText 'この場所に通常版が見つかりません。' 'This folder does not contain a full FFXIV installation.' '此目录中未找到完整的游戏。'
        $null = [Windows.Forms.MessageBox]::Show($message, 'XIVHeadless')
    } finally { $picker.Dispose() }
}

function Select-InstallData([string]$Source, [string]$Trial) {
    Add-Type -AssemblyName System.Windows.Forms
    [Windows.Forms.Application]::EnableVisualStyles()
    $drive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($Trial))
    while ($true) {
        $page = New-DataPage $Source $drive
        $button = [Windows.Forms.TaskDialog]::ShowDialog($page)
        if ($button.Tag -eq 'Browse') {
            $selected = Select-GameSource
            if ($selected) {$Source = $selected}
            continue
        }
        if ($button.Tag) {return @{Mode=$button.Tag; Source=$Source}}
        return
    }
}

function New-ResumePage([string]$Source) {
    Add-Type -AssemblyName System.Windows.Forms
    $page = [Windows.Forms.TaskDialogPage]::new()
    $page.Caption = 'XIVHeadless'
    $page.Heading = Get-XhText '軽量版のインストールが途中です' 'Compact installation in progress' '轻量版安装尚未完成'
    $page.Text = $Source
    $page.AllowCancel = $true
    $resume = [Windows.Forms.TaskDialogCommandLinkButton]::new()
    $resume.Text = Get-XhText '続きから再開' 'Resume' '继续安装'
    $page.Buttons.Add($resume)
    $page.DefaultButton = $resume
    $restart = [Windows.Forms.TaskDialogCommandLinkButton]::new()
    $restart.Text = Get-XhText '別の方法を選ぶ' 'Choose another method' '选择其他方式'
    $restart.DescriptionText = Get-XhText '途中のファイルは退避して残します。' 'Keep unfinished files in a separate folder.' '未完成的文件会单独保留。'
    $page.Buttons.Add($restart)
    $page.Buttons.Add([Windows.Forms.TaskDialogButton]::Cancel)
    return $page
}

function Get-DataPlan([string]$Trial, [string]$GameRoot, [string]$DataMode, [bool]$TestOnly) {
    $metadata = Join-Path $Trial 'trial.json'
    if (Test-Path -LiteralPath $metadata -PathType Leaf) {
        $saved = Get-Content -LiteralPath $metadata -Raw | ConvertFrom-Json
        if (!$saved.Windowless -or !$saved.GameRoot) {throw (Get-XhText '既存の設定を確認してください。' 'Check the existing profile.' '请检查现有配置。')}
        $mode = if ($saved.Compact) {'Compact'} else {'Shared'}
        return @{Mode=$mode; Source=$saved.GameRoot; Existing=$true}
    }
    $pending = Join-Path (Split-Path $Trial) 'compact-install.json'
    if (Test-Path -LiteralPath $pending -PathType Leaf) {
        $record = Get-Content -LiteralPath $pending -Raw | ConvertFrom-Json
        if ($record.Schema -ne 1 -or !$record.Source -or ![IO.Path]::IsPathFullyQualified($record.Source)) {
            throw "Invalid setup record: $pending"
        }
        $partial = @{Mode='Compact'; Source=$record.Source; Resume=(Test-Path -LiteralPath $Trial); Pending=$true; Download=$record.Download}
        if ($TestOnly) {return $partial}
        $page = New-ResumePage $record.Source
        [Windows.Forms.Application]::EnableVisualStyles()
        $button = [Windows.Forms.TaskDialog]::ShowDialog($page)
        if ($button -eq $page.DefaultButton) {return $partial}
        if ($button -ne $page.Buttons[1]) {return}
        $replacement = Select-InstallData (Find-GameSource @(Get-GameCandidates)) $Trial
        if (!$replacement) {return}
        $backup = Join-Path (Split-Path $Trial) ('Incomplete-' + [guid]::NewGuid())
        if ($partial.Resume) {[IO.Directory]::Move($Trial, $backup)}
        [IO.File]::Move($pending, "$backup.json")
        Write-Host "$backup.json"
        return $replacement
    }
    if (Test-Path -LiteralPath $Trial) {throw (Get-XhText "既存の設定を確認してください。 $Trial" "Check the existing profile at $Trial" "请检查现有配置 $Trial")}
    if (!$GameRoot) {$GameRoot = Find-GameSource @(Get-GameCandidates)}
    elseif (!(Test-GameSource $GameRoot)) {throw "Invalid game folder: $GameRoot"}
    if ($TestOnly) {
        if (!$GameRoot) {throw 'Test mode needs a game folder and never starts a download.'}
        if ($DataMode -eq 'Auto') {$DataMode = 'Shared'}
        return @{Mode=$DataMode; Source=$GameRoot}
    }
    Select-InstallData $GameRoot $Trial
}

function Save-CompactPlan([string]$File, $Plan) {
    if ($Plan.Pending) {return}
    $record = @{Schema=1; Source=$Plan.Source; Download=[bool]$Plan.Download}
    $temp = "$File.$([guid]::NewGuid()).tmp"
    $record | ConvertTo-Json | Set-Content -LiteralPath $temp -Encoding utf8NoBOM
    [IO.File]::Move($temp, $File)
}
