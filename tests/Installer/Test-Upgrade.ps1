#requires -Version 7
# Exercise a failed installer upgrade and a retry with two local build
# outputs. Only the copies under the generated fixture root are modified.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PreviousPayload,
    [Parameter(Mandatory)][string]$Payload
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
$generate = "$repo/artifacts/check/bin/Tests/release/Tests.exe"
$launcher = "$repo/artifacts/SurfaceLauncher"
$renderer = 'App/artifacts/SurfaceTrial/Renderer/ReShade64.dll'
$plugin = 'App/artifacts/SurfaceTrial/Plugin/XIVHeadless.dll'
$oldHash = (Get-FileHash -LiteralPath "$PreviousPayload/$renderer").Hash
$newHash = (Get-FileHash -LiteralPath "$Payload/$renderer").Hash
if ($oldHash -eq $newHash) { throw 'Choose two local payloads with different renderers.' }
if (!(& "$repo/tools/Test-LauncherSupport.ps1" -Directory $launcher).CanRequestNoWait) { throw 'Build the upstream launcher first.' }

$base = Join-Path "$repo/artifacts" ("upgrade-test-" + [guid]::NewGuid().ToString('N'))
$stage = Join-Path $base 'Setup'
$trial = Join-Path $base 'Windowless'
$local = Join-Path $base 'Local/XIVLauncher'
$source = Join-Path $base 'Synthetic game'
$display = Join-Path $base 'App/tools/Display.ps1'
$null = New-Item -ItemType Directory -Path $local
Copy-Item -LiteralPath $launcher -Destination "$local/current" -Recurse
Copy-Item -LiteralPath "$PreviousPayload/App" -Destination "$base/App" -Recurse
Copy-Item -LiteralPath $Payload -Destination $stage -Recurse
& $generate --compact-fixture $source
if ($LASTEXITCODE) {throw 'Build the fixture with build/Check.ps1 first.'}

$priorLocal = $env:LOCALAPPDATA
try {
    $env:LOCALAPPDATA = Join-Path $base 'Local'
    & "$base/App/tools/New-Trial.ps1" -GameRoot $source -Trial $trial -Windowless -McpDll ''
    @{Trial=$trial; UseInstalledLauncher=$true} | ConvertTo-Json | Set-Content -LiteralPath "$base/App/installation.json"
    & $display -ValidateOnly -Display fixed
    $files = @("$base/$renderer","$base/$plugin","$base/App/installation.json",
        "$trial/trial.json","$trial/Client/game/dxgi.dll","$trial/Client/game/ReShade.ini","$trial/Profile/dalamudConfig.json")
    $before = (Get-FileHash -LiteralPath $files).Hash -join ','
    # Force a failure in Display -ValidateOnly after the renderer was replaced.
    Move-Item -LiteralPath "$stage/$plugin" -Destination "$stage/held.dll"
    try {
        & "$stage/Install.ps1" -TestOnly
        throw 'Accepted an incomplete update.'
    } catch {
        if ($_.Exception.Message -notmatch 'XIVHeadless\.dll') {throw}
    }
    if (((Get-FileHash -LiteralPath $files).Hash -join ',') -cne $before) {throw 'Rollback mismatch.'}
    & $display -ValidateOnly -Display switchable

    Move-Item -LiteralPath "$stage/held.dll" -Destination "$stage/$plugin"
    & "$stage/Install.ps1" -TestOnly
    if ((Get-FileHash -LiteralPath "$trial/Client/game/dxgi.dll").Hash -ne $newHash -or
        (Get-Content -LiteralPath "$trial/trial.json" -Raw | ConvertFrom-Json).Renderer -ne $newHash) {
        throw 'The new renderer and trial metadata do not match.'
    }
    & $display -ValidateOnly -Display fixed
    & $display -ValidateOnly -Display switchable
    # Display normally requests automatic renderer updates. A validation pass
    # must report a different package without running setup or changing files.
    $installed = (Get-FileHash -LiteralPath $files).Hash -join ','
    try {
        Copy-Item -LiteralPath "$PreviousPayload/$renderer" -Destination "$base/$renderer" -Force
        try { & $display -ValidateOnly; throw 'Accepted a stale renderer.' }
        catch { if ($_.Exception.Message -notlike 'Update the isolated windowless renderer*') {throw} }
    } finally {
        Copy-Item -LiteralPath "$Payload/$renderer" -Destination "$base/$renderer" -Force
    }
    if (((Get-FileHash -LiteralPath $files).Hash -join ',') -cne $installed) {throw 'Preflight modified the trial.'}
    Write-Host "Installer rollback and retry checks passed. Test files in $base"
} finally {
    $env:LOCALAPPDATA = $priorLocal
}
