#requires -Version 7
param([Parameter(Mandatory)][string]$App)
$ErrorActionPreference='Stop'
$App=(Resolve-Path -LiteralPath $App).Path
$artifacts="$App/artifacts"
$denied = Get-ChildItem $artifacts -File -Recurse |
    Where-Object Name -Match '^(steam_api(64)?\.dll|aria2c-xl\.exe|Xceed\.)'
if ($denied) {throw "Unapproved binaries: $($denied.Name -join ', ')"}
$manifests = @(Get-ChildItem $artifacts -Filter '*.deps.json' -Recurse)
if ($manifests.Count -ne 3) {throw 'Expected launcher, preview and observer manifests'}
$required = foreach ($manifest in $manifests) {
    $data = Get-Content -LiteralPath $manifest.FullName -Raw | ConvertFrom-Json -AsHashtable
    $target = $data.targets[$data.runtimeTarget.name]
    $names = foreach ($lib in $target.Values) {
        foreach ($group in 'native','runtime','resources') {
            foreach ($path in $lib[$group].Keys) {
                if ($path) {Split-Path $path -Leaf}
            }
        }
    }
    $hostName = $manifest.Name.Replace('.deps.json','.exe')
    foreach ($file in Get-ChildItem $manifest.DirectoryName -File -Recurse) {
        if ($file.Extension -notin '.dll','.exe' -or $file.Name -eq $hostName) {continue}
        if ($file.Name -like '*.resources.dll' -and $file.Name.Replace('.resources.dll','.dll') -in $names) {continue}
        if ($file.Name -notin $names) {throw "Unlisted binary: $file"}
    }
    foreach ($key in $data.libraries.Keys) {
        if ($data.libraries[$key].type -ne 'project') {$key -replace '^runtimepack\.',''}
    }
}
$inventory = Import-Csv -LiteralPath "$App/licenses/packages.csv"
if (Compare-Object ($required | Sort-Object -Unique) $inventory.package) {throw 'Incomplete notices'}
foreach ($id in $inventory.package) {
    $files=Get-ChildItem -LiteralPath "$App/licenses/$($id.Replace('/','-'))" -File
    if (!($files | Where-Object Length -gt 0)) { throw "No license for $id" }
}
$archive = [IO.Compression.ZipFile]::OpenRead("$App/XIVLauncher-Source.zip")
try {
    $paths = $archive.Entries.FullName
    if ($paths -match '\.(dll|exe|so|dylib)$') {throw 'Unexpected binary in source archive'}
    foreach ($entry in 'LICENSE','launcher/Build-Source.ps1','launcher/SurfacePackages.targets','src/XIVLauncher/XIVLauncher.csproj') {
        if ($entry -notin $paths) {throw "Missing $entry"}
    }
} finally { $archive.Dispose() }
Write-Host "Distribution inventory and source archive checks passed."
