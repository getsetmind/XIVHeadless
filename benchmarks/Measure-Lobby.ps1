#requires -Version 7
# Measure one already-running game. Never switch scenes or change its rendering state.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][int]$GamePid,
    [ValidateRange(8,600)][int]$Seconds=24,
    [string]$Observer="$PSScriptRoot/../artifacts/SurfaceTrial/Observer/xh.exe"
)
$ErrorActionPreference='Stop'
$game=Get-Process -Id $GamePid
if ($game.ProcessName -ne 'ffxiv_dx11') {throw 'Expected a game PID'}
$timer=[Diagnostics.Stopwatch]::StartNew()
function Read-LobbySample {
    if ($game.HasExited) {throw 'Game exited'}
    $w=& $Observer --pid $GamePid status | ConvertFrom-Json
    if ($LASTEXITCODE -or $w.pid -ne $GamePid -or $w.phase -ne 'title' -or $w.conditions.Count -or
        $w.missing.Count -or !$w.graphics.windowless -or $w.graphics.draw.active) {throw 'Expected an idle windowless lobby'}
    $game.Refresh()
    [pscustomobject]@{
        scene=if ($w.dialogs.text -contains '90002') {'90002'} elseif ($w.lobbyScreen -eq 'title') {'title'} else {throw 'Unexpected lobby'}
        state=$w.graphics.state
        time=$timer.Elapsed.TotalSeconds
        frame=$w.frame
        presents=$w.graphics.draw.presents
        forwarded=$w.graphics.draw.forwardedDraws
        skipped=$w.graphics.draw.skippedDraws
        cpu=$game.TotalProcessorTime.TotalSeconds
        privateMiB=$game.PrivateMemorySize64/1MB
    }
}
$a=Read-LobbySample
$b=$a
for ($i=2; $i -le $Seconds+1; $i+=2) {
    $delay=1000*[Math]::Min($i,$Seconds)-$timer.ElapsedMilliseconds
    if ($delay -gt 0) {Start-Sleep -Milliseconds $delay}
    $s=Read-LobbySample
    if ($s.scene -ne $a.scene -or $s.state -ne $a.state -or $s.frame -le $b.frame -or
        $s.presents -le $b.presents -or $s.forwarded -ne $a.forwarded) {throw 'Scene, rendering or frame progress changed'}
    $b=$s
}
$dt=$b.time-$a.time
[pscustomobject]@{
    scene=$a.scene
    state=$a.state
    seconds=[Math]::Round($dt,3)
    cpuPercent=[Math]::Round(100*($b.cpu-$a.cpu)/$dt/[Environment]::ProcessorCount,3)
    framesPerSecond=[Math]::Round(($b.frame-$a.frame)/$dt,2)
    presents=$b.presents-$a.presents
    skippedPerPresent=[Math]::Round(($b.skipped-$a.skipped)/($b.presents-$a.presents),2)
    privateMiB=[Math]::Round($b.privateMiB,1)
}
