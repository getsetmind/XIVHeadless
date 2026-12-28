#requires -Version 7
[CmdletBinding()]
param([string]$Trial = "$env:LOCALAPPDATA\XIVHeadless\Windowless")
$ErrorActionPreference = 'Stop'
if (!('XIVHeadless.PreviewClock' -as [type])) { Add-Type -Path "$PSScriptRoot/../src/Shared/PreviewClock.cs" }
$games = @(Get-Process -Name ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq "$Trial\Client\game\ffxiv_dx11.exe")
if ($games.Count -ne 1) {throw 'Expected one running isolated game.'}
$game = $games[0]
$xh = "$PSScriptRoot/../artifacts/SurfaceTrial/Observer/xh.exe"
function Read-FrameStats {
    if ($game.HasExited) {throw 'Game exited'}
    $world = & $xh --pid $game.Id status | ConvertFrom-Json
    if ($LASTEXITCODE -or $world.pid -ne $game.Id -or !$world.graphics.windowless) {throw 'Windowless observer unavailable'}
    $world.graphics.draw
}
function Test-IdleFrames {
    $a = Read-FrameStats
    Start-Sleep -Milliseconds 1100
    $b = Read-FrameStats
    if ($b.presents -le $a.presents -or $b.forwardedDraws -ne $a.forwardedDraws -or $b.skippedDraws -le $a.skippedDraws) {
        throw 'Expected advancing frames with suppressed draws'
    }
    Write-Host "Headless: presents +$($b.presents-$a.presents), forwarded +0, skipped +$($b.skippedDraws-$a.skippedDraws)"
}
$created = $false
$lock = [Threading.Mutex]::new($true, "Local\XIVHeadless-Viewer-$($game.Id)", [ref]$created)
if (!$created) { $lock.Dispose(); throw 'Close the active viewer first.' }
$map = $null
try {
    $map = [IO.MemoryMappedFiles.MemoryMappedFile]::OpenExisting("Local\XIVHeadless-Preview-$($game.Id)")
    $view = $map.CreateViewAccessor(0,64)
    try {
        if ([XIVHeadless.PreviewClock]::Active($view.ReadInt64(0))) {throw 'Close the active viewer first.'}
        Test-IdleFrames
        $sequence = $view.ReadInt32(8)
        $a = Read-FrameStats
        $timer = [Diagnostics.Stopwatch]::StartNew()
        try {
            do {
                $view.Write(0, [XIVHeadless.PreviewClock]::Deadline())
                Start-Sleep -Milliseconds 150
                $current = $view.ReadInt32(8)
            } while (($current -lt $sequence+10 -or ($current -band 1)) -and $timer.Elapsed.TotalSeconds -lt 30)
            if ($current -lt $sequence+10 -or ($current -band 1)) {throw 'No fresh preview frames before timeout'}
            $w = $view.ReadInt32(12)
            $h = $view.ReadInt32(16)
            if ($w -lt 1 -or $w -gt 3840 -or $h -lt 1 -or $h -gt 2160) {throw 'Invalid preview dimensions'}
            $colors = [Collections.Generic.HashSet[int]]::new()
            $pixels = $map.CreateViewAccessor(64,4*$w*$h,[IO.MemoryMappedFiles.MemoryMappedFileAccess]::Read)
            try {
                for ($y=0; $y -lt $h; $y+=27) {
                    for ($x=0; $x -lt $w; $x+=31) {
                        $null = $colors.Add($pixels.ReadInt32(4*($y*$w+$x)) -band 0xffffff)
                    }
                }
            } finally { $pixels.Dispose() }
            Write-Host "Sampled RGB colors: $($colors.Count)"
            if ($colors.Count -lt 2) {throw 'Uniform preview; retry in a visible scene'}
            $b = Read-FrameStats
            $count = [math]::Floor(($view.ReadInt32(8)-$sequence)/2)
            $frames = $b.presents-$a.presents
            Write-Host "Preview: $($view.ReadInt32(12))x$($view.ReadInt32(16)), published $count, presents +$frames, forwarded +$($b.forwardedDraws-$a.forwardedDraws)"
            if ($count -lt 5 -or $b.forwardedDraws -le $a.forwardedDraws -or $frames -lt 5) {throw 'No preview progress'}
        } finally { $view.Write(0,0L) }
        Start-Sleep -Milliseconds 900
        Test-IdleFrames
    } finally { $view.Dispose() }
} finally { if ($map) { $map.Dispose() }; $lock.ReleaseMutex(); $lock.Dispose() }
