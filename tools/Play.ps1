#requires -Version 7
[CmdletBinding()]
param(
    [string]$Character,
    [ValidateSet('Switch','Warp')][string]$Mode = 'Switch',
    [string]$Trial,
    [switch]$Windowless,
    [switch]$ManualLogin,
    [switch]$KeepWindow,
    [switch]$Hold
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath "$PSScriptRoot/..").Path
if (!$Trial) { $Trial = Join-Path "$env:LOCALAPPDATA\XIVHeadless" $(if ($Windowless) {'Windowless'} else {'Trial'}) }
$meta = Get-Content -LiteralPath "$Trial/trial.json" -Raw | ConvertFrom-Json
if ([bool]$meta.Windowless -ne [bool]$Windowless) {throw 'Trial type mismatch. Check -Trial and -Windowless.'}
if ($Windowless) {
    if ($KeepWindow -or ($PSBoundParameters.ContainsKey('Mode') -and $Mode -ne 'Warp')) {throw 'Windowless mode requires WARP without a game window.'}
    $Mode = 'Warp'
    $ManualLogin = $true
    $observerDir = "$root/artifacts/SurfaceTrial/Observer"
} else {
    $observerDir = "$root/src/Observer/bin/Release/net10.0-windows"
}
if (!$PSBoundParameters.ContainsKey('Character') -and (Test-Path -LiteralPath "$root/Character.user")) {
    $Character = (Get-Content -LiteralPath "$root/Character.user" -Raw).TrimEnd([char[]]"`r`n")
}
if (!$Character -or $Character.Length -gt 21 -or
    $Character -cnotmatch "\A[A-Za-z][A-Za-z'-]{0,13}[A-Za-z] [A-Za-z][A-Za-z'-]{0,13}[A-Za-z]\z") {
    throw 'Specify only a character display name with -Character "First Last" or in Character.user.'
}
$xh = (Resolve-Path -LiteralPath "$observerDir/xh.exe").Path
$exe = (Resolve-Path -LiteralPath "$Trial/Client/game/ffxiv_dx11.exe").Path
$backend = if ($Mode -eq 'Switch') { 'hardware' } else { 'warp' }

function Get-TrialGame {
    $games = @(Get-Process -Name ffxiv_dx11 -ErrorAction SilentlyContinue)
    if (!$games.Count) { return }
    if ($games.Count -ne 1 -or $games[0].Path -ne $exe) {
        throw 'A different game or multiple sessions are open. Left them unchanged.'
    }
    return $games[0]
}

. "$PSScriptRoot/Trial-Mcp.ps1"
$cli = Get-TrialMcpCli $Trial
$game = Get-TrialGame
if (!$game) {
    if ($Windowless) { Assert-TrialMcpSessionAccess $Trial }
    if (Get-Process -Name XIVLauncher -ErrorAction SilentlyContinue) {
        throw 'XIVLauncher is already running. Finish authentication there first and run Play again once the trial game has started.'
    }
    & "$PSScriptRoot/Update-TrialRenderer.ps1" -Trial $Trial
    & "$PSScriptRoot/Start-Trial.ps1" -Mode $Mode -Trial $Trial -KeepWindow:$KeepWindow -ManualLogin:$ManualLogin
    Write-Host 'Complete authentication in XIVLauncher. Waiting for the trial game. Ctrl+C cancels this wait.'
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while (!$game -and $timer.Elapsed.TotalMinutes -lt 10) {
        Start-Sleep -Milliseconds 750
        $game = Get-TrialGame
        if (!$game -and $timer.Elapsed.TotalSeconds -gt 15 -and
            !(Get-Process -Name XIVLauncher -ErrorAction SilentlyContinue)) {
            throw 'Launcher closed before the trial game started. No retry.'
        }
    }
    if (!$game) { throw 'Timed out waiting for the trial game. No retry.' }
} else {
    Write-Host "Using existing trial PID $($game.Id)."
}

function Get-PlayState {
    if ($game.HasExited) { throw 'The trial game exited. No retry.' }
    $snapshot = & $xh --pid $game.Id status 2>$null
    if (!$LASTEXITCODE) { return ($snapshot | ConvertFrom-Json) }
}

$timer = [Diagnostics.Stopwatch]::StartNew()
do {
    $state = Get-PlayState
    $pipe = Get-TrialMcpPipe $Trial $game.Id
    if ($pipe -and $state.graphics.draw.backend -and (!$Windowless -or $state.graphics.windowless)) { break }
    Start-Sleep -Milliseconds 750
} while ($timer.Elapsed.TotalSeconds -lt 120)
if (!$state.graphics.draw.backend) {
    if ($Windowless) { & "$PSScriptRoot/Windowless.ps1" -Trial $Trial -Action Status }
    throw 'Trial renderer not ready. Check the game and the XIVHeadless plugin.'
}
if ($state.graphics.draw.backend -ne $backend) { throw 'The running trial uses a different renderer. Left it unchanged.' }
if ($Windowless -and !$state.graphics.windowless) {throw 'No valid windowless surface. Stopped before character selection.'}
if (!$pipe) { throw 'No matching DalamudMCP instance. No session action sent.' }
$timer.Restart()
$previous = ''
do {
    if ($timer.Elapsed.TotalMinutes -gt 12) { throw 'MCP world entry timed out. Game left running.' }
    if ($Windowless -and !$state.graphics.windowless) { throw 'Windowless surface lost.' }
    $step = Invoke-TrialSession $cli $Trial $game $pipe enter $Character
    if ($step -notin 'waiting','started','focused','selected','confirmed','arrived') { throw 'Unexpected MCP response.' }
    if ($step -ne $previous) { Write-Host "DalamudMCP: $step"; $previous = $step }
    if ($step -eq 'arrived') { break }
    Start-Sleep -Milliseconds 1200
    $state = Get-PlayState
} while ($true)
if (($Hold -or $Windowless) -and $state.phase -eq 'world' -and $state.graphics.state -eq 'blank' -and
    $state.graphics.draw.active) {
    if ($Windowless) {
        & $xh --pid $game.Id verify-surface
        if ($LASTEXITCODE) { throw 'Existing windowless session could not be verified.' }
    }
    Write-Host 'Drawing is already paused. Existing controller left in place.'
    return
}
if ($Hold -or $Windowless) {
    $timer.Restart()
    $stable = [Diagnostics.Stopwatch]::new()
    do {
        Start-Sleep -Milliseconds 750
        $state = Get-PlayState
        if ($state.phase -eq 'world' -and $state.graphics.state -eq 'normal' -and
            (!$Windowless -or ($state.graphics.windowless -and !$state.missing.Count)) -and
            $state.conditions.Count -eq 1 -and $state.conditions[0] -eq 'NormalConditions') {
            if (!$stable.IsRunning) { $stable.Start() }
            if ($stable.ElapsedMilliseconds -ge 3200) { break }
        } else {
            $stable.Reset()
        }
        if ($timer.Elapsed.TotalSeconds -gt 30) { throw 'Game not idle. Drawing left on.' }
    } while ($true)
    # Recheck identity after the wait without allowing any new lobby action.
    if ((Invoke-TrialSession $cli $Trial $game $pipe verify $Character) -ne 'arrived') {
        throw 'Character changed. Drawing left on.'
    }
}
if ($Windowless) {
    & $xh --pid $game.Id verify-surface
    if ($LASTEXITCODE) { throw 'The windowless game could not be verified.' }
    Write-Host 'Use WindowlessStatus.cmd to check or ExitWindowless.cmd to request a normal game exit.'
}
if ($Hold) {
    & $xh --pid $game.Id hold
    if ($LASTEXITCODE) { throw 'Draw suppression stopped.' }
}
