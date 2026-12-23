#requires -Version 7
function New-TrialPluginConfig {
    param([Parameter(Mandatory)][string]$Plugin, [string]$McpDll, [switch]$Windowless, [string[]]$ExtraPlugin = @())
    $paths = @((Resolve-Path -LiteralPath $Plugin).Path)
    if ($McpDll -and (Test-Path -LiteralPath $McpDll -PathType Leaf)) {
        $paths += (Resolve-Path -LiteralPath $McpDll).Path
    }
    foreach ($file in $ExtraPlugin) {
        $item = Get-Item -LiteralPath $file -ErrorAction Stop
        if ($item.PSIsContainer -or $item.Extension -ne '.dll' -or
            ($paths | Where-Object { [IO.Path]::GetFileName($_) -eq $item.Name })) {
            throw 'Expected distinct plugin DLLs.'
        }
        $paths += $item.FullName
    }
    $locations = @()
    $settings = [ordered]@{}
    $plugins = @()
    foreach ($path in $paths) {
        $id = [guid]::NewGuid().ToString()
        $locations += [ordered]@{Path=$path; IsEnabled=$true}
        $settings[$path] = [ordered]@{StartOnBoot=$true; WorkingPluginId=$id; AutomaticReloading=$false}
        $plugins += [ordered]@{InternalName=[IO.Path]::GetFileNameWithoutExtension($path); WorkingPluginId=$id; IsEnabled=$true}
    }
    # Json.NET expects the metadata before data on abstract ProfileModel.
    # A regular PowerShell hashtable can put $type after the first data field.
    $config = [ordered]@{
        DevPluginLoadLocations=$locations
        DevMode=$true
        DevPluginSettings=$settings
        DefaultProfile=[ordered]@{
            '$type'='Dalamud.Plugin.Internal.Profiles.ProfileModelV1, Dalamud'
            id=[guid]::Empty.ToString()
            n='DEFAULT'
            e=$true
            Plugins=$plugins
        }
    }
    if ($Windowless) { $config.IsDisableViewport = $true }
    return $config
}

function Assert-TrialProfileType {
    param([Parameter(Mandatory)][string]$Json)
    $document = [System.Text.Json.JsonDocument]::Parse($Json)
    try {
        $first = $document.RootElement.GetProperty('DefaultProfile').EnumerateObject() | Select-Object -First 1
        if ($first.Name -cne '$type' -or $first.Value.GetString() -cne 'Dalamud.Plugin.Internal.Profiles.ProfileModelV1, Dalamud') {
            throw 'The first DefaultProfile property must declare the Dalamud profile type. Repair the trial before starting.'
        }
    } finally { $document.Dispose() }
}
