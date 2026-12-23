#requires -Version 7
[CmdletBinding()]
param([string]$Trial = "$env:LOCALAPPDATA\XIVHeadless\Windowless")
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Trial-Mcp.ps1"
$exe = (Resolve-Path -LiteralPath "$Trial/Client/game/ffxiv_dx11.exe").Path
$games = @(Get-Process -Name ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq $exe)
if ($games.Count -ne 1) { throw 'Expected exactly one running trial.' }
$cli = Get-TrialMcpCli $Trial
$pipe = Get-TrialMcpPipe $Trial $games[0].Id
if (!$pipe -or $games[0].HasExited) { throw 'Trial MCP instance unavailable.' }
# Stdout is reserved for JSON-RPC. Do not attach to a replacement instance.
& $cli --pipe $pipe serve mcp
exit $LASTEXITCODE
