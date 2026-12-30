#requires -Version 7
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Null','Normal','Switch','Warp')][string]$Mode,
    [ValidateSet('fixed','switchable')][string]$Display,
    [switch]$KeepWindow,
    [switch]$PrepareLogin,
    [switch]$ManualLogin,
    [switch]$ValidateOnly,
    [switch]$UpdateRenderer,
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
if ($meta.Compact) {
    if (!$meta.Windowless -or ($Display -and $Display -ne 'fixed')) {
        throw 'Compact trials require fixed headless mode.'
    }
    $Display = 'fixed'
}
$running = @(Get-Process ffxiv_dx11,XIVLauncher -ErrorAction SilentlyContinue)
if ($running.Path -contains "$install\game\ffxiv_dx11.exe") {
    throw 'This trial is already running.'
}
if (!$ValidateOnly -and $running.Count) {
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
if (!$meta.Windowless -and ($Display -or $InstalledLauncher -or $UpdateRenderer)) {throw 'These launch options require a Windowless profile.'}
if ($meta.Windowless) {
    if (!$Display) { $Display = 'switchable' }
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
        $dir = (Resolve-Path -LiteralPath "$PSScriptRoot/../artifacts/SurfaceLauncher").Path
        $Launcher = Join-Path $dir 'XIVLauncher.exe'
        $info = Get-Content -LiteralPath "$dir/build-info.json" -Raw | ConvertFrom-Json
        if ($info.display -or $info.patch) {throw 'An upstream launcher build is required.'}
        if ($info.commit -cne '7caafa6066a9312eb661682efbb0ebfec015d8af') {throw 'Unsupported launcher revision'}
        foreach ($file in 'XIVLauncher.exe','XIVLauncher.dll','XIVLauncher.Common.Windows.dll','XIVLauncher.Common.dll','System.Text.Json.dll','coreclr.dll') {
            $expected = @($info.files | Where-Object Name -ceq $file)
            if ($expected.Count -ne 1 -or (Get-FileHash -LiteralPath "$dir/$file").Hash -ne $expected[0].SHA256) {
                throw 'Launcher build changed. Rebuild it before launch.'
            }
        }
    }
    . "$PSScriptRoot/Trial-PluginConfig.ps1"
    $config = Read-TrialPluginConfig (Get-Content -LiteralPath "$profile/dalamudConfig.json" -Raw)
    $plugin = (Resolve-Path -LiteralPath "$PSScriptRoot/../artifacts/SurfaceTrial/Plugin/XIVHeadless.dll").Path
    if (!$config.IsDisableViewport -or (Get-TrialPluginPath $config 'XIVHeadless') -ne $plugin) {
        throw 'Enable the dedicated XIVHeadless plugin and disable separate viewports before launching the windowless trial.'
    }
    $ManualLogin = $true
}
if ($meta.Compact) {
    . "$PSScriptRoot/CompactAssets.ps1"
    Assert-CompactAssets -Trial $Trial -Stamp $meta.Compact -Version $meta.Version -ClientSHA256 $meta.ClientSHA256
} else {
    if ((Get-Content -LiteralPath "$($meta.GameRoot)\game\ffxivgame.ver" -Raw).Trim() -ne $meta.Version -or
        (Get-FileHash -LiteralPath "$install\game\ffxiv_dx11.exe").Hash -ne (Get-FileHash -LiteralPath "$($meta.GameRoot)\game\ffxiv_dx11.exe").Hash) {
        throw 'Game version changed. Recreate the test environment.'
    }
    foreach ($n in 'movie','sqpack') {
        $folder = Get-Item -LiteralPath "$install\game\$n"
        if ($folder.LinkType -ne 'Junction' -or $folder.LinkTarget -ne "$($meta.GameRoot)\game\$n") {throw "Wrong $n folder"}
    }
}
if ($meta.Windowless) {
    . "$PSScriptRoot/Trial-Renderer.ps1"
    Assert-PrivateRenderer $Trial $meta.GameRoot
    $renderer = Get-TrialRenderer $true
    if ($renderer.Hash -ne $meta.Renderer) {
        if ($ValidateOnly -or !$UpdateRenderer) {throw 'Update the isolated windowless renderer first.'}
        & "$PSScriptRoot/Update-TrialRenderer.ps1" -Trial $Trial
        $meta.Renderer = $renderer.Hash
    }
}
if ((Get-FileHash -LiteralPath "$install\game\dxgi.dll").Hash -ne $meta.Renderer) {throw 'Renderer changed'}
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
    $start.Environment['XIVHEADLESS_DISPLAY'] = $Display.ToLowerInvariant()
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
