#requires -Version 7
[CmdletBinding()]
param([switch]$Exercise)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$setup = (Resolve-Path "$root/artifacts/ReShade/bin/AnyCPU/Release/ReShade Setup.exe").Path
$probe = (Resolve-Path "$root/native/out/probe.exe").Path
$dir = Join-Path $root ("artifacts/Probe-" + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory $dir
$exe = Join-Path $dir 'XIVHeadless.RenderTest.exe'
Copy-Item -LiteralPath $probe -Destination $exe
$old = $env:XIVHEADLESS_DRIVER
Push-Location $dir
try {
    foreach ($mode in 'offscreen','discard','flip') {
        foreach ($driver in 'warp','null') {
            & $probe $driver $mode
            if ($LASTEXITCODE) {throw "Driver probe failed: $driver $mode"}
        }
    }
    $p = Start-Process -FilePath $setup -ArgumentList @('--headless','--api','dxgi',('"' + $exe + '"')) -PassThru -Wait -WindowStyle Hidden -RedirectStandardOutput stdout.log -RedirectStandardError stderr.log
    Get-Content stdout.log,stderr.log
    if ($p.ExitCode) {throw 'ReShade test setup failed'}
    $env:XIVHEADLESS_DRIVER='null'
    foreach ($mode in 'offscreen','discard','flip','adapter','combined','game') {
        Write-Host "Setup test $mode"
        & $exe installed $mode
        if ($LASTEXITCODE) {throw "Renderer opt-in failed: $mode"}
    }
    foreach ($driver in 'switch','warp') {
        $env:XIVHEADLESS_DRIVER=$driver
        $arg = if ($driver -eq 'warp') {'software'} else {'switch'}
        & $exe $arg game
        if ($LASTEXITCODE) {throw "Switching test failed: $driver"}
    }
    $env:XIVHEADLESS_DRIVER=$null
    & $exe default discard
    if ($LASTEXITCODE) {throw 'Normal rendering failed without opt-in'}
    dotnet build "$root/tests/Graphics" -c Release --nologo
    if ($LASTEXITCODE) {throw 'Managed graphics test build failed'}
    Copy-Item "$root/tests/Graphics/bin/Release/net10.0-windows/*" -Destination $dir -Force
    foreach ($mode in $null,'null','switch','warp','invalid') {
        $env:XIVHEADLESS_DRIVER=$mode
        & $exe
        if ($LASTEXITCODE) {throw "Managed device or lease failed: $mode"}
    }
    if ($Exercise) {
        & "$root/tools/Test-ObserverRenderer.ps1" -Probe $exe
    }
    'All graphics checks passed.'
} finally {
    Pop-Location
    $env:XIVHEADLESS_DRIVER=$old
}
