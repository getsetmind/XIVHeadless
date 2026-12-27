#requires -Version 7
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Language.ps1"
. "$PSScriptRoot/DisplayMode.ps1"
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('xh-mode-' + [guid]::NewGuid())
$profile = Join-Path $fixture Profile
$null = [IO.Directory]::CreateDirectory($profile)
$file = "$profile/launcherConfigV3.json"
$pref = "$fixture/display-mode.txt"
try {
    if ((Get-DisplayMode $fixture) -ne 'switchable') {throw 'Wrong default mode'}
    Set-Content -LiteralPath $file -Value '{"HeadlessFixed": true}'
    if ((Get-DisplayMode $fixture) -ne 'fixed') {throw 'Mode migration failed'}
    Set-Content -LiteralPath $pref -Value switchable
    if ((Get-DisplayMode $fixture) -ne 'switchable') {throw 'Saved setting ignored'}
    foreach ($xhLanguage in 'ja','en','zh') {
        foreach ($mode in 'switchable','fixed') {
            $page = New-DisplayPage $mode
            $index = [int]($mode -eq 'fixed')
            if ($page.DefaultButton -ne $page.Buttons[$index] -or !$page.AllowCancel -or !$page.DefaultButton.DescriptionText) {
                throw "Invalid launch dialog for $mode ($xhLanguage)"
            }
        }
    }
    Write-Host 'Mode selection and migration checks passed.'
} finally {
    [IO.File]::Delete($file)
    [IO.File]::Delete($pref)
    [IO.Directory]::Delete($profile)
    [IO.Directory]::Delete($fixture)
}
