#requires -Version 7
# Sample the game, not a viewer process. Do not trim the working set.
[CmdletBinding()]
param(
    [string]$Trial="$env:LOCALAPPDATA\XIVHeadless\Windowless",
    [ValidateRange(1,100)][int]$Cycles=6,
    [ValidateRange(1,600)][int]$Cooldown=25,
    [switch]$IdleOnly
)
$ErrorActionPreference='Stop'
$games=@(Get-Process ffxiv_dx11 | Where-Object Path -eq "$Trial\Client\game\ffxiv_dx11.exe")
if ($games.Count -ne 1) {throw 'Expected one isolated game'}
$game=$games[0]
$xh="$PSScriptRoot/../artifacts/SurfaceTrial/Observer/xh.exe"
$baseline=$null
function Read-Usage([int]$Cycle, [string]$Stage) {
    if ($game.HasExited) {throw 'Game exited'}
    $w=& $xh --pid $game.Id status | ConvertFrom-Json
    if ($LASTEXITCODE -or $w.pid -ne $game.Id -or !$w.graphics.windowless -or $w.phase -ne 'world' -or
        $w.conditions.Count -ne 1 -or $w.conditions[0] -ne 'NormalConditions') {throw 'Expected idle windowless client'}
    if ($baseline -and ($w.territoryId -ne $baseline.territory -or ($IdleOnly -and $w.graphics.draw.forwardedDraws -ne $baseline.draws))) {
        throw 'Territory or idle-only state changed'
    }
    $game.Refresh()
    [pscustomobject]@{
        cycle=$Cycle; stage=$Stage; time=(Get-Date).ToString('HH:mm:ss')
        territory=$w.territoryId; idle3D=$w.graphics.state -eq 'idle3d'
        workingMiB=[Math]::Round($game.WorkingSet64/1MB,1)
        privateMiB=[Math]::Round($game.PrivateMemorySize64/1MB,1)
        handles=$game.HandleCount; threads=$game.Threads.Count; draws=$w.graphics.draw.forwardedDraws
    }
}
$baseline=Read-Usage 0 start
$baseline
foreach ($i in 1..$Cycles) {
    if ($IdleOnly) {Start-Sleep -Seconds 10}
    else {& "$PSScriptRoot/../tools/Test-LiveDisplay.ps1" -Trial $Trial}
    $closed=Read-Usage $i $(if($IdleOnly){'control'}else{'closed'})
    $closed
    Start-Sleep -Seconds 4
    $idle=Read-Usage $i idle
    if ($idle.draws -ne $closed.draws) {throw 'Unexpected draw after preview close'}
    $idle
}
Start-Sleep -Seconds $Cooldown
Read-Usage $Cycles cooldown
