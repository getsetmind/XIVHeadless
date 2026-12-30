#requires -Version 7
. "$PSScriptRoot/Trial-PluginConfig.ps1"
# Resolve only the packaged CLI of this profile's enabled development plugin.
# Every call pins its named pipe. Never fall back to a global active client.
function Get-TrialMcpCli([string]$Trial) {
    $cfg = Read-TrialPluginConfig (Get-Content -LiteralPath "$Trial/Profile/dalamudConfig.json" -Raw)
    $dll = Get-TrialPluginPath $cfg 'DalamudMCP'
    return (Resolve-Path -LiteralPath (Join-Path (Split-Path $dll) 'server/DalamudMCP.Cli.exe') -ErrorAction Stop).Path
}

function Get-TrialMcpPipe([string]$Trial, [int]$GameId) {
    $file = Join-Path $Trial 'Profile/pluginConfigs/DalamudMCP/active-instance.json'
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { return }
    $record = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    if ($record.ProcessId -ne $GameId -or $record.PipeName -cnotmatch "^DalamudMCP\.$GameId\.[0-9a-f]{8}\z") { return }
    return $record.PipeName
}
