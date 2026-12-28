#requires -Version 7
[CmdletBinding()]
param([switch]$Exercise)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$renderer = Join-Path $root 'artifacts/SurfaceTrial/Renderer'
$setup = (Resolve-Path "$renderer/ReShade Setup.exe").Path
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
    $p = Start-Process -FilePath $setup -ArgumentList @('--headless','--api','dxgi',('"' + $exe + '"')) -PassThru -Wait -WindowStyle Hidden -RedirectStandardOutput setup-out.txt -RedirectStandardError setup-err.txt
    if ($p.ExitCode -or (Get-FileHash dxgi.dll).Hash -ne (Get-FileHash "$renderer/ReShade64.dll").Hash) {throw 'Probe setup failed'}
    $env:XIVHEADLESS_DRIVER = 'warp'
    $env:XIVHEADLESS_SURFACE = 'composition'
    foreach ($policy in 'fixed','switchable') {
        $env:XIVHEADLESS_DISPLAY = $policy
        & $exe software surface
        if ($LASTEXITCODE) {throw "$policy failed. See $dir"}
    }
    $env:XIVHEADLESS_DISPLAY = $null
    & $exe software surface
    if ($LASTEXITCODE) {throw "Windowless surface failed. See $dir"}
    Copy-Item ReShade.log surface.log
    $env:XIVHEADLESS_SURFACE = $null
    & $exe software game
    if ($LASTEXITCODE) {throw 'Ordinary WARP regression'}
    Write-Host 'Windowless composition and ordinary WARP passed'
    dotnet build "$root/tests/Graphics" --no-restore -c Release --nologo
    if ($LASTEXITCODE) {throw 'Graphics build failed'}
    Copy-Item "$root/tests/Graphics/bin/Release/net10.0-windows/*" -Destination $dir -Force
    $env:XIVHEADLESS_SURFACE = 'composition'
    & $exe
    if ($LASTEXITCODE) {throw "Managed surface failed. See $dir"}
    $env:XIVHEADLESS_DISPLAY = 'switchable'
    & $exe
    if ($LASTEXITCODE) {throw "Managed preview failed. See $dir"}
    $env:XIVHEADLESS_DISPLAY = $null
    if ($Exercise) {
        $xh = (Resolve-Path "$root/artifacts/SurfaceTrial/Observer/xh.exe").Path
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
            Write-Host "Standalone WARP composition fixture, no game"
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
