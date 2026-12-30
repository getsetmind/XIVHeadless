#requires -Version 7
[CmdletBinding()]
param(
    [string]$Trial = "$env:LOCALAPPDATA\XIVHeadless\Trial",
    [switch]$RestoreMissing,
    [string]$McpDll = "$PSScriptRoot\..\..\DalamudMCP\src\DalamudMCP.Plugin\bin\Release\DalamudMCP.dll"
)
$ErrorActionPreference='Stop'
$Trial=(Resolve-Path -LiteralPath $Trial).Path
if (!(Test-Path "$Trial/trial.json")) {throw 'Expected trial metadata'}
if (Get-Process ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq "$Trial\Client\game\ffxiv_dx11.exe") {
    throw 'Exit the test game first'
}
$path = Join-Path $Trial 'Profile\dalamudConfig.json'
$config = [System.Text.Json.Nodes.JsonNode]::Parse([IO.File]::ReadAllText($path))
. "$PSScriptRoot/Trial-PluginConfig.ps1"
$meta = Get-Content -LiteralPath "$Trial/trial.json" -Raw | ConvertFrom-Json
if ($RestoreMissing) {
    # A failed initial load can leave a normal, initialized but empty profile.
    # Modify only the four fields that carry our trial registrations.
    $locations = $config['DevPluginLoadLocations']
    if ($locations -is [System.Text.Json.Nodes.JsonObject]) { $locations = $locations['$values'] }
    $plugins = $config['DefaultProfile']['Plugins']
    if ($plugins -is [System.Text.Json.Nodes.JsonObject]) { $plugins = $plugins['$values'] }
    $settings = @($config['DevPluginSettings'].AsObject().GetEnumerator() | Where-Object Key -ne '$type')
    if ($locations -isnot [System.Text.Json.Nodes.JsonArray] -or $plugins -isnot [System.Text.Json.Nodes.JsonArray] -or
        $locations.AsArray().Count -or $plugins.AsArray().Count -or $settings.Count -or
        $config['DefaultProfile']['id'].ToString() -ne [guid]::Empty.ToString()) {
        throw 'Refusing to replace a nonempty profile. Omit -RestoreMissing to enable existing entries.'
    }
    if (!(Test-Path -LiteralPath "$Trial\Client\game\dxgi.dll") -or
        (Get-FileHash -LiteralPath "$Trial\Client\game\dxgi.dll").Hash -ne $meta.Renderer) {throw 'Not a verified trial.'}
    $dll = if ($meta.Windowless) { "$PSScriptRoot/../artifacts/SurfaceTrial/Plugin/XIVHeadless.dll" }
           else { "$PSScriptRoot/../src/Plugin/bin/Release/net10.0-windows/XIVHeadless.dll" }
    $core = New-TrialPluginConfig -Plugin $dll -McpDll $McpDll -Windowless:([bool]$meta.Windowless)
    $fresh = [System.Text.Json.Nodes.JsonNode]::Parse(($core | ConvertTo-Json -Depth 8))
    foreach ($key in 'DevPluginSettings','DevPluginLoadLocations','DevMode') {
        $config[$key] = $fresh[$key].DeepClone()
    }
    $config['DefaultProfile']['Plugins'] = $fresh['DefaultProfile']['Plugins'].DeepClone()
    if ($meta.Windowless) { $config['IsDisableViewport'] = $fresh['IsDisableViewport'].DeepClone() }
}
$enabled = @()
$installed = $config['DefaultProfile']['Plugins']
if ($installed -is [System.Text.Json.Nodes.JsonObject]) { $installed = $installed['$values'] }
foreach ($entry in $installed.AsArray()) {
    $name = $entry['InternalName'].ToString()
    if ($name -notin 'XIVHeadless','DalamudMCP') {continue}
    $id = $entry['WorkingPluginId'].ToString()
    foreach ($setting in $config['DevPluginSettings'].AsObject().GetEnumerator()) {
        if ($setting.Key -eq '$type' -or $setting.Value['WorkingPluginId'].ToString() -ne $id) {continue}
        if ([IO.Path]::GetFileName($setting.Key) -ne "$name.dll" -or !(Test-Path -LiteralPath $setting.Key)) {
            throw 'Trial plugin path mismatch'
        }
        $entry['IsEnabled']=[System.Text.Json.Nodes.JsonValue]::Create($true)
        $setting.Value['StartOnBoot']=[System.Text.Json.Nodes.JsonValue]::Create($true)
        $enabled+=$name
        break
    }
}
if ($enabled -notcontains 'XIVHeadless') {throw 'Trial plugin settings were not initialized'}
$backup = Join-Path $Trial 'dalamudConfig.before-enabling.json'
if (!(Test-Path $backup)) {Copy-Item -LiteralPath $path -Destination $backup}
$json = $config.ToJsonString()
$null = Read-TrialPluginConfig -Json $json
$temp = Join-Path (Split-Path $path) ("dalamudConfig-" + [guid]::NewGuid().ToString('N') + ".tmp")
[IO.File]::WriteAllText($temp, $json)
[IO.File]::Move($temp, $path, $true)
"Test profile enabled: " + ($enabled -join ', ')
