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
function Test-BootStep([string]$File,[string]$Pattern) {
    if (!(Test-Path -LiteralPath $File) -or (Get-Item -LiteralPath $File).LastWriteTime -lt $p.StartTime.AddSeconds(-1)) {return $false}
    return [bool](Select-String -LiteralPath $File -Pattern $Pattern -Quiet)
}
[pscustomobject]@{
    pid=$p.Id
    elapsed=[int]((Get-Date)-$p.StartTime).TotalSeconds
    switchCreated=Test-BootStep $log 'XIVHeadless: D3D11 switchable device created, tag status 00000000'
    warpCreated=Test-BootStep $log 'XIVHeadless: D3D11 WARP device created, tag status 00000000'
    nullRequested=Test-BootStep $log 'XIVHeadless: requesting D3D11 NULL'
    nullCreated=Test-BootStep $log 'XIVHeadless: D3D11 NULL device created, tag status 00000000'
    outputFallback=Test-BootStep $log 'XIVHeadless: desktop output selected'
    resized=Test-BootStep $log 'Redirecting IDXGISwapChain::ResizeBuffers'
    pluginsReady=Test-BootStep $dalamud 'Loaded plugins on boot'
    frameworkReady=Test-BootStep $dalamud 'LoadPluginsSync\(FrameworkTickSync\).*START'
} | Format-List
if (Test-BootStep $dalamud 'XIVHeadless defaultState: .*loadPlugin: true') {
    $snap = & "$PSScriptRoot/../xh.cmd" --pid $p.Id status | ConvertFrom-Json
    if ($null -ne $snap) {
        $snap | Select-Object pid,phase,lobbyScreen,frame,graphics,missing,@{n='open';e={$_.dialogs.addon}} | ConvertTo-Json -Depth 4
        $clientInfo=Join-Path $Trial 'Profile/pluginConfigs/DalamudMCP/active-instance.json'
        $cli="$PSScriptRoot/../../DalamudMCP/src/DalamudMCP.Cli/bin/Release/net10.0/DalamudMCP.Cli.exe"
        if ((Test-Path $clientInfo) -and (Test-Path $cli)) {
            $instance=Get-Content -LiteralPath $clientInfo -Raw | ConvertFrom-Json
            if ($instance.processId -eq $p.Id -and $instance.pipeName -match "^DalamudMCP\.$($p.Id)\.[a-f0-9]{8}$") {
                $state=& $cli --pipe $instance.pipeName session state --json | ConvertFrom-Json
                if ($LASTEXITCODE -eq 0) {
                    $state | Select-Object screen,loggedIn,playerReady,dialogAddons | ConvertTo-Json -Compress
                }
            }
        }
    }
}
