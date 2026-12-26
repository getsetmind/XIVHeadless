#requires -Version 7
# Compare normal, 3D-only pause and the switchable device at one idle location.
[CmdletBinding()]
param(
    [ValidateRange(3,30)][int]$Samples=5,
    [ValidateRange(1,5)][int]$Rounds=1,
    [int]$GamePid=0,
    [switch]$KeepWindow
)
$ErrorActionPreference='Stop'
$xh = (Resolve-Path "$PSScriptRoot/../src/Observer/bin/Release/net10.0-windows/xh.exe").Path
function Get-LocalSnapshot([string[]]$Command) {
    $prefix = @()
    if ($GamePid -gt 0) {$prefix = @('--pid',"$GamePid")}
    $snapshot = & $xh @prefix @Command | ConvertFrom-Json
    if ($LASTEXITCODE -or !$snapshot) {throw "Command failed: $($Command[0])"}
    return $snapshot
}
function Assert-IdleLocation($s) {
    if ($s.phase -ne 'world' -or !$s.player -or $s.conditions.Count -ne 1 -or $s.conditions[0] -ne 'NormalConditions' -or
        $s.pid -ne $GamePid -or $s.territoryId -ne $first.territoryId -or $s.missing.Count -or
        !$s.graphics.draw -or $s.graphics.draw.backend -ne $first.graphics.draw.backend -or
        $s.graphics.activeAdapter -ne $first.graphics.activeAdapter) {throw 'Lost idle game, observer or original device'}
    foreach ($coord in 'x','y','z') {
        if ([Math]::Abs($s.player.position.$coord - $first.player.position.$coord) -gt .05) {throw 'Player moved'}
    }
}
function Assert-Mode($s,[string]$name) {
    Assert-IdleLocation $s
    if (($s.graphics.disabled3D -ne ($name -ne 'normal')) -or ($s.graphics.ownsFlag -ne ($name -ne 'normal')) -or
        ($s.graphics.draw.active -ne ($name -eq 'blank')) -or
        ($KeepWindow -and $s.graphics.hiddenByPlugin)) {throw "Expected $name on the same device"}
}
function Measure-Window([string]$name, [int]$round) {
    $start = Get-LocalSnapshot @('status')
    Assert-IdleLocation $start
    if ($start.graphics.ownsFlag -or $start.graphics.disabled3D -or $start.graphics.draw.active) {throw 'Previous lease still active'}
    $release=$false
    try {
        if ($name -ne 'normal') {
            $options = @($name, [string]($Samples+20))
            if ($KeepWindow -and $name -eq 'blank') {$options += '--visible'}
            $requested = Get-LocalSnapshot $options
            $release = [bool]$requested.graphics.ownsFlag
            if (!$release) {throw 'Lease declined'}
        }
        Start-Sleep -Milliseconds 1000
        $a = Get-LocalSnapshot @('status')
        # Start counting only after WARP has drained its queued scene frames.
        if ($name -eq 'blank' -and $a.graphics.draw.backend -eq 'warp') {
            $settle = [Diagnostics.Stopwatch]::StartNew()
            while ($a.graphics.ownsFlag -and ($a.graphics.state -eq 'pending' -or
                $a.graphics.draw.skippedDraws -le $start.graphics.draw.skippedDraws) -and $settle.Elapsed.TotalSeconds -lt 6) {
                Start-Sleep -Milliseconds 150
                $a = Get-LocalSnapshot @('status')
            }
            Start-Sleep -Milliseconds 400
            $a = Get-LocalSnapshot @('status')
        }
        Assert-Mode $a $name
        $cpu = (Get-Process -Id $GamePid).CPU
        $watch=[Diagnostics.Stopwatch]::StartNew()
        # Absence of a GPU counter is not proof of zero GPU usage.
        $raw = if ($first.graphics.draw.backend -eq 'hardware') {
            @(Get-Counter -Counter $key -SampleInterval 1 -MaxSamples $Samples)
        } else {
            Start-Sleep -Seconds $Samples
        }
        $watch.Stop()
        $deltaCpu = (Get-Process -Id $GamePid).CPU - $cpu
        $b = Get-LocalSnapshot @('status')
        Assert-Mode $b $name
        $elapsed = ($b.time - $a.time).TotalSeconds
        $frames = $b.frame - $a.frame
        $presents = $b.graphics.draw.presents - $a.graphics.draw.presents
        $draws = $b.graphics.draw.forwardedDraws - $a.graphics.draw.forwardedDraws
        $blocked = $b.graphics.draw.skippedDraws - $a.graphics.draw.skippedDraws
        if ($elapsed -le 0 -or $frames -le 0 -or $presents -le 0 -or $a.graphics.hiddenByPlugin -ne $b.graphics.hiddenByPlugin -or
            ($name -eq 'blank' -and ($draws -ne 0 -or $blocked -le 0)) -or
            ($name -ne 'blank' -and ($draws -le 0 -or $blocked -ne 0))) {throw "Inconsistent frame counters in $name"}
        $values = @()
        if ($first.graphics.draw.backend -eq 'hardware') {
            $values=@($raw | ForEach-Object {
                if (!$_.CounterSamples.Count -or ($_.CounterSamples | Where-Object Status -notin 0,1)) {throw 'Incomplete GPU sample'}
                ($_.CounterSamples | Measure-Object CookedValue -Sum).Sum
            })
            if ($values.Count -ne $Samples) {throw 'Missing GPU samples'}
        }
        [pscustomobject]@{
            round=$round; mode=$name; backend=$a.graphics.draw.backend; adapter=$a.graphics.activeAdapter
            hidden=$a.graphics.hiddenByPlugin; elapsed=[Math]::Round($elapsed,2); frames=$frames; presents=$presents
            frameworkHz=[Math]::Round($frames/$elapsed,2)
            processCores=[Math]::Round($deltaCpu/$watch.Elapsed.TotalSeconds,3)
            GPU3DEngineSum=if ($values.Count) {[Math]::Round(($values|Measure-Object -Average).Average,2)} else {$null}
            gpuSamples=@($values | ForEach-Object {[Math]::Round($_,2)})
            forwardedDraws=$draws; skippedDraws=$blocked
            skippedDispatches=$b.graphics.draw.skippedDispatches - $a.graphics.draw.skippedDispatches
            skippedClears=$b.graphics.draw.skippedClears - $a.graphics.draw.skippedClears
            nearby=$b.nearby.Count; missing=$b.missing.Count
        }
    } finally {
        if ($release) {
            $null = Get-LocalSnapshot @('off')
            Start-Sleep -Milliseconds 700
            Assert-Mode (Get-LocalSnapshot @('status')) 'normal'
        }
    }
}
$first = Get-LocalSnapshot @('status')
$GamePid = $first.pid
Assert-Mode $first 'normal'
$key = "\GPU Engine(pid_$($GamePid)_*engtype_3D)\Utilization Percentage"
$all = foreach ($i in 1..$Rounds) {
    foreach ($name in 'normal','pause','blank','normal','blank','pause','normal') {
        Measure-Window $name $i
    }
}
$all
