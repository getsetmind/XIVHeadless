#requires -Version 7
# Integration check using the renderer setup CLI, a synthetic client and
# -ValidateOnly. No game, login or actual launcher process is needed.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
$generate = Join-Path $repo 'artifacts/check/bin/Tests/release/Tests.exe'
$create = Join-Path $repo 'tools/New-Trial.ps1'
$start = Join-Path $repo 'tools/Start-Trial.ps1'
$compact = Join-Path $repo 'src/Compact/bin/Release/net10.0-windows/XIVHeadless.Compact.exe'
foreach ($file in $generate,"$repo/artifacts/SurfaceTrial/Renderer/ReShade Setup.exe","$repo/artifacts/SurfaceLauncher/build-info.json") {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing prerequisite $file" }
}
$base = Join-Path "$repo/artifacts" ("compact-test-" + [guid]::NewGuid().ToString('N'))
$source = Join-Path $base '通常版 test'
$previous = Join-Path $base 'previous'
$next = Join-Path $base 'next'
& $generate --compact-fixture $source
if ($LASTEXITCODE) { throw 'Cannot create compact fixture. Rebuild with build/Check.ps1.' }
$common = @{GameRoot=$source; Windowless=$true; Compact=$true}
$verify = @{Mode='Warp'; Display='fixed'; ValidateOnly=$true}

& $create @common -Trial $previous -McpDll ''
& $start @verify -Trial $previous
$previousHash = (Get-FileHash -LiteralPath "$previous/trial.json").Hash
[IO.File]::WriteAllText("$source/game/ffxivgame.ver", 'updated')

# A locked last input forces a real I/O error after the first three files.
$inputFile = [IO.File]::Open("$source/game/movie/opaque",'Open','Read','None')
try {
    $interrupted = $false
    try { & $create @common -Trial $next -McpDll '' 2>&1 | Out-Null }
    catch {
        if ($_.Exception.Message -notlike 'Compact copy incomplete*') { throw }
        $interrupted = $true
    }
    if (!$interrupted -or (Test-Path -LiteralPath "$next/trial.json") -or
        !(Test-Path -LiteralPath "$next/compact-progress.json")) {throw 'Unexpected incomplete trial.'}
} finally { $inputFile.Dispose() }
& $start @verify -Trial $previous
$completed = "$next/Client/game/sqpack/ffxiv/010000.win32.dat0"
$time = (Get-Item -LiteralPath $completed).LastWriteTimeUtc.Ticks
$settings = (Get-FileHash -LiteralPath "$next/Profile/dalamudConfig.json").Hash
& $create @common -Trial $next -Resume
if ((Get-Item -LiteralPath $completed).LastWriteTimeUtc.Ticks -ne $time -or
    (Get-FileHash -LiteralPath "$next/Profile/dalamudConfig.json").Hash -cne $settings -or
    (Test-Path -LiteralPath "$next/compact-progress.json")) {throw 'Changed files or left partial state after resume.'}
& $start @verify -Trial $next

# A failed post-update inspection must leave the previous trial usable.
[IO.File]::AppendAllText("$next/Client/game/movie/opaque", 'changed')
try {
    & $start @verify -Trial $next
    throw 'Modified update passed preflight.'
} catch {
    if ($_.Exception.Message -notlike 'Compact data file missing or changed*') { throw }
}
& $start @verify -Trial $previous
if ((Get-FileHash -LiteralPath "$previous/trial.json").Hash -cne $previousHash) { throw 'Changed the previous trial.' }
$report = & $compact breakdown "$next/compact-assets.json" | ConvertFrom-Json
if ($LASTEXITCODE -or $report.Files -ne 4 -or $report.Version -cne 'updated' -or $report.Groups.Count -ne 2) {
    throw 'Saved report does not match the synthetic update.'
}
Write-Host "Interrupted copy, resume and fallback preflight passed. Test files in $base"
