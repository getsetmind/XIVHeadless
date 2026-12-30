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
    $cfg = Read-TrialPluginConfig -Json $Source
    if (!$cfg.DevMode -or !$cfg.IsDisableViewport -or $cfg.DefaultProfile.Plugins.Count -ne $Count -or
        $cfg.DevPluginLoadLocations.Count -ne $Count -or $cfg.DevPluginSettings.Count -ne $Count) {
        throw 'Incomplete trial profile.'
    }
    foreach ($item in $cfg.DevPluginLoadLocations) {
        $name = [IO.Path]::GetFileNameWithoutExtension($item.Path)
        if ((Get-TrialPluginPath $cfg $name) -ne $item.Path) {throw "Incorrect trial plugin path: $name"}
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
try {$null = Read-TrialPluginConfig -Json $bad} catch { $rejected = $_.Exception.Message -like 'The first DefaultProfile*' }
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
$extra = "$trial/Extra.dll"
Set-Content -LiteralPath $extra 'extra plugin fixture'
$three = New-TrialPluginConfig -Plugin $plugin -McpDll $mcp -ExtraPlugin $extra -Windowless
Assert-PluginEntries ($three | ConvertTo-Json -Depth 8) 3
$rejected = $false
try { $null = New-TrialPluginConfig -Plugin $plugin -McpDll $mcp -ExtraPlugin $mcp }
catch { $rejected = $_.Exception.Message -like 'Expected distinct*' }
if (!$rejected) {throw 'Duplicate plugin accepted.'}

. "$PSScriptRoot/Trial-Mcp.ps1"
$null = New-Item -ItemType Directory "$trial/server","$trial/Profile/pluginConfigs/DalamudMCP"
$client = [IO.Path]::GetFullPath("$trial/server/DalamudMCP.Cli.exe")
Set-Content -LiteralPath $client 'not an executable'
if ((Get-TrialMcpCli $trial) -ne $client) {throw 'Wrong MCP CLI.'}
$record = "$trial/Profile/pluginConfigs/DalamudMCP/active-instance.json"
if (Get-TrialMcpPipe $trial 123) { throw 'No discovery file should mean no client.' }
foreach ($p in 'DalamudMCP.321.0011aa22','unrelated','DalamudMCP.123.7','DalamudMCP.123.0011aa22/other') {
    @{ProcessId=123;PipeName=$p} | ConvertTo-Json | Set-Content -LiteralPath $record
    if (Get-TrialMcpPipe $trial 123) { throw 'Accepted wrong pipe.' }
}
@{ProcessId=123;PipeName='DalamudMCP.123.0011aa22'} | ConvertTo-Json | Set-Content -LiteralPath $record
if ((Get-TrialMcpPipe $trial 123) -ne 'DalamudMCP.123.0011aa22' -or (Get-TrialMcpPipe $trial 321)) {
    throw 'MCP instance not bound to process.'
}
$wrapped = $three | ConvertTo-Json -Depth 8 | ConvertFrom-Json -AsHashtable
$wrapped.DevPluginLoadLocations = @{'$values'=$wrapped.DevPluginLoadLocations}
$wrapped.DefaultProfile.Plugins = @{'$values'=$wrapped.DefaultProfile.Plugins}
$wrapped | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $path
if ((Get-TrialMcpCli $trial) -ne $client) { throw 'Wrong MCP CLI for full profile.' }
$parsed = Read-TrialPluginConfig (Get-Content -LiteralPath $path -Raw)
if ((Get-TrialPluginPath $parsed 'XIVHeadless') -ne $plugin) {throw 'Wrapped profile changed the plugin location.'}
foreach ($change in 'duplicate','wrong-id','safe-mode','disabled') {
    $cfg = Read-TrialPluginConfig (Get-Content -LiteralPath $path -Raw)
    switch ($change) {
        'duplicate' { $cfg.DefaultProfile.Plugins += $cfg.DefaultProfile.Plugins[0] }
        'wrong-id' { $cfg.DevPluginSettings[$plugin].WorkingPluginId = [guid]::NewGuid().ToString() }
        'safe-mode' { $cfg.PluginSafeMode = $true }
        'disabled' { $cfg.DevPluginLoadLocations[0].IsEnabled = $false }
    }
    try { $null = Get-TrialPluginPath $cfg 'XIVHeadless'; throw "Accepted plugin configuration: $change" }
    catch { if ($_.Exception.Message -notmatch '^(Enable one XIVHeadless|Invalid trial XIVHeadless)') {throw} }
}
$wrapped.DevPluginSettings[$mcp].StartOnBoot = $false
$wrapped | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $path
$rejected = $false
try { $null = Get-TrialMcpCli $trial } catch { $rejected = $_.Exception.Message -like 'Invalid trial DalamudMCP*' }
if (!$rejected) { throw 'Disabled MCP registration accepted.' }
Write-Host 'Trial profile creation, recovery, plugin registration and MCP binding checks passed.'
