#requires -Version 7
# A short A/B/A check for the current client. Not a measurement of the NULL renderer.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$xh = (Resolve-Path "$PSScriptRoot/../src/Observer/bin/Release/net10.0-windows/xh.exe").Path
function Read-Sample {
    $result = & $xh status | ConvertFrom-Json
    if ($LASTEXITCODE -or $result.phase -ne 'world' -or $result.conditions.Count -ne 1 -or $result.conditions[0] -ne 'NormalConditions') { throw 'Idle session required' }
    $result
}
$first = Read-Sample
if ($first.graphics.disabled3D -ne $false -or $first.graphics.nullRequested) { throw 'Normal rendering required' }
$key = "\GPU Engine(pid_$($first.pid)_*engtype_3D)\Utilization Percentage"
function Measure-Section([string]$Title,[bool]$Expected) {
    $a = Read-Sample
    if ($a.graphics.disabled3D -ne $Expected -or $a.pid -ne $first.pid) {throw 'Unexpected mode'}
    $cpu = (Get-Process -Id $a.pid).CPU
    $counters = Get-Counter -Counter $key -SampleInterval 1 -MaxSamples 4
    $b = Read-Sample
    $time = ($b.time - $a.time).TotalSeconds
    foreach ($s in $a,$b) {
        $d = $s.player.position
        if ($s.pid -ne $first.pid -or $s.territoryId -ne $first.territoryId -or $s.graphics.disabled3D -ne $Expected -or
            [Math]::Abs($first.player.position.x - $d.x) -gt .05 -or [Math]::Abs($first.player.position.z - $d.z) -gt .05) {throw 'Session changed'}
    }
    $samples = @($counters | ForEach-Object { ($_.CounterSamples | Measure-Object CookedValue -Sum).Sum })
    [pscustomobject]@{
        section=$Title; seconds=[Math]::Round($time,2)
        frameworkHz=[Math]::Round(($b.frame - $a.frame)/$time,1)
        processCores=[Math]::Round(((Get-Process -Id $b.pid).CPU - $cpu)/$time,3)
        GPU3DEngineSum=[Math]::Round(($samples|Measure-Object -Average).Average,2)
        engineSamples=($samples|ForEach-Object {[Math]::Round($_,2)}) -join ','
        nearby=$b.nearby.Count; missing=$b.missing.Count
    }
}
Measure-Section 'before' $false
try {
    $paused = & $xh pause 8 | ConvertFrom-Json
    if (!$paused.graphics.ownsFlag) {throw 'Pause refused'}
    Start-Sleep -Milliseconds 600
    Measure-Section 'pause' $true
} finally { & $xh off | Out-Null }
Start-Sleep -Milliseconds 650
Measure-Section 'after' $false
