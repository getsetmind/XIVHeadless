#requires -Version 7
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Trial-PluginConfig.ps1"
$root = Split-Path $PSScriptRoot
$plugin = (Resolve-Path "$root/artifacts/SurfaceTrial/Plugin/XIVHeadless.dll").Path
$trial = Join-Path $root ('artifacts/ProfileTest-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory "$trial/Client/game", "$trial/Profile"
# Stand-in files for path/hash checks only. This test never loads or launches them.
$renderer = Join-Path $trial 'Client/game/dxgi.dll'
$mcp = Join-Path $trial 'DalamudMCP.dll'
foreach ($file in $renderer,$mcp) {Set-Content -LiteralPath $file -Value 'test fixture'}
@{ Windowless=$true; Renderer=(Get-FileHash -LiteralPath $renderer).Hash } |
    ConvertTo-Json | Set-Content -LiteralPath "$trial/trial.json"
$path = Join-Path $trial 'Profile/dalamudConfig.json'
function Assert-PluginEntries([string]$Source, [int]$Count) {
    Assert-TrialProfileType -Json $Source
    $cfg = $Source | ConvertFrom-Json -AsHashtable
    if (!$cfg.DevMode -or !$cfg.IsDisableViewport -or $cfg.DefaultProfile.Plugins.Count -ne $Count -or
        $cfg.DevPluginLoadLocations.Count -ne $Count -or $cfg.DevPluginSettings.Count -ne $Count) {
        throw 'Incomplete trial profile.'
    }
    foreach ($item in $cfg.DevPluginLoadLocations) {
        $name = [IO.Path]::GetFileNameWithoutExtension($item.Path)
        $entry = @($cfg.DefaultProfile.Plugins | Where-Object InternalName -eq $name)
        $dev = $cfg.DevPluginSettings[$item.Path]
        if (!$item.IsEnabled -or !$dev.StartOnBoot -or !$dev.WorkingPluginId -or $dev.AutomaticReloading -or
            $entry.Count -ne 1 -or !$entry[0].IsEnabled -or $entry[0].WorkingPluginId -ne $dev.WorkingPluginId) {
            throw "Trial plugin registration mismatch: $name"
        }
    }
}
foreach ($optional in '',$mcp) {
    $fresh = New-TrialPluginConfig -Plugin $plugin -McpDll $optional -Windowless
    $json = $fresh | ConvertTo-Json -Depth 8
    Assert-PluginEntries $json $(if ($optional) {2} else {1})
}
$bad = '{"DefaultProfile":{"n":"DEFAULT","$type":"Dalamud.Plugin.Internal.Profiles.ProfileModelV1, Dalamud"}}'
$rejected = $false
try {Assert-TrialProfileType -Json $bad} catch { $rejected = $_.Exception.Message -like 'The first DefaultProfile*' }
if (!$rejected) {throw 'A late type declaration was accepted.'}
@'
{
  "DevMode":false,
  "DevPluginLoadLocations":{"$values":[]},
  "DevPluginSettings":{"$type":"placeholder"},
  "DefaultProfile":{"$type":"Dalamud.Plugin.Internal.Profiles.ProfileModelV1, Dalamud","id":"00000000-0000-0000-0000-000000000000","e":true,"n":"DEFAULT","Plugins":{"$values":[]}},
  "IsDisableViewport":false,
  "Unrelated":{"number":23}
}
'@ | Set-Content -LiteralPath $path -Encoding utf8NoBOM
$before=(Get-FileHash $path).Hash
& "$PSScriptRoot/Enable-TrialPlugins.ps1" -Trial $trial -RestoreMissing -McpDll $mcp
$restored = Get-Content -LiteralPath $path -Raw
Assert-PluginEntries $restored 2
if (($restored | ConvertFrom-Json).Unrelated.number -ne 23 -or
    (Get-FileHash "$trial/dalamudConfig.before-enabling.json").Hash -ne $before) {throw 'Did not preserve original settings.'}
$rejected=$false
try { & "$PSScriptRoot/Enable-TrialPlugins.ps1" -Trial $trial -RestoreMissing -McpDll $mcp }
catch { $rejected = $_.Exception.Message -like 'Refusing to replace a nonempty*' }
if (!$rejected -or $restored -cne (Get-Content -LiteralPath $path -Raw)) {throw 'Unexpected changes to existing registrations.'}
& "$PSScriptRoot/Enable-TrialPlugins.ps1" -Trial $trial -McpDll $mcp
Assert-PluginEntries (Get-Content -LiteralPath $path -Raw) 2
$bundle = New-Item -Type Directory "$trial/source"
Set-Content -LiteralPath "$bundle/vnavmesh.dll" -Value 'navigation fixture'
Set-Content -LiteralPath "$bundle/unrelated.json" -Value '{}'
@{InternalName='vnavmesh';DalamudApiLevel=15;AssemblyVersion='1.0.0.0'} |
    ConvertTo-Json | Set-Content -LiteralPath "$bundle/vnavmesh.json"
$grid = 'ffxiv_fst_f1_twn_f1t1_level_f1t1__test.navmesh'
Set-Content -LiteralPath "$bundle/$grid" -Value 'test mesh'
Set-Content -LiteralPath "$bundle/elsewhere.navmesh" -Value 'ignore'
$navArgs = @{Trial=$trial; Source=$bundle.FullName; Cache=$bundle.FullName}
& "$PSScriptRoot/Add-TrialNavigation.ps1" @navArgs
$meshes = @(Get-ChildItem -LiteralPath "$trial/Profile/pluginConfigs/vnavmesh/meshcache" -File)
if ($meshes.Count -ne 1 -or $meshes[0].Name -ne $grid) {throw 'Unexpected navigation cache contents.'}
$withNavigation = Get-Content -LiteralPath $path -Raw
Assert-PluginEntries $withNavigation 3
if ((Test-Path "$trial/Addons/vnavmesh/1.0.0.0/unrelated.json") -or
    ($withNavigation | ConvertFrom-Json).Unrelated.number -ne 23) { throw 'Unexpected navigation package contents or settings changes.' }
& "$PSScriptRoot/Add-TrialNavigation.ps1" @navArgs
if ($withNavigation -cne (Get-Content -LiteralPath $path -Raw)) {throw 'Duplicate navigation registration.'}
$wrapped = $withNavigation | ConvertFrom-Json -AsHashtable
$wrapped.DevPluginLoadLocations = @{'$values'=$wrapped.DevPluginLoadLocations}
$wrapped.DefaultProfile.Plugins = @{'$values'=$wrapped.DefaultProfile.Plugins}
$wrapped | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $path
$before = (Get-FileHash -LiteralPath $path).Hash
& "$PSScriptRoot/Add-TrialNavigation.ps1" @navArgs
Set-Content -LiteralPath "$bundle/vnavmesh.dll" -Value 'changed navigation fixture'
$rejected = $false
try { & "$PSScriptRoot/Add-TrialNavigation.ps1" @navArgs }
catch { $rejected = $_.Exception.Message -like 'A different or incomplete*' }
if (!$rejected -or (Get-FileHash -LiteralPath $path).Hash -ne $before) {throw 'Replaced an existing navigation package.'}
Write-Host 'Trial profile creation, metadata order, recovery, navigation registration and preservation checks passed.'
