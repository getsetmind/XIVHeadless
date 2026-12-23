#requires -Version 7
[CmdletBinding()]
param(
    [ValidateSet('Load','Unload','Reload','Status')] [string]$Action = 'Status',
    [string]$Cli = "$PSScriptRoot/../../DalamudMCP/src/DalamudMCP.Cli/bin/Release/net10.0/DalamudMCP.Cli.exe"
)
$ErrorActionPreference = 'Stop'
$Cli = (Resolve-Path -LiteralPath $Cli).Path
function Invoke-LocalMcp([string[]]$Options) {
    $result = & $Cli @Options --json
    if ($LASTEXITCODE) {throw "MCP failed. $result"}
    $data = $result | ConvertFrom-Json
    if (!$data.success) {throw $data.summaryText}
    $data
}
$plugins = @( (Invoke-LocalMcp @('plugin','list','--query','XIVHeadless')).items | Where-Object internalName -eq 'XIVHeadless' )
if ($Action -eq 'Status') { $plugins; return }
if ($plugins.Count -gt 1) { throw 'Ambiguous registration' }
if (!$plugins.Count) {
    if ($Action -ne 'Load') {throw 'XIVHeadless is not registered in this session'}
    $dll = (Resolve-Path "$PSScriptRoot/../src/Plugin/bin/Release/net10.0-windows/XIVHeadless.dll").Path
    $options = @('plugin','register-dev','--plugin-name','XIVHeadless','--dll-path',$dll,'--expected-sha256',(Get-FileHash $dll).Hash)
    $null = Invoke-LocalMcp ($options + @('--dry-run','true'))
    (Invoke-LocalMcp $options).summaryText
}
$options = @('plugin','lifecycle','--plugin-name','XIVHeadless','--action',$Action.ToLowerInvariant())
$null = Invoke-LocalMcp ($options + @('--dry-run','true'))
(Invoke-LocalMcp $options).summaryText
