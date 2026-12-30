#requires -Version 7
param([Parameter(Mandatory)][string]$App)
$ErrorActionPreference='Stop'
$repo = Split-Path $PSScriptRoot
$out = "$App\licenses"
$null = New-Item -Type Directory -Force $out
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
