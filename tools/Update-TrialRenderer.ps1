#requires -Version 7
[CmdletBinding()]
param(
    [string]$Trial = "$env:LOCALAPPDATA\XIVHeadless\Trial",
    [scriptblock]$Validate
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Trial-Renderer.ps1"
$Trial = (Resolve-Path -LiteralPath $Trial).Path
$metadata = Join-Path $Trial trial.json
$initialHash = (Get-FileHash -LiteralPath $metadata).Hash
$meta = Get-Content -LiteralPath $metadata -Raw | ConvertFrom-Json
Assert-PrivateRenderer $Trial $meta.GameRoot
$exe = Join-Path $Trial 'Client\game\ffxiv_dx11.exe'
$installed = Join-Path $Trial 'Client\game\dxgi.dll'
if (Get-Process -Name ffxiv_dx11 -ErrorAction SilentlyContinue | Where-Object Path -eq $exe) {throw 'The trial is running'}
$renderer = Get-TrialRenderer $meta.Windowless
$nextHash = $renderer.Hash
if ((Get-FileHash -LiteralPath $installed).Hash -ne $meta.Renderer) {throw 'Test renderer has been modified'}
if ($nextHash -eq $meta.Renderer) {
    if ($Validate) { & $Validate }
    Write-Host 'Test renderer already current'
    return
}

# Run setup against a disposable copy. It can create configuration files
# alongside the executable, but existing preferences must remain untouched.
$setup = (Resolve-Path -LiteralPath $renderer.Setup).Path
$stage = Join-Path $Trial ('Renderer-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $stage
$priorDll = Join-Path $stage 'previous.dll'
$priorMeta = Join-Path $stage 'previous.json'
$committed = $false
try {
    Copy-Item -LiteralPath $exe,$installed -Destination $stage
    $candidate = Join-Path $stage 'ffxiv_dx11.exe'
    $p = Start-Process -FilePath $setup -ArgumentList @('--headless','--api','dxgi','--state','update',('"' + $candidate + '"')) -PassThru -Wait -WindowStyle Hidden -WorkingDirectory $stage -RedirectStandardOutput "$stage/update.log" -RedirectStandardError "$stage/update-errors.log"
    if ($p.ExitCode -ne 0) {throw "Renderer setup failed. See $stage/update.log"}
    if ((Get-FileHash -LiteralPath "$stage/dxgi.dll").Hash -ne $nextHash) {throw 'Renderer mismatch'}
    if ((Get-FileHash -LiteralPath $installed).Hash -ne $meta.Renderer -or
        (Get-FileHash -LiteralPath $metadata).Hash -ne $initialHash) {throw 'Trial changed during setup'}
    $meta.Renderer = $nextHash
    $meta | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$stage/trial.json" -Encoding utf8NoBOM
    try {
        [IO.File]::Replace("$stage/dxgi.dll", $installed, $priorDll)
        [IO.File]::Replace("$stage/trial.json", $metadata, $priorMeta)
        if ($Validate) { & $Validate }
        $committed = $true
    } catch {
        if ([IO.File]::Exists($priorDll)) { [IO.File]::Move($priorDll, $installed, $true) }
        if ([IO.File]::Exists($priorMeta)) { [IO.File]::Move($priorMeta, $metadata, $true) }
        throw
    }
} finally {
    # Do not discard backups if rollback itself failed. Leave setup logs
    # with the failed attempt so a retry cannot overwrite the evidence.
    $discard = @('ffxiv_dx11.exe','dxgi.dll','trial.json','ReShade.ini','ReShadePreset.ini','ReShade.log')
    if ($committed) { $discard += 'previous.dll','previous.json','update.log','update-errors.log' }
    try {
        foreach ($name in $discard) { [IO.File]::Delete((Join-Path $stage $name)) }
        if (!(Get-ChildItem -LiteralPath $stage -Force)) { [IO.Directory]::Delete($stage) }
    } catch { Write-Warning "Could not remove temporary renderer files in $stage." }
}
'Updated the isolated test renderer.'
