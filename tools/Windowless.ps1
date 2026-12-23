#requires -Version 7
[CmdletBinding()]
param(
    [ValidateSet('Status','Verify','Exit')][string]$Action = 'Status',
    [string]$Trial = "$env:LOCALAPPDATA\XIVHeadless\Windowless"
)
$ErrorActionPreference = 'Stop'
$xh = (Resolve-Path -LiteralPath "$PSScriptRoot/../artifacts/SurfaceTrial/Observer/xh.exe").Path
$meta = Get-Content -LiteralPath "$Trial/trial.json" -Raw | ConvertFrom-Json
if ($meta.Windowless -ne $true) { throw 'Expected a windowless trial.' }
$exe = (Resolve-Path -LiteralPath "$Trial/Client/game/ffxiv_dx11.exe").Path
$games = @(Get-Process -Name ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq $exe)
if ($games.Count -eq 0 -and $Action -eq 'Status') {Write-Host 'The windowless trial is not running.'; return}
if ($games.Count -ne 1) { throw 'Expected exactly one windowless trial. No action taken.' }
$game = $games[0]
$json = & $xh --pid $game.Id status
if ($LASTEXITCODE) { throw 'No status from the trial plugin yet.' }
$state = $json | ConvertFrom-Json
if ($state.pid -ne $game.Id -or $game.HasExited) {throw 'Trial process changed.'}
$g = $state.graphics
if ($Action -eq 'Status') {
    [pscustomobject]@{
        Pid=$state.pid; Phase=$state.phase; Lobby=$state.lobbyScreen; Area=$state.territory
        Nearby=$state.nearby.Count; Frame=$state.frame; Backend=$g.draw.backend; Rendering=$g.state
        Windowless=$g.windowless; Hidden=$g.hiddenByPlugin; GameWindows=$g.surface.liveGameWindows
        OutputIsNull=$g.surface.outputIsNull; SurfaceFrame=$g.surface.frame
    } | Format-List
    return
}
if (!$g.windowless) {throw 'No positive windowless evidence. No action taken.'}
if ($Action -eq 'Verify') {
    & $xh --pid $game.Id verify-surface
    if ($LASTEXITCODE) {throw 'Could not verify live windowless gameplay.'}
    return
}
& $xh --pid $game.Id exit-windowless
if ($LASTEXITCODE) {throw 'Normal exit request was declined.'}
if (!$game.WaitForExit(90000)) {throw 'Exit request sent. The game is still running. No process was forced to close.'}
Write-Host 'The windowless trial exited.'
