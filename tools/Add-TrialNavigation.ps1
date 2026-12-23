#requires -Version 7
[CmdletBinding()]
param(
    [string]$Trial = "$env:LOCALAPPDATA\XIVHeadless\Windowless",
    [string]$Source = "$env:APPDATA\XIVLauncher\installedPlugins\vnavmesh\1.2.3.13",
    [string]$Cache = "$env:APPDATA\XIVLauncher\pluginConfigs\vnavmesh\meshcache"
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Trial-PluginConfig.ps1"
$Trial = (Resolve-Path -LiteralPath $Trial).Path
$meta = Get-Content -LiteralPath "$Trial/trial.json" -Raw | ConvertFrom-Json
if (!$meta.Windowless -or (Get-FileHash -LiteralPath "$Trial/Client/game/dxgi.dll").Hash -ne $meta.Renderer) {
    throw 'Expected an isolated windowless trial.'
}
if (Get-Process -Name ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq "$Trial\Client\game\ffxiv_dx11.exe") {
    throw 'Exit the windowless trial before adding navigation.'
}
if (!(Test-Path -LiteralPath "$Source/vnavmesh.dll" -PathType Leaf)) {throw 'Missing navigation assembly.'}
$manifest = Get-Content -LiteralPath "$Source/vnavmesh.json" -Raw | ConvertFrom-Json
if ($manifest.InternalName -cne 'vnavmesh' -or $manifest.DalamudApiLevel -ne 15 -or
    $manifest.AssemblyVersion -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw 'Unexpected navigation package.' }
$dest = Join-Path $Trial "Addons/vnavmesh/$($manifest.AssemblyVersion)"
$dll = Join-Path $dest 'vnavmesh.dll'
$jsonPath = "$Trial/Profile/dalamudConfig.json"
$json = [IO.File]::ReadAllText($jsonPath)
Assert-TrialProfileType $json
$cfg = [System.Text.Json.Nodes.JsonNode]::Parse($json)
$locations = $cfg['DevPluginLoadLocations']
if ($locations -is [System.Text.Json.Nodes.JsonObject]) { $locations = $locations['$values'] }
$plugins = $cfg['DefaultProfile']['Plugins']
if ($plugins -is [System.Text.Json.Nodes.JsonObject]) { $plugins = $plugins['$values'] }
if (!$cfg['DevMode'].GetValue[bool]() -or !$cfg['DevPluginSettings'].AsObject().ContainsKey((Resolve-Path -LiteralPath "$PSScriptRoot/../artifacts/SurfaceTrial/Plugin/XIVHeadless.dll").Path)) { throw 'Verify the trial plugins first.' }
$existing = @($plugins.AsArray() | Where-Object { $_['InternalName'].ToString() -eq 'vnavmesh' })
$paths = @($locations.AsArray() | Where-Object { $_['Path'].ToString() -eq $dll })
$settings = $cfg['DevPluginSettings'][$dll]
if ($existing.Count -or $paths.Count -or $null -ne $settings) {
    if ($existing.Count -ne 1 -or $paths.Count -ne 1 -or $null -eq $settings -or
        !$existing[0]['IsEnabled'].GetValue[bool]() -or !$paths[0]['IsEnabled'].GetValue[bool]() -or
        !$settings['StartOnBoot'].GetValue[bool]() -or
        $existing[0]['WorkingPluginId'].ToString() -ne $settings['WorkingPluginId'].ToString() -or
        !(Test-Path -LiteralPath $dll -PathType Leaf) -or
        (Get-FileHash -LiteralPath $dll).Hash -ne (Get-FileHash -LiteralPath "$Source/vnavmesh.dll").Hash) {
        throw 'A different or incomplete navigation package is already registered.'
    }
    Write-Host 'Trial navigation already registered.'
    return
}
if (Test-Path $dest) {throw 'Choose a clean trial add-on path.'}
$null = New-Item -ItemType Directory -Path $dest -Force
foreach ($file in Get-ChildItem -LiteralPath $Source -File | Where-Object {
    $_.Extension -eq '.dll' -or $_.Name -eq 'vnavmesh.json' -or $_.Name -like '*.deps.json'
}) {
    Copy-Item -LiteralPath $file.FullName -Destination $dest
    if ((Get-FileHash (Join-Path $dest $file.Name)).Hash -ne (Get-FileHash $file.FullName).Hash) {throw 'Package copy mismatch.'}
}
$entry = New-TrialPluginConfig -Plugin $dll -Windowless
$part = [System.Text.Json.Nodes.JsonNode]::Parse(($entry | ConvertTo-Json -Depth 8))
$locations.AsArray().Add($part['DevPluginLoadLocations'][0].DeepClone())
$plugins.AsArray().Add($part['DefaultProfile']['Plugins'][0].DeepClone())
$cfg['DevPluginSettings'][$dll] = $part['DevPluginSettings'][$dll].DeepClone()
if ($Cache -and (Test-Path -LiteralPath $Cache -PathType Container)) {
    $to = Join-Path $Trial 'Profile/pluginConfigs/vnavmesh/meshcache'
    $null = New-Item -ItemType Directory -Path $to -Force
    foreach ($file in Get-ChildItem -LiteralPath $Cache -File -Filter 'ffxiv_fst_f1_twn_f1t1_level_f1t1__*.navmesh') {
        if (!(Test-Path -LiteralPath (Join-Path $to $file.Name))) {Copy-Item -LiteralPath $file.FullName -Destination $to}
    }
}
$backup = Join-Path $Trial 'dalamudConfig.before-navigation.json'
if (!(Test-Path -LiteralPath $backup)) { Copy-Item -LiteralPath $jsonPath -Destination $backup }
$newJson = $cfg.ToJsonString()
Assert-TrialProfileType $newJson
$temp = "$jsonPath.$([guid]::NewGuid().ToString('N')).tmp"
[IO.File]::WriteAllText($temp, $newJson)
[IO.File]::Move($temp, $jsonPath, $true)
Write-Host "Registered vnavmesh $($manifest.AssemblyVersion) in the trial only."
