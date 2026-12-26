#requires -Version 7
# Test the CLI against the standalone probe. Never target the game itself.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Probe)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = (Resolve-Path -LiteralPath $Probe).Path
$dir = Split-Path $exe
$expected = "$root/tests/Graphics/bin/Release/net10.0-windows"
if ((Split-Path $dir) -ne "$root\artifacts" -or (Split-Path $dir -Leaf) -notmatch '^Probe-[0-9a-f]{32}$' -or
    (Split-Path $exe -Leaf) -ne 'XIVHeadless.RenderTest.exe') {throw 'Expected an isolated probe folder'}
foreach ($item in 'XIVHeadless.RenderTest.exe','XIVHeadless.RenderTest.dll') {
    if ((Get-FileHash "$dir/$item").Hash -ne (Get-FileHash "$expected/$item").Hash) {throw "Unexpected $item"}
}
$xh=(Resolve-Path "$root/src/Observer/bin/Release/net10.0-windows/xh.exe").Path
$old=$env:XIVHEADLESS_DRIVER
try {
    foreach ($mode in 'switch','warp') {
        $env:XIVHEADLESS_DRIVER=$mode
        $p=Start-Process -FilePath $exe -WorkingDirectory $dir -PassThru -WindowStyle Hidden -ArgumentList '--exercise' -RedirectStandardOutput "$dir/$mode-stdout.txt" -RedirectStandardError "$dir/$mode-stderr.txt"
        try {
            $ready = "$dir/ready-$($p.Id).txt"
            $clock=[Diagnostics.Stopwatch]::StartNew()
            while (!(Test-Path -LiteralPath $ready)) {
                if ($p.HasExited -or $clock.Elapsed.TotalSeconds -gt 30) {throw "Probe unavailable. Check $dir/$mode-stderr.txt"}
                Start-Sleep -Milliseconds 200
            }
            $s=& $xh --pid $p.Id status | ConvertFrom-Json
            if ($LASTEXITCODE -or $s.territory -ne 'D3D11 fixture' -or $s.pid -ne $p.Id) {throw 'Wrong fixture'}
            Write-Host "Standalone D3D11 fixture ($mode), not a game measurement"
            & $xh --pid $p.Id check-blank
            if ($LASTEXITCODE) {throw 'CLI draw and restore test failed'}
            & $xh --pid $p.Id hold 10
            if ($LASTEXITCODE) {throw 'Hold failed'}
            Start-Sleep -Milliseconds 600
            $after=& $xh --pid $p.Id status | ConvertFrom-Json
            if ($after.graphics.ownsFlag -or $after.graphics.draw.active -or $after.graphics.disabled3D) {throw 'Hold remained active'}
            if ($mode -eq 'switch') {
                & $xh --pid $p.Id check 17353
                if ($LASTEXITCODE) {throw 'Observer test failed'}
            }
            $rows=@(& "$root/benchmarks/Measure-Switch.ps1" -GamePid $p.Id -Samples 3 -KeepWindow)
            if ($rows.Count -ne 7) {throw 'Bad section count'}
            $rows | Select-Object mode,presents,forwardedDraws,skippedDraws,skippedClears,missing | Format-Table
            $rows | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$dir/$mode-fixture.json"
        } finally {
            if (!$p.HasExited) {
                Set-Content -LiteralPath "$dir/stop-$($p.Id).txt" -Value stop
                if (!$p.WaitForExit(10000)) {throw 'The test fixture did not stop promptly'}
            }
        }
        if ($p.ExitCode) {throw "Probe failed. Check $dir/$mode-stderr.txt"}
    }
} finally { $env:XIVHEADLESS_DRIVER=$old }
