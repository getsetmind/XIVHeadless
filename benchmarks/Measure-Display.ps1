#requires -Version 7
# Keep Observe.cmd running with only one game. Results omit player names and coordinates.
[CmdletBinding()]
param([ValidateRange(8,120)][int]$Seconds=16,
      [string]$Trial="$env:LOCALAPPDATA\XIVHeadless\Windowless",
      [ValidateRange(1024,65535)][int]$Port=17351)
$ErrorActionPreference='Stop'
if (!('XIVHeadless.PreviewClock' -as [type])) { Add-Type -Path "$PSScriptRoot/../src/Shared/PreviewClock.cs" }
$games=@(Get-Process ffxiv_dx11 | Where-Object Path -eq "$Trial\Client\game\ffxiv_dx11.exe")
if ($games.Count -ne 1) {throw 'Expected one isolated client'}
$game=$games[0]
$first=$null
function Read-IdleScene {
    $s=Invoke-RestMethod "http://127.0.0.1:$Port/api/world" -NoProxy -TimeoutSec 2
    if ($game.HasExited -or $s.pid -ne $game.Id -or $s.phase -ne 'world' -or !$s.player -or
        !$s.graphics.windowless -or $s.graphics.draw.active -or ($s.graphics.disabled3D -and $s.graphics.state -ne 'idle3d') -or
        $s.conditions.Count -ne 1 -or $s.conditions[0] -ne 'NormalConditions' -or $s.dialogs.Count -or
        $s.missing.Count -or ([DateTimeOffset]::UtcNow-[DateTimeOffset]$s.time).TotalSeconds -gt 2) {
        throw 'Expected an idle, live windowless game'
    }
    if ($first) {
        if ($s.territoryId -ne $first.territoryId -or $s.graphics.surface.generation -ne $first.graphics.surface.generation -or
            $s.player.rotation -ne $first.player.rotation) {throw 'Scene changed'}
        foreach ($axis in 'x','y','z') {
            if ([Math]::Abs($s.player.position.$axis-$first.player.position.$axis) -gt 0.05) {throw 'Player moved'}
        }
    }
    return $s
}
function Measure-Scene([bool]$show) {
    $gpu=$null
    try {
        $time=[Diagnostics.Stopwatch]::StartNew()
        $a=$null
        $ws=@()
        $private=@()
        $near=@()
        do {
            if ($show) { $view.Write(0,[XIVHeadless.PreviewClock]::Deadline()) }
            $b=Read-IdleScene
            if (!$a -and $time.Elapsed.TotalSeconds -ge 4) {
                $gpu=Start-ThreadJob -ArgumentList $game.Id,($Seconds-2) -ScriptBlock {
                    param($idNumber,$n)
                    Get-Counter "\GPU Engine(pid_$($idNumber)_*engtype_3D)\Utilization Percentage" -SampleInterval 1 -MaxSamples $n -ErrorAction Stop |
                    ForEach-Object {
                        $samples=@($_.CounterSamples | Where-Object InstanceName -like "pid_$($idNumber)_*")
                        if (!$samples.Count -or ($samples | Where-Object Status -notin 0,1)) {throw 'Missing GPU data'}
                        ($samples | Measure-Object CookedValue -Sum).Sum
                    }
                }
                $a=$b
                $seq=$view.ReadInt32(8)
                $game.Refresh()
                $cpu=$game.TotalProcessorTime.TotalSeconds
                $watch=[Diagnostics.Stopwatch]::StartNew()
            }
            if ($a) {
                if ($b.graphics.disabled3D -ne $a.graphics.disabled3D -or ($show -and $b.graphics.disabled3D)) {
                    throw '3D state changed within a measurement'
                }
                $game.Refresh()
                $ws+=$game.WorkingSet64
                $private+=$game.PrivateMemorySize64
                $near+=$b.nearby.Count
                if ($watch.Elapsed.TotalSeconds -ge $Seconds) {break}
            }
            Start-Sleep -Milliseconds 300
        } while ($true)
        $elapsed=$watch.Elapsed.TotalSeconds
        $cores=($game.TotalProcessorTime.TotalSeconds-$cpu)/$elapsed
        $published=[math]::Floor(($view.ReadInt32(8)-$seq)/2)
        $frames=$b.graphics.draw.presents-$a.graphics.draw.presents
        $draws=$b.graphics.draw.forwardedDraws-$a.graphics.draw.forwardedDraws
        $skips=$b.graphics.draw.skippedDraws-$a.graphics.draw.skippedDraws
        $duration=([DateTimeOffset]$b.time-[DateTimeOffset]$a.time).TotalSeconds
        if ($frames -lt 1 -or $duration -le 0 -or $skips -le 0 -or
            ($show -and ($draws -le 0 -or $published -lt 4 -or [Math]::Abs($frames-5*$published) -gt 10)) -or
            (!$show -and ($published -ne 0 -or $draws -ne 0))) {throw 'Unexpected frame cadence'}
        $values=@(Receive-Job $gpu -Wait)
        if ($values.Count -ne ($Seconds-2)) {throw 'Incomplete GPU sample'}
        [pscustomobject]@{
            mode=if($show){'preview'}else{'headless'}
            idle3D=$a.graphics.state -eq 'idle3d'
            territory=$a.territoryId
            resolution="$($a.graphics.surface.width)x$($a.graphics.surface.height)"
            seconds=[Math]::Round($elapsed,3)
            cpuCores=[Math]::Round($cores,3)
            cpuPercent=[Math]::Round($cores*100/[Environment]::ProcessorCount,2)
            gpu3DSum=[Math]::Round(($values|Measure-Object -Average).Average,3)
            workingMiB=[Math]::Round(($ws|Measure-Object -Average).Average/1MB,1)
            privateMiB=[Math]::Round(($private|Measure-Object -Average).Average/1MB,1)
            presentHz=[Math]::Round($frames/$duration,2)
            publishedHz=[Math]::Round($published/$elapsed,2)
            frames=$frames; published=$published; forwarded=$draws; skipped=$skips
            nearby=[Math]::Round(($near|Measure-Object -Average).Average,1)
        }
    } finally {
        $view.Write(0,0L)
        if ($gpu) {Remove-Job $gpu -Force}
    }
}
$first=Read-IdleScene
$created=$false
$lock=[Threading.Mutex]::new($true,"Local\XIVHeadless-Viewer-$($game.Id)",[ref]$created)
if (!$created) {$lock.Dispose();throw 'Close the viewer first'}
$map=$view=$null
try {
    $map=[IO.MemoryMappedFiles.MemoryMappedFile]::OpenExisting("Local\XIVHeadless-Preview-$($game.Id)")
    $view=$map.CreateViewAccessor(0,64)
    if ([XIVHeadless.PreviewClock]::Active($view.ReadInt64(0))) {throw 'Preview already active'}
    foreach ($show in $false,$true,$true,$false) {Measure-Scene $show}
} finally {
    if ($view) {$view.Dispose()}
    if ($map) {$map.Dispose()}
    $lock.ReleaseMutex()
    $lock.Dispose()
}
