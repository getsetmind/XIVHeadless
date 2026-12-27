#requires -Version 7
param([Parameter(Mandatory)][string]$App)
$ErrorActionPreference='Stop'
$repo = Split-Path $PSScriptRoot
$out = "$App\licenses"
$null = New-Item -Type Directory $out
$cache = (dotnet nuget locals global-packages --list).Split(': ',2)[1]
if (!$cache -or !(Test-Path -LiteralPath $cache)) {throw 'NuGet cache missing'}
$packages = @{}
foreach ($manifest in Get-ChildItem "$App/artifacts" -Recurse -Filter '*.deps.json') {
    $data = Get-Content $manifest.FullName -Raw | ConvertFrom-Json -AsHashtable
    foreach ($key in $data.libraries.Keys) {
        if ($data.libraries[$key].type -eq 'project') {continue}
        $id = $key -replace '^runtimepack\.',''
        $packages[$id] += @($manifest.Name)
    }
}
$inventory = foreach ($id in $packages.Keys | Sort-Object) {
    $dir = Join-Path $cache $id
    $spec = Get-ChildItem -LiteralPath $dir -Filter '*.nuspec'
    $m = ([xml](Get-Content -LiteralPath $spec.FullName -Raw)).package.metadata
    $license = $m.license.InnerText
    $dest = "$out\$($id.Replace('/','-'))"
    $null = New-Item -Type Directory $dest
    $copyright = $m.copyright ?? $m.authors
    $files = Get-ChildItem -LiteralPath $dir -File -Recurse |
        Where-Object Name -Match '^(LICEN[CS]E|THIRD-PARTY-NOTICES|NOTICE|COPYING)(\..*)?$'
    foreach ($file in $files) { Copy-Item -LiteralPath $file.FullName -Destination $dest }
    if ($license -ne 'MIT' -or !($files | Where-Object Name -match '^LICENSE')) {throw "Review license of $id before packaging."}
    [pscustomobject]@{
        package=$id
        license=$license
        attribution=$copyright
        source=$m.repository.url ?? $m.projectUrl
        manifests=$packages[$id] -join ', '
    }
}
$inventory | Export-Csv -LiteralPath "$out/packages.csv"
$deps = "$repo/artifacts/SurfaceBuild/ReShade/deps"
foreach ($dep in Get-ChildItem -LiteralPath $deps -Directory) {
    $dest = "$out/ReShade/$($dep.Name)"
    $null = New-Item -Type Directory $dest
    $files = Get-ChildItem $dep.FullName -File | Where-Object Name -Match '^(LICENSE|COPYING)(\..*)?$'
    if ($files) {
        $files | Copy-Item -Destination $dest
    } elseif ($dep.Name -eq 'fpng') {
        (Get-Content "$dep/src/fpng.cpp" -Raw).Split('/*')[-1].TrimEnd("*/".ToCharArray()) | Set-Content "$dest/LICENSE.txt"
    } elseif ($dep.Name -eq 'stb_image') {
        Get-ChildItem $dep -Filter '*.h' | ForEach-Object { Get-Content $_.FullName -First 4 } | Set-Content "$dest/LICENSE.txt"
    } else {throw "No notice for $dep"}
}
Write-Host "Recorded $($inventory.Count) managed package versions."
