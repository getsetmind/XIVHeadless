#requires -Version 7
[CmdletBinding()]
param(
    [ValidateSet('Status','Verify','Exit')][string]$Action = 'Status',
    [string]$Character,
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
$json = & $xh --pid $game.Id status 2>$null
if ($LASTEXITCODE) {
    if ($Action -ne 'Status') {throw 'No response from the trial plugin. No action taken.'}
    # A missing plugin still permits a read-only report on this startup.
    # Never treat log lines as authorization for a game command or proof of world entry.
    $log = Join-Path $Trial 'Client/game/ReShade.log'
    $start = $game.StartTime.AddSeconds(-1)
    $evidence = $false
    $size = $null
    if ((Test-Path -LiteralPath $log) -and (Get-Item -LiteralPath $log).LastWriteTime -ge $start -and
        (Get-FileHash -LiteralPath "$Trial/Client/game/dxgi.dll").Hash -eq $meta.Renderer) {
        $lines = @(Get-Content -LiteralPath $log | Where-Object { $_ -match 'XIVHeadless:' })
        $surface = @($lines -match 'requested windowless FFXIVGAME surface \([AW]\), allocated=1\.')
        $chains = @($lines -match 'XIVHeadless: composition chain ')
        if ($surface.Count -eq 1 -and $chains.Count -eq 1 -and
            $chains[0] -match 'composition chain ([1-9]\d*x[1-9]\d*), OutputWindow=NULL, FFXIVGAME windows=0\.' -and
            ($lines -match 'WARP device created, tag status 00000000')) {
            $size = $Matches[1]
            $evidence = $true
        }
    }
    $game.Refresh()
    if ($game.HasExited) {throw 'Trial exited during startup checks.'}
    $noMain = $game.MainWindowHandle -eq [IntPtr]::Zero
    [pscustomobject]@{
        Pid=$game.Id; Plugin='Unavailable'; World='Unverified'; NoMainWindow=$noMain
        WindowlessAtStartup=($evidence -and $noMain); InitialSurface=$size
    } | Format-List
    return
}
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
. "$PSScriptRoot/Trial-Mcp.ps1"
$cli = Get-TrialMcpCli $Trial
$pipe = Get-TrialMcpPipe $Trial $game.Id
if ($state.phase -eq 'world') {
    if (!$PSBoundParameters.ContainsKey('Character')) {
        $Character = (Get-Content -LiteralPath "$PSScriptRoot/../Character.user" -Raw).TrimEnd([char[]]"`r`n")
    }
    if ($Character -cnotmatch "\A[A-Za-z][A-Za-z'-]{0,13}[A-Za-z] [A-Za-z][A-Za-z'-]{0,13}[A-Za-z]\z" -or
        $Character.Length -gt 21) {throw 'Expected a character display name only.'}
    $result = Invoke-TrialSession $cli $Trial $game $pipe exit $Character
} elseif ($state.phase -eq 'title') {
    $result = Invoke-TrialSession $cli $Trial $game $pipe exit-lobby
} else {
    throw 'Wait until the game is out of loading screens.'
}
if ($result -ne 'exit-requested') {throw 'Normal exit request was declined.'}
Write-Host 'DalamudMCP requested a normal game exit.'
if (!$game.WaitForExit(90000)) {throw 'Exit request sent. The game is still running. No process was forced to close.'}
Write-Host 'The windowless trial exited.'
