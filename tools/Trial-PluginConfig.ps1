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

function Read-TrialPluginConfig([string]$Json) {
    $config = $Json | ConvertFrom-Json -AsHashtable
    $profile = $config.DefaultProfile
    # ConvertFrom-Json preserves dictionary order from PowerShell 7.3 onward.
    if ($PSVersionTable.PSVersion -ge [version]'7.3') {
        $first = $profile.psbase.Keys | Select-Object -First 1
    } else {
        $document = [System.Text.Json.JsonDocument]::Parse($Json)
        try { $first = ($document.RootElement.GetProperty('DefaultProfile').EnumerateObject() | Select-Object -First 1).Name }
        finally { $document.Dispose() }
    }
    if ($first -cne '$type' -or $profile['$type'] -cne 'Dalamud.Plugin.Internal.Profiles.ProfileModelV1, Dalamud') {
        throw 'The first DefaultProfile property must declare the Dalamud profile type. Repair the trial before starting.'
    }
    # New profiles use arrays. Dalamud may save them in Json.NET wrappers.
    if ($profile.Plugins -is [Collections.IDictionary]) { $profile.Plugins = $profile.Plugins['$values'] }
    if ($config.DevPluginLoadLocations -is [Collections.IDictionary]) {
        $config.DevPluginLoadLocations = $config.DevPluginLoadLocations['$values']
    }
    return $config
}

function Get-TrialPluginPath($Config, [string]$Name) {
    $plugins = @($Config.DefaultProfile.Plugins | Where-Object { $_.InternalName -ceq $Name -and $_.IsEnabled })
    $locations = @($Config.DevPluginLoadLocations | Where-Object {
        $_.IsEnabled -and [IO.Path]::GetFileName($_.Path) -eq "$Name.dll"
    })
    if (!$Config.DevMode -or $Config.PluginSafeMode -or !$Config.DefaultProfile.e -or $plugins.Count -ne 1 -or $locations.Count -ne 1) {
        throw "Enable one $Name plugin in the trial profile."
    }
    $dll = $locations[0].Path
    $settings = $Config.DevPluginSettings[$dll]
    if (!$settings.StartOnBoot -or !$settings.WorkingPluginId -or $settings.WorkingPluginId -ne $plugins[0].WorkingPluginId -or
        !(Test-Path -LiteralPath $dll -PathType Leaf)) { throw "Invalid trial $Name registration." }
    return $dll
}
