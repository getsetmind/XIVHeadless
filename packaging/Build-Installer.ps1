#requires -Version 7
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$build = "$repo\artifacts\installer-$([guid]::NewGuid())"
$stage = "$build\Payload"
$app = "$stage\App"
$surface = "$app\artifacts\SurfaceTrial"
$launcher = "$app\artifacts\DisplayLauncher"
$null = New-Item -ItemType Directory -Path "$app\tools","$surface\Plugin","$surface\Renderer",$launcher
Copy-Item -LiteralPath "$PSScriptRoot\Install.ps1" -Destination $stage
foreach ($script in 'Language','New-Trial','Trial-PluginConfig','Display','Start-Trial','Update-TrialRenderer') {
    Copy-Item -LiteralPath "$repo\tools\$script.ps1" -Destination "$app\tools"
}
Copy-Item -LiteralPath "$repo\XIVHeadless.cmd","$repo\Preview.cmd","$repo\Observe.cmd","$repo\xh.cmd" -Destination $app
dotnet build "$repo\src\Plugin" -c Release --artifacts-path "$build\managed" --source https://api.nuget.org/v3/index.json -v:q
if ($LASTEXITCODE) {throw 'Plugin build failed'}
foreach ($name in 'XIVHeadless.dll','XIVHeadless.json') {
    Copy-Item -LiteralPath "$build\managed\bin\XIVHeadless\release\$name" -Destination "$surface\Plugin"
}
Copy-Item -LiteralPath "$repo\LICENSE","$repo\THIRD_PARTY.md" -Destination $app
foreach ($file in 'Renderer\ReShade Setup.exe','Renderer\ReShade64.dll') {
    Copy-Item -LiteralPath "$repo\artifacts\SurfaceTrial\$file" -Destination "$surface\$file"
}
$src = "$repo\artifacts\DistributionLauncher"
if (!(Test-Path "$src/build-info.json")) {throw "Run build/Build-SurfaceLauncher.ps1 -Distribution first."}
foreach ($file in Get-ChildItem -LiteralPath $src -File -Recurse) {
    $rel = [IO.Path]::GetRelativePath($src,$file.FullName)
    if ($file.Name -match '^(steam_api(64)?\.dll|aria2c-xl\.exe|Xceed\.)') {throw "Unexpected file in distribution: $rel"}
    if ($rel -notmatch '^(?:[a-z]{2,3}(?:-[a-z]+)?\\)?[^\\]+\.(dll|exe)$|^(build-info|XIVLauncher.deps|XIVLauncher.runtimeconfig)\.json$') {continue}
    $null = [IO.Directory]::CreateDirectory((Split-Path "$launcher\$rel"))
    Copy-Item -LiteralPath $file.FullName -Destination "$launcher\$rel"
}
Copy-Item -LiteralPath "$repo\launcher\LICENSE" -Destination "$app\XIVLauncher-LICENSE.txt"
Copy-Item -LiteralPath "$repo\artifacts\SurfaceBuild\ReShade\LICENSE.md" -Destination "$app\ReShade-LICENSE.md"
foreach ($part in 'Observer','Preview') {
    dotnet publish "$repo\src\$part" -r win-x64 -c Release --self-contained true -o "$surface\$part" --source https://api.nuget.org/v3/index.json -p:DebugType=None -v:q
    if ($LASTEXITCODE) {throw "Publish failed: $part"}
}
& "$PSScriptRoot/Write-Notices.ps1" -App $app
& "$PSScriptRoot/Export-LauncherSource.ps1" -Build $build -App $app
& "$PSScriptRoot/Test-Distribution.ps1" -App $app
[IO.Compression.ZipFile]::CreateFromDirectory($stage,"$build\app.zip",[IO.Compression.CompressionLevel]::Fastest,$false)
$out = "$repo\artifacts\XIVHeadless-Setup.exe"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /platform:x64 /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/resource:$build\app.zip,payload" "/out:$out" "$PSScriptRoot\Setup.cs" "$repo\src\Desktop\Language.cs"
if ($LASTEXITCODE) {throw 'Setup build failed'}
Get-Item -LiteralPath $out | Select-Object FullName,Length
