#requires -Version 7
# Resolve only the packaged CLI of this profile's enabled development plugin.
# Every call pins its named pipe. Never fall back to a global active client.
function Get-TrialMcpCli([string]$Trial) {
    $cfg = Get-Content -LiteralPath "$Trial/Profile/dalamudConfig.json" -Raw | ConvertFrom-Json -AsHashtable
    $plugins = $cfg.DefaultProfile.Plugins
    $locations = $cfg.DevPluginLoadLocations
    if ($plugins -is [Collections.IDictionary]) { $plugins = $plugins['$values'] }
    if ($locations -is [Collections.IDictionary]) { $locations = $locations['$values'] }
    $mcp = @($plugins | Where-Object { $_.InternalName -ceq 'DalamudMCP' -and $_.IsEnabled })
    $paths = @($locations | Where-Object {
        $_.IsEnabled -and [IO.Path]::GetFileName($_.Path) -eq 'DalamudMCP.dll'
    })
    if (!$cfg.DevMode -or $cfg.PluginSafeMode -or !$cfg.DefaultProfile.e -or $mcp.Count -ne 1 -or $paths.Count -ne 1) {
        throw 'Enable one DalamudMCP plugin in the trial profile.'
    }
    $dll = $paths[0].Path
    $settings = $cfg.DevPluginSettings[$dll]
    if (!$settings.StartOnBoot -or !$settings.WorkingPluginId -or $settings.WorkingPluginId -ne $mcp[0].WorkingPluginId -or
        !(Test-Path -LiteralPath $dll -PathType Leaf)) { throw 'Invalid trial MCP registration.' }
    return (Resolve-Path -LiteralPath (Join-Path (Split-Path $dll) 'server/DalamudMCP.Cli.exe') -ErrorAction Stop).Path
}

function Get-TrialMcpPipe([string]$Trial, [int]$GameId) {
    $file = Join-Path $Trial 'Profile/pluginConfigs/DalamudMCP/active-instance.json'
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { return }
    $record = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    if ($record.ProcessId -ne $GameId -or $record.PipeName -cnotmatch "^DalamudMCP\.$GameId\.[0-9a-f]{8}\z") { return }
    return $record.PipeName
}
