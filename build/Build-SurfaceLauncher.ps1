#requires -Version 7
[CmdletBinding()]
param([switch]$WithDisplay, [switch]$Distribution)
if ($Distribution) { $WithDisplay = $true }
$ErrorActionPreference='Stop'
$root = Split-Path $PSScriptRoot
$source = Join-Path $root 'artifacts/FFXIVQuickLauncher-windowless'
$dest = Join-Path $root 'artifacts/SurfaceLauncher'
$pin = '7caafa6066a9312eb661682efbb0ebfec015d8af'
if (!(Test-Path -LiteralPath $source)) {
    git init -q $source
    if ($LASTEXITCODE) {throw 'Could not create build folder'}
    git -C $source fetch --depth 1 --no-tags https://github.com/goatcorp/FFXIVQuickLauncher.git $pin
    if ($LASTEXITCODE) {throw 'Source download failed'}
    git -C $source checkout -q --detach FETCH_HEAD
    if ($LASTEXITCODE) {throw 'Could not prepare checkout'}
}
if ((git -C $source rev-parse HEAD) -ne $pin -or (git -C $source status --porcelain)) {throw 'Unverified launcher checkout'}
if ($WithDisplay) {
    $dest = Join-Path $root 'artifacts/DisplayLauncher'
    if ($Distribution) { $dest = Join-Path $root 'artifacts/DistributionLauncher' }
    $patch = Join-Path $root 'launcher/LauncherDisplay.patch'
    $patchId = (Get-FileHash $patch).Hash.Substring(0,12)
    $copy = Join-Path $root "artifacts/DisplayLauncherSource-$patchId"
    if (!(Test-Path $copy)) {
        git clone -q --no-local $source $copy
        if ($LASTEXITCODE) {throw 'Launcher copy failed'}
    }
    $source = $copy
    if ((git -C $source rev-parse HEAD) -ne $pin) {throw 'Unexpected display source revision'}
    if (!(git -C $source status --porcelain)) {
        git -C $source apply $patch
        if ($LASTEXITCODE) {throw 'Display patch failed'}
    }
    function Assert-DisplaySource {
        $changes = git -C $source -c diff.suppressBlankEmpty=true diff --no-color HEAD
        if ($LASTEXITCODE -or ($changes -join "`n") -cne ((Get-Content $patch) -join "`n") -or
            (git -C $source ls-files --others --exclude-standard)) {throw 'Unexpected launcher modifications'}
    }
    Assert-DisplaySource
}
$settings = "$source/src/XIVLauncher/Settings/ILauncherSettingsV3.cs"
if (!(Select-String -LiteralPath $settings -SimpleMatch 'AdditionalInjectorArgs' -Quiet)) {throw 'Window wait option missing'}
$common = @('-c','Release','--source','https://api.nuget.org/v3/index.json','--nologo','-v:q',
    "-p:CustomAfterMicrosoftCommonTargets=$root/launcher/SurfacePackages.targets",'-p:WarningsAsErrors=NU1903%3BNU1904')
if ($Distribution) { $common += '-p:XhDistribution=true' }
Push-Location "$source/src"
try {
    dotnet build 'XIVLauncher.PatchInstaller/XIVLauncher.PatchInstaller.csproj' @common
    if ($LASTEXITCODE) {throw 'Failed to build upstream dependencies'}
    dotnet publish 'XIVLauncher/XIVLauncher.csproj' @common -r win-x64 --self-contained -p:RuntimeFrameworkVersion=10.0.16 -o $dest
    if ($LASTEXITCODE) {throw 'Failed to publish isolated launcher'}
    if ($WithDisplay) {Assert-DisplaySource}
    elseif (git status --porcelain) {throw 'Upstream checkout was modified'}
} finally { Pop-Location }
$manifest=Get-Content -LiteralPath "$dest/XIVLauncher.deps.json" -Raw | ConvertFrom-Json -AsHashtable
if (!($manifest.libraries.Keys -match '^runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10\.0\.16$')) {
    throw 'Unexpected runtime version'
}
$items = @('XIVLauncher.exe','XIVLauncher.dll','XIVLauncher.Common.Windows.dll','XIVLauncher.Common.dll','System.Text.Json.dll','coreclr.dll')
$files = foreach ($name in $items) {
    $item = Get-Item -LiteralPath "$dest/$name"
    [pscustomobject]@{Name=$name; SHA256=(Get-FileHash -LiteralPath $item.FullName).Hash}
}
@{display=[bool]$WithDisplay; commit=$pin; patch=$patchId; files=$files} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$dest/build-info.json" -Encoding utf8NoBOM
Write-Host "Built launcher $pin in $dest"
