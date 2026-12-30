#requires -Version 7
# Only synthetic game data. The local launcher is inspected as PE metadata.
param(
    [Parameter(Mandatory)][string]$Payload,
    [string]$DownloadTools
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
$fixture = "$repo/artifacts/check/bin/Tests/release/Tests.exe"
$root = Join-Path $repo ('artifacts/data-test-' + [guid]::NewGuid().ToString('N'))
$stage = Join-Path $root 'Setup'
$app = Join-Path $root 'App'
$trial = Join-Path $root 'Windowless'
$pending = Join-Path $root 'compact-install.json'
$source = Join-Path $root '通常版 test'
$local = Join-Path $root 'Local/XIVLauncher/current'
$prior = $env:LOCALAPPDATA

function Invoke-TestSetup([string]$Mode='Auto') {
    & "$stage/Install.ps1" -TestOnly -GameRoot $source -DataMode $Mode
}

function Assert-Installed([string]$Expected) {
    $config = Get-Content -LiteralPath "$app/installation.json" -Raw | ConvertFrom-Json
    $meta = Get-Content -LiteralPath "$trial/trial.json" -Raw | ConvertFrom-Json
    $compact = $Expected -eq 'Compact'
    if ($config.DataMode -cne $Expected -or [bool]$meta.Compact -ne $compact -or
        $config.Trial -ne $trial -or !$config.UseInstalledLauncher -or
        (Test-Path -LiteralPath $pending) -or (Test-Path -LiteralPath "$trial/compact-progress.json")) {
        throw "Wrong installation metadata: $Expected"
    }
    & "$app/tools/Display.ps1" -ValidateOnly -Display fixed
    $preview = Test-Path -LiteralPath "$root/TestMenu/XIVHeadless Preview.lnk"
    if ($compact -eq $preview) {throw "Wrong shortcuts: $Expected"}
    if ($compact) {
        try { & "$app/tools/Display.ps1" -Mode preview -ValidateOnly; throw 'Compact preview was allowed.' }
        catch { if ($_.Exception.Message -notlike 'Compact trials require*') {throw} }
    } else {
        & "$app/tools/Display.ps1" -Display switchable -ValidateOnly
        & "$app/tools/Display.ps1" -Mode preview -ValidateOnly
    }
}

# Move only the unpacked application back to its starting point. Each
# profile stays in its own directory and the input payload is read-only.
function Reset-TestStage {
    [IO.Directory]::Move($app, "$stage/App")
}

try {
    $null = [IO.Directory]::CreateDirectory($local)
    foreach ($file in 'XIVLauncher.exe','XIVLauncher.dll','XIVLauncher.Common.Windows.dll') {
        Copy-Item -LiteralPath "$repo/artifacts/SurfaceLauncher/$file" -Destination $local
    }
    $env:LOCALAPPDATA = "$root/Local"
    Copy-Item -LiteralPath (Resolve-Path -LiteralPath $Payload).Path -Destination $stage -Recurse
    & $fixture --compact-fixture $source
    if ($LASTEXITCODE) {throw 'Build the fixture with build/Check.ps1.'}
    $pack = 'sqpack/ffxiv/010000.win32.dat0'
    $original = (Get-FileHash -LiteralPath "$source/game/$pack").Hash
    Invoke-TestSetup
    Assert-Installed Shared
    Reset-TestStage
    Invoke-TestSetup Compact
    Assert-Installed Shared
    Reset-TestStage
    [IO.Directory]::Move($trial, "$root/Shared")
    Write-Host 'Automatic sharing and shared upgrade passed.'

    $lock = [IO.File]::Open("$source/game/movie/opaque",'Open','Read','None')
    try {
        try { Invoke-TestSetup Compact; throw 'Locked input unexpectedly passed.' }
        catch { if ($_.Exception.Message -notlike 'Compact copy incomplete*') {throw} }
    } finally { $lock.Dispose() }
    if (!(Test-Path -LiteralPath $pending) -or (Test-Path -LiteralPath "$trial/trial.json") -or
        !(Test-Path -LiteralPath "$trial/compact-progress.json") -or (Test-Path -LiteralPath $app)) {
        throw 'Missing resumable setup state.'
    }
    $stamp = (Get-Item -LiteralPath "$trial/Client/game/$pack").LastWriteTimeUtc.Ticks
    Invoke-TestSetup Shared
    Assert-Installed Compact
    $expected = (Get-FileHash -LiteralPath "$trial/Client/game/$pack").Hash
    if ($stamp -ne (Get-Item -LiteralPath "$trial/Client/game/$pack").LastWriteTimeUtc.Ticks -or
        (Get-FileHash -LiteralPath "$source/game/$pack").Hash -ne $original -or $original -eq $expected) {
        throw 'Resume repeated a completed copy or changed its input.'
    }
    Reset-TestStage
    [IO.Directory]::Move($source, "$root/Offline")
    Invoke-TestSetup Shared
    Assert-Installed Compact
    Write-Host 'Packaged compact copy, interruption, resume and offline upgrade passed.'
    if (!$DownloadTools) {return}

    Reset-TestStage
    [IO.Directory]::Move($trial, "$root/Compact")
    $work = Join-Path $root ('XIVHeadless-Patches-' + [guid]::NewGuid().ToString('N'))
    py -3 -B "$PSScriptRoot/patch_fixture.py" "$root/Offline" $work
    if ($LASTEXITCODE) {throw 'Cannot create synthetic patches.'}
    $tools = (Resolve-Path -LiteralPath $DownloadTools).Path
    dotnet build "$PSScriptRoot/Queue" -c Release "-p:LauncherDir=$tools" --artifacts-path "$root/queue" --source https://api.nuget.org/v3/index.json --nologo -v:q
    if ($LASTEXITCODE) {throw 'Queue probe failed to build.'}
    & "$root/queue/bin/Queue/release/Queue.exe" $work
    if ($LASTEXITCODE) {throw 'Offline download queue failed.'}
    $null = [IO.Directory]::CreateDirectory("$stage/Download")
    Copy-Item -LiteralPath "$tools/Reader" -Destination "$stage/Download/Reader" -Recurse
    . "$stage/App/build/InstallData.ps1"
    Save-CompactPlan $pending @{Source="$work\Client"; Download=$true}
    $patch = Get-ChildItem -LiteralPath "$work/Patches/game" -Filter '*.patch' -File -Recurse | Select-Object -First 1
    $bytes = [IO.File]::ReadAllBytes($patch.FullName)
    try {
        [IO.File]::AppendAllText($patch.FullName, 'damaged')
        try { Invoke-TestSetup; throw 'Accepted changed patch.' }
        catch { if ($_.Exception.Message -notlike 'Unable to prepare game patches*') {throw} }
        if ((Test-Path -LiteralPath $trial) -or !(Test-Path -LiteralPath $pending)) {throw 'Failed patches were published.'}
    } finally { [IO.File]::WriteAllBytes($patch.FullName,$bytes) }
    Invoke-TestSetup
    Assert-Installed Compact
    if ((Get-FileHash -LiteralPath "$trial/Client/game/$pack").Hash -ne $expected -or
        [IO.File]::ReadAllText("$trial/Client/game/ffxivgame.ver") -ne '2026.12.02.0000.0000' -or
        [IO.File]::ReadAllText("$trial/Client/game/movie/opaque") -ne 'test video' -or
        [IO.File]::ReadAllText("$trial/Client/game/sqpack/ex1/ex1.ver") -ne '2026.12.03.0000.0000' -or
        [IO.File]::ReadAllText("$trial/Client/boot/bootstrap.dat") -ne 'test boot' -or (Test-Path -LiteralPath $work)) {
        throw 'Patch input mismatch or temporary data not removed.'
    }
    Write-Host 'Fresh compact setup, corrupted patch refusal, byte comparison and cache cleanup passed.'
} finally {
    $env:LOCALAPPDATA = $prior
    Write-Host "Fixtures in $root"
}
