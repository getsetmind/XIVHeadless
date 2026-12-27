#requires -Version 7
param([Parameter(Mandatory)][string]$App)
$ErrorActionPreference='Stop'
$App=(Resolve-Path -LiteralPath $App).Path
$artifacts="$App/artifacts"
$denied = Get-ChildItem $artifacts -File -Recurse |
    Where-Object Name -Match '^(XIVLauncher|steam_api(64)?\.dll|aria2c-xl\.exe|Xceed\.)'
if ($denied) {throw "Unapproved binaries: $($denied.Name -join ', ')"}
$manifests = @(Get-ChildItem $artifacts -Filter '*.deps.json' -Recurse)
if (Compare-Object @('xh.deps.json','XIVHeadless.Preview.deps.json') $manifests.Name) {throw 'Expected only observer and preview manifests'}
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
Write-Host "Distribution inventory checks passed."
