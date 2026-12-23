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

function Assert-TrialMcpSessionAccess([string]$Trial) {
    $path = Join-Path $Trial 'Profile/pluginConfigs/DalamudMCP.json'
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
        throw 'Configure the isolated DalamudMCP session permissions before starting Windowless.'
    }
    $config = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -AsHashtable
    foreach ($scope in 'session.enter','session.exit') {
        if (!$config.CapabilityPolicies -or [string]$config.CapabilityPolicies[$scope].Access -notin '2','Allow') {
            throw "Windowless needs an explicit Allow for $scope in the trial DalamudMCP settings."
        }
    }
}

function Get-TrialMcpPipe([string]$Trial, [int]$GameId) {
    $file = Join-Path $Trial 'Profile/pluginConfigs/DalamudMCP/active-instance.json'
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { return }
    $record = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    if ($record.ProcessId -ne $GameId -or $record.PipeName -cnotmatch "^DalamudMCP\.$GameId\.[0-9a-f]{8}\z") { return }
    return $record.PipeName
}

function Invoke-TrialSession {
    param([string]$Cli, [string]$Trial, [Diagnostics.Process]$Game, [string]$Pipe,
          [ValidateSet('enter','verify','exit','exit-lobby')][string]$Action, [string]$Name)
    if ($Game.HasExited -or !$Pipe -or $Pipe -cne (Get-TrialMcpPipe $Trial $Game.Id)) {
        throw 'Trial MCP instance changed. No request sent.'
    }
    $parameters = switch ($Action) {
        'enter'      { 'session','enter','--character',$Name }
        'verify'     { 'session','enter','--character',$Name,'--verify-only','true' }
        'exit'       { 'session','exit','--character',$Name }
        'exit-lobby' { 'session','exit','--from-lobby','true' }
    }
    $json = & $Cli --pipe $Pipe @parameters --json 2>$null
    if ($LASTEXITCODE) { throw "DalamudMCP session $Action unavailable. Check the trial plugin version and capability settings." }
    $result = $json | ConvertFrom-Json
    if (!$result.succeeded) { throw "DalamudMCP session $Action stopped. $($result.reason)" }
    return $result.step
}
