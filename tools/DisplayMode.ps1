#requires -Version 7
function Get-DisplayMode([string]$Trial) {
    $path = Join-Path $Trial 'display-mode.txt'
    if (Test-Path -LiteralPath $path) {
        $mode = (Get-Content -LiteralPath $path -Raw).Trim()
        if ($mode -in 'fixed','switchable') {return $mode}
    }
    # Read the former preference only during migration. Never rewrite the launcher profile.
    $legacy = Join-Path $Trial 'Profile/launcherConfigV3.json'
    if ((Test-Path -LiteralPath $legacy) -and (Get-Content -LiteralPath $legacy -Raw | ConvertFrom-Json).HeadlessFixed -eq $true) {
        return 'fixed'
    }
    return 'switchable'
}

function New-DisplayPage([string]$Preferred) {
    Add-Type -AssemblyName System.Windows.Forms
    $page = [Windows.Forms.TaskDialogPage]::new()
    $page.Caption = 'XIVHeadless'
    $page.Heading = Get-XhText '起動モード' 'Launch mode' '启动模式'
    $page.AllowCancel = $true
    $switch = [Windows.Forms.TaskDialogCommandLinkButton]::new()
    $switch.Text = Get-XhText '切替モード' 'Switchable' '可切换模式'
    $switch.DescriptionText = Get-XhText 'プレビューを開いたときだけ、5フレームに1回描画します。' 'Render every fifth frame while the preview is open.' '仅在预览打开时每 5 帧渲染一次。'
    $fixed = [Windows.Forms.TaskDialogCommandLinkButton]::new()
    $fixed.Text = Get-XhText '完全ヘッドレス' 'Headless only' '完全无窗口模式'
    $fixed.DescriptionText = Get-XhText 'プレビューを使わずに起動します。' 'Start without preview support.' '启动后无法打开预览。'
    $page.Buttons.Add($switch)
    $page.Buttons.Add($fixed)
    $page.Buttons.Add([Windows.Forms.TaskDialogButton]::Cancel)
    $page.DefaultButton = if ($Preferred -eq 'fixed') {$fixed} else {$switch}
    return $page
}

function Select-DisplayMode([string]$Preferred) {
    [void](Add-Type -AssemblyName System.Windows.Forms)
    [Windows.Forms.Application]::EnableVisualStyles()
    $page = New-DisplayPage $Preferred
    $answer = [Windows.Forms.TaskDialog]::ShowDialog($page)
    if ($answer -eq $page.Buttons[0]) {return 'switchable'}
    if ($answer -eq $page.Buttons[1]) {return 'fixed'}
}
