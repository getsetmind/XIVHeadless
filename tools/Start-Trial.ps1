#requires -Version 7
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Null','Normal','Switch','Warp')][string]$Mode,
    [ValidateSet('fixed','switchable','launcher')][string]$Display,
    [switch]$KeepWindow,
    [switch]$PrepareLogin,
    [switch]$ManualLogin,
    [switch]$ValidateOnly,
    [switch]$InstalledLauncher,
    [string]$Trial = "$env:LOCALAPPDATA\XIVHeadless\Trial",
    [string]$Launcher = "$env:LOCALAPPDATA\XIVLauncher\current\XIVLauncher.exe"
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/Language.ps1"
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
if ($Display -eq 'launcher' -and $InstalledLauncher) {throw 'Display settings require the dedicated launcher.'}
if ($Display -and !$meta.Windowless) {throw 'Display modes require a Windowless profile.'}
if ($InstalledLauncher -and !$meta.Windowless) {throw '-InstalledLauncher is for a Windowless profile only.'}
if ($meta.Windowless) {
    if ($Mode -ne 'Warp' -or $KeepWindow -or $PSBoundParameters.ContainsKey('Launcher')) {
        throw 'Windowless requires WARP and a verified launcher. Use -InstalledLauncher for the standard installation.'
    }
    if ($settings.AdditionalInjectorArgs -cne '--no-wait' -or !$settings.InGameAddonEnabled -or !$settings.AskBeforePatchInstall) {
        throw 'Check the isolated launcher settings before starting the windowless trial.'
    }
    if ($InstalledLauncher) {
        $support = & "$PSScriptRoot/Test-LauncherSupport.ps1" -Directory (Split-Path $Launcher)
        if (!$support.CanRequestNoWait) {
            throw "Installed XIVLauncher $($support.Version) cannot request --no-wait. Game was not launched."
        }
    } else {
        $build = if ($Display -eq 'launcher') {'DisplayLauncher'} else {'SurfaceLauncher'}
        $dir = (Resolve-Path -LiteralPath "$PSScriptRoot/../artifacts/$build").Path
        $Launcher = Join-Path $dir 'XIVLauncher.exe'
        $info = Get-Content -LiteralPath "$dir/build-info.json" -Raw | ConvertFrom-Json
        if ($Display -eq 'launcher' -and !$info.display) {throw 'Build the dedicated launcher with -WithDisplay.'}
        if ($info.commit -cne '7caafa6066a9312eb661682efbb0ebfec015d8af') {throw 'Unsupported launcher revision'}
        foreach ($file in 'XIVLauncher.exe','XIVLauncher.dll','XIVLauncher.Common.Windows.dll','XIVLauncher.Common.dll','System.Text.Json.dll','coreclr.dll') {
            $expected = @($info.files | Where-Object Name -ceq $file)
            if ($expected.Count -ne 1 -or (Get-FileHash -LiteralPath "$dir/$file").Hash -ne $expected[0].SHA256) {
                throw 'Launcher build changed. Rebuild it before launch.'
            }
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
if ($ValidateOnly) {Write-Host (Get-XhText "起動前の確認が完了しました。" "Preflight checks passed." "启动前检查已完成。"); return}
# Only the launcher child inherits the renderer selection, even on launch failure.
$start = [Diagnostics.ProcessStartInfo]::new($Launcher)
$start.UseShellExecute = $false
$start.WorkingDirectory = Split-Path $Launcher
$start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Normal
foreach ($key in 'XIVHEADLESS_DRIVER','XIVHEADLESS_HIDE','XIVHEADLESS_SURFACE','XIVHEADLESS_DISPLAY') {
    $null = $start.Environment.Remove($key)
}
if ($Mode -ne 'Normal') {
    $start.Environment['XIVHEADLESS_DRIVER'] = $Mode.ToLowerInvariant()
    if (!$KeepWindow -and !$meta.Windowless) { $start.Environment['XIVHEADLESS_HIDE'] = '1' }
}
if ($meta.Windowless) {
    if ($Display -and $Display -ne 'launcher') { $start.Environment['XIVHEADLESS_DISPLAY'] = $Display.ToLowerInvariant() }
    $start.Environment['XIVHEADLESS_SURFACE'] = 'composition'
    if (!$InstalledLauncher) {
        $start.Environment['XL_NOAUTOUPDATE'] = 'true'
        Write-Host (Get-XhText "専用ランチャーで手動ログインしてください。" "Sign in manually in XIVLauncher." "请在 XIVLauncher 中手动登录。")
    }
}
$start.ArgumentList.Add('--roamingPath')
$start.ArgumentList.Add($profile)
if ($PrepareLogin -or $ManualLogin) { $start.ArgumentList.Add('--noautologin') }
Write-Host (Get-XhText "更新や修復を求められたらキャンセルしてください。" "Cancel any update or repair prompts." "如果提示更新或修复，请取消。")
$p = [Diagnostics.Process]::Start($start)
Write-Host "XIVLauncher PID $($p.Id)"
