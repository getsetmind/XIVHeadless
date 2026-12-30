#requires -Version 7
# No UI is displayed and no files outside the fixture are selected.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../../tools/Language.ps1"
. "$PSScriptRoot/../../packaging/InstallData.ps1"
. "$PSScriptRoot/../../packaging/Download.ps1"
. "$PSScriptRoot/../../tools/CompactAssets.ps1"
$base = [IO.Directory]::CreateTempSubdirectory('xh-data-').FullName
$source = Join-Path $base 'FFXIV テスト'
$trial = Join-Path $base 'Windowless'
$pending = Join-Path $base compact-install.json
$files = @("$source/game/ffxiv_dx11.exe","$source/game/ffxivgame.ver")
$metadata = Join-Path $trial trial.json
$dirs = @($source,"$source/boot","$source/game","$source/game/sqpack","$source/game/movie",$trial)
try {
    foreach ($dir in $dirs) {if ($dir -ne $trial) {$null = [IO.Directory]::CreateDirectory($dir)}}
    foreach ($file in $files) { [IO.File]::WriteAllText($file, 'fixture') }
    if (Find-GameSource @($base,"$base/missing")) {throw 'Selected an invalid game folder.'}
    if ((Find-GameSource @($base,$source)) -cne $source) {throw 'Did not select the first valid folder.'}
    $drive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($trial))
    foreach ($xhLanguage in 'ja','en','zh') {
        $local = New-DataPage $source $drive
        $new = New-DataPage '' $drive
        $resume = New-ResumePage $source
        if (!$resume.AllowCancel -or $resume.DefaultButton -ne $resume.Buttons[0] -or $resume.Text -ne $source) {throw 'Incorrect resume selection.'}
        if ($local.DefaultButton.Tag -ne 'Shared' -or $new.DefaultButton.Tag -ne 'Compact' -or
            !$local.Text.Contains($source) -or !$local.AllowCancel -or !$new.AllowCancel) {throw 'Incorrect recommended data mode.'}
        if (($local.Buttons.Tag -join ',') -ne 'Shared,Compact,Browse,' -or
            ($new.Buttons.Tag -join ',') -ne 'Compact,Browse,') {throw 'Incorrect install choices.'}
        foreach ($option in @($local.Buttons) + @($new.Buttons)) {
            if ($option.Tag -eq 'Compact' -and !$option.DescriptionText.Contains($drive.Name)) {
                throw "Missing free space on the target drive: $xhLanguage"
            }
            if ($option.Tag -and (!$option.Text -or ($option.Tag -ne 'Browse' -and !$option.DescriptionText))) {
                throw "Missing setup copy: $xhLanguage"
            }
        }
    }
    if ((Get-DataPlan $trial $source Auto $true).Mode -ne 'Shared') {throw 'Test mode did not default to sharing.'}
    $plan = Get-DataPlan $trial $source Compact $true
    Save-CompactPlan $pending $plan
    $unfinished = Get-DataPlan $trial '' Shared $true
    if ($unfinished.Mode -ne 'Compact' -or $unfinished.Resume -or $unfinished.Source -ne $source) {throw 'Lost pending input.'}
    $null = [IO.Directory]::CreateDirectory($trial)
    if (!(Get-DataPlan $trial '' Shared $true).Resume) {throw 'Interrupted install ignored.'}
    foreach ($mode in 'Shared','Compact') {
        $saved = @{GameRoot='Z:\not present'; Windowless=$true}
        if ($mode -eq 'Compact') {$saved.Compact='test'}
        $saved | ConvertTo-Json | Set-Content -LiteralPath $metadata
        $loaded = Get-DataPlan $trial $source $(if ($mode -eq 'Shared') {'Compact'} else {'Shared'}) $true
        if (!$loaded.Existing -or $loaded.Mode -ne $mode -or $loaded.Source -ne $saved.GameRoot) {throw 'Changed installed mode.'}
    }
    $wrong = $false
    try {Get-DownloadWorkspace "$source/Client"} catch {$wrong=$true}
    if (!$wrong) {throw 'Accepted an unmarked workspace.'}
    Write-Host 'Installer detection, localized selections, resume and upgrade checks passed.'
} finally {
    foreach ($file in $files + @($metadata,$pending)) { [IO.File]::Delete($file) }
    [array]::Reverse($dirs)
    foreach ($dir in $dirs) {if ([IO.Directory]::Exists($dir)) {[IO.Directory]::Delete($dir)}}
    [IO.Directory]::Delete($base)
}
