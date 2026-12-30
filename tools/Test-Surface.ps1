#requires -Version 7
[CmdletBinding()]
param([switch]$Exercise, [switch]$Texture, [switch]$Direct)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$renderer = Join-Path $root 'artifacts/SurfaceTrial/Renderer'
$useBuiltDll = $Texture -or $Direct
$setup = if (!$useBuiltDll) { (Resolve-Path "$renderer/ReShade Setup.exe").Path }
$source = (Resolve-Path "$root/native/out/probe.exe").Path
$dir = Join-Path $root ("artifacts/Surface-" + [guid]::NewGuid().ToString('N'))
$null = New-Item -Type Directory $dir
$exe = Join-Path $dir 'XIVHeadless.RenderTest.exe'
Copy-Item -LiteralPath $source -Destination $exe
$driver = $env:XIVHEADLESS_DRIVER
$display = $env:XIVHEADLESS_DISPLAY
$opt = $env:XIVHEADLESS_SURFACE
Push-Location $dir
try {
    Write-Host "Test folder $dir"
    if ($useBuiltDll) {
        Copy-Item -LiteralPath "$root/artifacts/SurfaceBuild/ReShade/bin/x64/Release/ReShade64.dll" -Destination dxgi.dll
    } else {
        $p = Start-Process -FilePath $setup -ArgumentList @('--headless','--api','dxgi',('"' + $exe + '"')) -PassThru -Wait -WindowStyle Hidden -RedirectStandardOutput setup-out.txt -RedirectStandardError setup-err.txt
        if ($p.ExitCode -or (Get-FileHash dxgi.dll).Hash -ne (Get-FileHash "$renderer/ReShade64.dll").Hash) {throw 'Probe setup failed'}
    }
    $backend = if ($Texture) {'texture'} else {'software'}
    $surface = if ($Texture) {'texture'} else {'composition'}
    $env:XIVHEADLESS_DRIVER = if ($Texture) {'texture'} else {'warp'}
    $env:XIVHEADLESS_SURFACE = $surface
    foreach ($policy in 'fixed','switchable') {
        $env:XIVHEADLESS_DISPLAY = $policy
        & $exe $backend surface
        if ($LASTEXITCODE) {throw "$policy failed. See $dir"}
    }
    $env:XIVHEADLESS_DISPLAY = $null
    & $exe $backend surface
    if ($LASTEXITCODE) {throw "Windowless surface failed. See $dir"}
    Copy-Item ReShade.log surface.log
    if ($Texture) {
        # Exercise the same two-process image path used by the Mac preflight.
        # The probe command reads one frame without opening a viewer window.
        $session = (Resolve-Path "$root/native/out/XIVHeadless.Session.exe").Path
        $env:XIVHEADLESS_DISPLAY = 'switchable'
        $watch = Start-Process -FilePath $exe -ArgumentList 'texture','watch' -WorkingDirectory $dir -PassThru -WindowStyle Hidden -RedirectStandardOutput "$dir/watch.log" -RedirectStandardError "$dir/watch.err"
        $timer = [Diagnostics.Stopwatch]::StartNew()
        try {
            while (!(Select-String -LiteralPath "$dir/watch.log" -SimpleMatch "Waiting for session probe PID=$($watch.Id)" -Quiet)) {
                if ($watch.HasExited -or $timer.Elapsed.TotalSeconds -gt 20) {throw "Preview test not ready. See $dir/watch.err"}
                Start-Sleep -Milliseconds 100
            }
            & $session verify $watch.Id *> "$dir/rejection.log"
            if ($LASTEXITCODE -ne 1) {throw 'A test app must not pass game verification'}
            & $session probe $watch.Id
            if ($LASTEXITCODE) {throw "Preview transfer failed. See $dir/watch.log"}
        } finally {
            $env:XIVHEADLESS_DISPLAY = $null
            if (!$watch.WaitForExit(20000)) {throw 'Timed out waiting for session test'}
        }
        if ($watch.ExitCode -or !(Select-String -LiteralPath "$dir/watch.log" -SimpleMatch 'Session probe released preview' -Quiet)) {
            throw "Failed to release preview. See $dir/watch.err"
        }
    } else {
        $env:XIVHEADLESS_SURFACE = $null
        & $exe software game
        if ($LASTEXITCODE) {throw 'Ordinary WARP regression'}
    }
    Write-Host "Native $surface surface passed"
    dotnet build "$root/tests/Graphics" -c Release --nologo
    if ($LASTEXITCODE) {throw 'Graphics build failed'}
    Copy-Item "$root/tests/Graphics/bin/Release/net10.0-windows/*" -Destination $dir -Force
    $env:XIVHEADLESS_SURFACE = $surface
    & $exe
    if ($LASTEXITCODE) {throw "Managed surface failed. See $dir"}
    $env:XIVHEADLESS_DISPLAY = 'switchable'
    & $exe
    if ($LASTEXITCODE) {throw "Managed preview failed. See $dir"}
    $env:XIVHEADLESS_DISPLAY = $null
    if ($Exercise) {
        dotnet build "$root/src/Observer" -c Release -o "$dir/observer" --nologo
        if ($LASTEXITCODE) {throw 'Observer build failed'}
        $xh = (Resolve-Path "$dir/observer/xh.exe").Path
        $p=Start-Process -FilePath $exe -WorkingDirectory $dir -PassThru -WindowStyle Hidden -ArgumentList '--exercise' -RedirectStandardOutput stdout.txt -RedirectStandardError stderr.txt
        try {
            $timer=[Diagnostics.Stopwatch]::StartNew()
            while (!(Test-Path -LiteralPath "$dir/ready-$($p.Id).txt")) {
                if ($p.HasExited -or $timer.Elapsed.TotalSeconds -gt 25) { throw "No fixture. See $dir/stderr.txt" }
                Start-Sleep -Milliseconds 200
            }
            $s=& $xh --pid $p.Id status | ConvertFrom-Json
            if ($LASTEXITCODE -or $s.territory -ne 'D3D11 fixture' -or $s.pid -ne $p.Id -or !$s.graphics.windowless) {
                Write-Host ($s.graphics | ConvertTo-Json -Depth 5 -Compress)
                throw 'Wrong surface fixture'
            }
            Write-Host "Standalone $surface fixture, no game"
            if ($Texture) {
                $scenario = "$dir/world-test-$($p.Id).txt"
                foreach ($phase in 'title','loading','missing','stale','travel') {
                    Set-Content -LiteralPath $scenario -Value $phase
                    & $session probe-world $p.Id *> "$dir/world-$phase.log"
                    if ($LASTEXITCODE -ne 1) {throw "Unexpected world result for $phase"}
                    $reason = switch ($phase) {
                        'title' {'Title or login screen'}
                        {$_ -in 'missing','loading'} {'World not ready'}
                        default {'World changed or framework stopped'}
                    }
                    if (!(Select-String -LiteralPath "$dir/world-$phase.log" -SimpleMatch $reason -Quiet)) {
                        throw "Wrong rejection for $phase. See $dir/world-$phase.log"
                    }
                }
                Set-Content -LiteralPath $scenario -Value world
                & $session probe-world $p.Id
                if ($LASTEXITCODE) {throw 'World status verification failed'}
                & $session world $p.Id *> "$dir/reject-fixture.log"
                if ($LASTEXITCODE -ne 1) {throw 'A test process must never pass a real world check'}
                Write-Host 'World fixture and phase rejection checks passed'
            }
            & $xh --pid $p.Id verify-surface
            if ($LASTEXITCODE) {throw 'Surface verification failed'}
            & $xh --pid $p.Id check-blank
            if ($LASTEXITCODE) {throw 'Draw check failed'}
            & $xh --pid $p.Id hold 10
            if ($LASTEXITCODE) {throw 'Timed hold failed'}
            & $xh --pid $p.Id check 17354
            if ($LASTEXITCODE) {throw 'Observer check failed'}
        } finally {
            if (!$p.HasExited) {
                Set-Content -LiteralPath "$dir/stop-$($p.Id).txt" -Value stop
                if (!$p.WaitForExit(10000)) {throw 'Fixture did not stop'}
            }
        }
        if ($p.ExitCode) {throw 'Fixture stopped with errors'}
    }
} finally {
    $env:XIVHEADLESS_DRIVER = $driver
    $env:XIVHEADLESS_SURFACE = $opt
    $env:XIVHEADLESS_DISPLAY = $display
    Pop-Location
}
