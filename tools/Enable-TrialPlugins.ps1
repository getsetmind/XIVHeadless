#requires -Version 7
[CmdletBinding()]
param([string]$Trial = "$env:LOCALAPPDATA\XIVHeadless\Trial")
$ErrorActionPreference='Stop'
$Trial=(Resolve-Path -LiteralPath $Trial).Path
if (!(Test-Path "$Trial/trial.json")) {throw 'Expected trial metadata'}
if (Get-Process ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq "$Trial\Client\game\ffxiv_dx11.exe") {
    throw 'Exit the test game first'
}
$path = Join-Path $Trial 'Profile\dalamudConfig.json'
$config = [System.Text.Json.Nodes.JsonNode]::Parse([IO.File]::ReadAllText($path))
$enabled = @()
foreach ($entry in $config['DefaultProfile']['Plugins']['$values'].AsArray()) {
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
[IO.File]::WriteAllText($path, $config.ToJsonString())
"Test profile enabled: " + ($enabled -join ', ')
