#requires -Version 7
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Null','Normal','Switch','Warp')][string]$Mode,
    [switch]$KeepWindow,
    [switch]$PrepareLogin,
    [switch]$ManualLogin,
    [switch]$ValidateOnly,
    [string]$Trial = "$env:LOCALAPPDATA\XIVHeadless\Trial",
    [string]$Launcher = "$env:LOCALAPPDATA\XIVLauncher\current\XIVLauncher.exe"
)
$ErrorActionPreference='Stop'
$Trial = (Resolve-Path -LiteralPath $Trial).Path
$profile = Join-Path $Trial 'Profile'
$install = Join-Path $Trial 'Client'
$meta = Get-Content -LiteralPath "$Trial\trial.json" -Raw | ConvertFrom-Json
if (Get-Process ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq "$install\game\ffxiv_dx11.exe") {
    throw 'This trial is already running.'
}
if (!$ValidateOnly -and (Get-Process ffxiv_dx11,XIVLauncher -ErrorAction SilentlyContinue)) {
    if (!$PrepareLogin) { throw 'Exit your current game and launcher first, or use -PrepareLogin for a fresh profile.' }
    if (Get-ChildItem -LiteralPath $profile -Force | Where-Object Name -notin 'launcherConfigV3.json','dalamudConfig.json') {
        throw 'Parallel pre-launch requires a fresh test profile.'
    }
    Write-Warning 'Preparing a manual sign-in only. Exit the active game normally before signing in with that account.'
}
$settings = Get-Content -LiteralPath "$profile\launcherConfigV3.json" -Raw | ConvertFrom-Json
if ($settings.GamePath -ne $install) {
    throw 'Unexpected launcher test path'
}
if ($meta.Windowless) {
    if ($Mode -ne 'Warp' -or $KeepWindow -or $PSBoundParameters.ContainsKey('Launcher')) {
        throw 'Windowless trials use the pinned launcher, WARP and no window.'
    }
    if ($settings.AdditionalInjectorArgs -cne '--no-wait' -or !$settings.InGameAddonEnabled -or !$settings.AskBeforePatchInstall) {
        throw 'Check the isolated launcher settings before starting the windowless trial.'
    }
    $dir = (Resolve-Path -LiteralPath "$PSScriptRoot/../artifacts/SurfaceLauncher").Path
    $Launcher = Join-Path $dir 'XIVLauncher.exe'
    $info = Get-Content -LiteralPath "$dir/build-info.json" -Raw | ConvertFrom-Json
    if ($info.commit -cne '7caafa6066a9312eb661682efbb0ebfec015d8af') {throw 'Unsupported launcher revision'}
    foreach ($file in 'XIVLauncher.exe','XIVLauncher.dll','XIVLauncher.Common.Windows.dll','XIVLauncher.Common.dll','System.Text.Json.dll','coreclr.dll') {
        $expected = @($info.files | Where-Object Name -ceq $file)
        if ($expected.Count -ne 1 -or (Get-FileHash -LiteralPath "$dir/$file").Hash -ne $expected[0].SHA256) {
            throw 'Launcher build changed. Rebuild it before launch.'
        }
    }
    $package = Join-Path $PSScriptRoot '../artifacts/SurfaceTrial/Renderer/ReShade64.dll'
    if ((Get-FileHash -LiteralPath $package).Hash -ne $meta.Renderer) {throw 'Update the isolated windowless renderer first.'}
    # On first boot JSON arrays are plain. Dalamud later serializes some as
    # objects containing $values. Do not start without the control channel.
    . "$PSScriptRoot/Trial-PluginConfig.ps1"
    $configJson = [IO.File]::ReadAllText("$profile/dalamudConfig.json")
    Assert-TrialProfileType -Json $configJson
    $dalamud = $configJson | ConvertFrom-Json -AsHashtable
    $locations = $dalamud.DevPluginLoadLocations
    if ($locations -is [Collections.IDictionary]) { $locations = $locations['$values'] }
    $plugins = $dalamud.DefaultProfile.Plugins
    if ($plugins -is [Collections.IDictionary]) { $plugins = $plugins['$values'] }
    $plugin = (Resolve-Path -LiteralPath "$PSScriptRoot/../artifacts/SurfaceTrial/Plugin/XIVHeadless.dll").Path
    $setting = $dalamud.DevPluginSettings[$plugin]
    if (!$setting.StartOnBoot -or !$setting.WorkingPluginId -or !$dalamud.IsDisableViewport -or
        !$dalamud.DevMode -or !$dalamud.DefaultProfile.e -or $dalamud.PluginSafeMode -or
        !($locations | Where-Object { $_.Path -eq $plugin -and $_.IsEnabled }) -or
        !($plugins | Where-Object { $_.InternalName -eq 'XIVHeadless' -and $_.IsEnabled -and $_.WorkingPluginId -eq $setting.WorkingPluginId })) {
        throw 'Enable the dedicated XIVHeadless plugin and disable separate viewports before launching the windowless trial.'
    }
    $ManualLogin = $true
}
if ((Get-Content -LiteralPath "$($meta.GameRoot)\game\ffxivgame.ver" -Raw).Trim() -ne $meta.Version -or
    (Get-FileHash -LiteralPath "$install\game\ffxiv_dx11.exe").Hash -ne (Get-FileHash -LiteralPath "$($meta.GameRoot)\game\ffxiv_dx11.exe").Hash) {
    throw 'Game version changed. Recreate the test environment.'
}
if ((Get-FileHash -LiteralPath "$install\game\dxgi.dll").Hash -ne $meta.Renderer) {throw 'Renderer changed'}
foreach ($n in 'movie','sqpack') {
    $folder = Get-Item -LiteralPath "$install\game\$n"
    if ($folder.LinkType -ne 'Junction' -or $folder.LinkTarget -ne "$($meta.GameRoot)\game\$n") {throw "Wrong $n folder"}
}
if ($ValidateOnly) {Write-Host "Trial preflight passed. Windowless=$([bool]$meta.Windowless). No launch."; return}
$old = $env:XIVHEADLESS_DRIVER
$oldSurface = $env:XIVHEADLESS_SURFACE
$oldUpdate = $env:XL_NOAUTOUPDATE
$oldHide = $env:XIVHEADLESS_HIDE
try {
    $env:XIVHEADLESS_DRIVER = if ($Mode -ne 'Normal') {$Mode.ToLowerInvariant()} else {$null}
    $env:XIVHEADLESS_HIDE = if ($Mode -ne 'Normal' -and !$KeepWindow -and !$meta.Windowless) {'1'} else {$null}
    $env:XIVHEADLESS_SURFACE = if ($meta.Windowless) {'composition'} else {$null}
    if ($meta.Windowless) {
        # Keep the private build on this revision for this one process. Game updates are unchanged.
        $env:XL_NOAUTOUPDATE = 'true'
        Write-Host 'Private upstream launcher build. Use manual sign-in only.'
    }
    $options = @('--roamingPath',('"' + $profile + '"'))
    if ($PrepareLogin -or $ManualLogin) {$options += '--noautologin'}
    Write-Host 'Use XIVLauncher for authentication. Cancel if an update or repair is requested.'
    $p = Start-Process -FilePath $Launcher -ArgumentList $options -WorkingDirectory (Split-Path $Launcher) -WindowStyle Normal -PassThru
    Write-Host "Trial launcher PID $($p.Id)"
} finally {
    $env:XIVHEADLESS_DRIVER = $old
    $env:XIVHEADLESS_HIDE = $oldHide
    $env:XIVHEADLESS_SURFACE = $oldSurface
    if ($meta.Windowless) { $env:XL_NOAUTOUPDATE = $oldUpdate }
}
