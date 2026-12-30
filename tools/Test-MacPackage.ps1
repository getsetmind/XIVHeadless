#requires -Version 7
# Run the binaries in the generated archive against a local, standalone
# graphics fixture. Does not start FFXIV, XIV on Mac or an interactive viewer.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$test = Join-Path $repo ("artifacts/MacTest-" + [guid]::NewGuid().ToString('N'))
$fixture = Join-Path $test 'fixture'
$bin = Join-Path $test 'XIVHeadless/bin'
$session = Join-Path $bin 'XIVHeadless.Session.exe'
$exe = Join-Path $fixture 'XIVHeadless.RenderTest.exe'
$null = New-Item -ItemType Directory $test
Write-Host "Test results in $test"
Expand-Archive -LiteralPath "$repo/artifacts/XIVHeadless-macOS.zip" -DestinationPath $test
dotnet build "$repo/tests/Graphics" -c Release -o $fixture --nologo -v:q
if ($LASTEXITCODE) {throw 'Cannot build the graphics fixture'}
Copy-Item -LiteralPath "$bin/probe/dxgi.dll" -Destination $fixture
if (!('XIVHeadless.PreviewClock' -as [type])) {Add-Type -Path "$repo/src/Shared/PreviewClock.cs"}

function Test-PreviewCounters([string]$Mode, [bool]$Viewing) {
    $scenario = if ($Viewing) {'viewing'} else {$Mode}
    $out = Join-Path $test $scenario
    $map = $header = $null
    $env:XIVHEADLESS_DISPLAY = $Mode
    $app = Start-Process -FilePath $exe -ArgumentList '--session' -WorkingDirectory $test -WindowStyle Hidden -PassThru -RedirectStandardOutput "$out.log" -RedirectStandardError "$out.err"
    try {
        $clock = [Diagnostics.Stopwatch]::StartNew()
        while (!(Test-Path -LiteralPath "$test/ready-$($app.Id).txt")) {
            if ($app.HasExited -or $clock.Elapsed.TotalSeconds -gt 20) {throw "Fixture failed. See $out.err"}
            Start-Sleep -Milliseconds 100
        }
        & $session probe-world $app.Id
        if ($LASTEXITCODE) {throw 'The test world was not verified'}
        if ($Viewing) {
            $map = [IO.MemoryMappedFiles.MemoryMappedFile]::OpenExisting("Local\XIVHeadless-Preview-$($app.Id)")
            $header = $map.CreateViewAccessor(0,64)
            $header.Write(0, [XIVHeadless.PreviewClock]::Deadline())
        }
        $meter = Start-Process -FilePath $session -ArgumentList 'probe-measure',$app.Id -WorkingDirectory $test -WindowStyle Hidden -PassThru -RedirectStandardOutput "$out.stats" -RedirectStandardError "$out.stats.err"
        $clock.Restart()
        while (!$meter.HasExited) {
            if ($app.HasExited -or $clock.Elapsed.TotalSeconds -gt 55) {throw 'No measurement'}
            if ($header) {$header.Write(0, [XIVHeadless.PreviewClock]::Deadline())}
            Start-Sleep -Milliseconds 400
        }
        $meter.WaitForExit()
        if ($meter.ExitCode) {throw "Measurement failed. See $out.stats.err"}
        $stats = Get-Content -LiteralPath "$out.stats" -Raw
        Write-Host $stats
        if ($stats -notmatch '([0-9]+) updates .*?, ([0-9]+) previews') {throw 'Missing frame counters'}
        $frames = [int]$Matches[1]
        $images = [int]$Matches[2]
        if ($stats -notmatch 'forwarded=([0-9]+) skipped=([0-9]+)') {throw 'Missing draw counters'}
        $sent = [int]$Matches[1]
        $skipped = [int]$Matches[2]
        # The fixture issues exactly two Draw calls per Present.
        if ($frames -lt 15 -or $sent + $skipped -ne 2 * $frames) {throw 'Inconsistent draw count'}
        if ($Viewing) {
            if ($images * 5 -ne $frames -or $sent -ne 2 * $images -or $header.ReadInt32(8) -le 0) {
                throw 'Invalid preview cadence'
            }
        } elseif ($images -or $sent) {throw 'Unexpected rendering while closed'}
    } finally {
        if ($header) {$header.Write(0,0L); $header.Dispose()}
        if ($map) {$map.Dispose()}
        if (!$app.HasExited) {
            Set-Content -LiteralPath "$test/stop-$($app.Id).txt" -Value 'stop'
            if (!$app.WaitForExit(12000)) {throw 'Fixture did not exit'}
        }
        if ($app.ExitCode) {throw "Fixture failed. See $out.err"}
    }
}

$driver = $env:XIVHEADLESS_DRIVER
$surface = $env:XIVHEADLESS_SURFACE
$display = $env:XIVHEADLESS_DISPLAY
try {
    $env:XIVHEADLESS_DRIVER = $env:XIVHEADLESS_SURFACE = 'texture'
    Test-PreviewCounters 'fixed' $false
    Test-PreviewCounters 'switchable' $false
    Test-PreviewCounters 'switchable' $true
    Write-Host 'All package measurements passed.'
} finally {
    $env:XIVHEADLESS_DISPLAY = $display
    $env:XIVHEADLESS_DRIVER = $driver
    $env:XIVHEADLESS_SURFACE = $surface
}
