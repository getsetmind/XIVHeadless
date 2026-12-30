#requires -Version 7
[CmdletBinding()]
param([string]$Zig = 'zig')
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$build = Join-Path $repo ("artifacts/mac-package-" + [Guid]::NewGuid().ToString('N'))
$stage = Join-Path $build 'XIVHeadless'
$renderer = "$repo/artifacts/SurfaceBuild/ReShade"
$null = New-Item -ItemType Directory "$stage/bin/probe","$stage/plugin","$stage/lib"

# Only the file cloner runs natively on Apple Silicon. Build it from C on
# the same host as the Windows renderer. End users do not need a compiler.
& $Zig cc -target aarch64-macos.13.0 -Oz -Wall -Wextra -Werror -fno-ident '-Wl,-dead_strip' -o "$stage/bin/xiv-clone" "$repo/platform/macos/clone.c"
if ($LASTEXITCODE) { throw 'Apple Silicon helper build failed' }

& "$repo/build/Build-Renderer.ps1" -Windowless -Platform x64
& "$repo/native/build.cmd"
if ($LASTEXITCODE) { throw 'Native build failed' }
dotnet build "$repo/src/Plugin" -c Release --artifacts-path "$build/managed" -p:DebugType=None --nologo -v:q
if ($LASTEXITCODE) { throw 'Plugin build failed' }

Copy-Item -LiteralPath "$repo/platform/macos/XIVHeadless.command","$repo/LICENSE","$repo/THIRD_PARTY.md" -Destination $stage
Copy-Item -LiteralPath "$repo/platform/macos/client.sh" -Destination "$stage/lib"
Copy-Item -LiteralPath "$repo/docs/macos.md" -Destination "$stage/README.md"
Copy-Item -LiteralPath "$renderer/LICENSE.md" -Destination "$stage/ReShade-LICENSE.md"
Copy-Item -LiteralPath "$renderer/bin/x64/Release/ReShade64.dll" -Destination "$stage/bin/probe/dxgi.dll"
Copy-Item -LiteralPath "$repo/native/out/probe.exe" -Destination "$stage/bin/probe/XIVHeadless.RenderTest.exe"
Copy-Item -LiteralPath "$repo/native/out/XIVHeadless.Session.exe" -Destination "$stage/bin"
foreach ($file in 'XIVHeadless.dll','XIVHeadless.json') {
    Copy-Item -LiteralPath "$build/managed/bin/XIVHeadless/release/$file" -Destination "$stage/plugin"
}
& "$PSScriptRoot/Write-RendererNotices.ps1" -App $stage
Copy-Item -LiteralPath "$PSScriptRoot/Zig-LICENSE.txt" -Destination "$stage/licenses"
$zip = Join-Path $repo 'artifacts/XIVHeadless-macOS.zip'
py -3 "$PSScriptRoot/zip_macos.py" $stage $zip
if ($LASTEXITCODE) { throw 'Packaging failed' }
Get-Item -LiteralPath $zip | Select-Object FullName, Length
