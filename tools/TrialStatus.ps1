#requires -Version 7
[CmdletBinding()]
param([string]$Trial = "$env:LOCALAPPDATA\XIVHeadless\Trial")
$ErrorActionPreference = 'Stop'
$exe = Join-Path $Trial 'Client/game/ffxiv_dx11.exe'
$games = @(Get-Process -Name ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq $exe)
if ($games.Count -ne 1) {
    if (!$games.Count) {'Test game not running.'} else {'More than one test game. Use xh --pid <PID> status.'}
    return
}
$p = $games[0]
$log = Join-Path $Trial 'Client/game/ReShade.log'
$dalamud = Join-Path $Trial 'Profile/dalamud.log'
# Read each current log once. Keep only the names of the matched steps.
function Get-BootSteps([string]$File, [Collections.IDictionary]$Patterns) {
    $steps = [ordered]@{}
    $expressions = foreach ($key in $Patterns.Keys) {
        $steps[$key] = $false
        "(?<$key>$($Patterns[$key]))"
    }
    $item = Get-Item -LiteralPath $File -ErrorAction SilentlyContinue
    if (!$item -or $item.LastWriteTime -lt $p.StartTime.AddSeconds(-1)) {return $steps}
    Select-String -LiteralPath $File -Pattern ($expressions -join '|') -AllMatches | ForEach-Object {
        foreach ($group in $_.Matches.Groups) {
            if ($group.Success -and $group.Name -ne '0') { $steps[$group.Name] = $true }
        }
    }
    return $steps
}
$renderer = Get-BootSteps $log ([ordered]@{
    switchCreated='XIVHeadless: D3D11 switchable device created, tag status 00000000'
    warpCreated='XIVHeadless: D3D11 WARP device created, tag status 00000000'
    nullRequested='XIVHeadless: requesting D3D11 NULL'
    nullCreated='XIVHeadless: D3D11 NULL device created, tag status 00000000'
    outputFallback='XIVHeadless: desktop output selected'
    resized='Redirecting IDXGISwapChain::ResizeBuffers'
})
$plugin = Get-BootSteps $dalamud ([ordered]@{
    pluginsReady='Loaded plugins on boot'
    frameworkReady='LoadPluginsSync\(FrameworkTickSync\).*?START'
    enabled='XIVHeadless defaultState: .*?loadPlugin: true'
})
$enabled = $plugin.enabled
$plugin.Remove('enabled')
$session = [ordered]@{ pid=$p.Id; elapsed=[int]((Get-Date)-$p.StartTime).TotalSeconds }
[pscustomobject]($session + $renderer + $plugin) | Format-List
if ($enabled) {
    $snap = & "$PSScriptRoot/../xh.cmd" --pid $p.Id status | ConvertFrom-Json
    if ($null -ne $snap) {
        $snap | Select-Object pid,phase,lobbyScreen,frame,graphics,missing,@{n='open';e={$_.dialogs.addon}} | ConvertTo-Json -Depth 4
        . "$PSScriptRoot/Trial-Mcp.ps1"
        $pipe = Get-TrialMcpPipe $Trial $p.Id
        if (!$pipe) {return}
        try { $cli = Get-TrialMcpCli $Trial }
        catch { Write-Warning "Trial MCP unavailable. $($_.Exception.Message)"; return }
        $state = & $cli --pipe $pipe session state --json | ConvertFrom-Json
        if ($LASTEXITCODE -eq 0) {
            $state | Select-Object screen,loggedIn,playerReady,dialogAddons | ConvertTo-Json -Compress
        }
    }
}
