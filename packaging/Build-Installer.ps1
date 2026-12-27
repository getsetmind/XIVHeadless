#requires -Version 7
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$build = "$repo\artifacts\installer-$([guid]::NewGuid())"
$stage = "$build\Payload"
$app = "$stage\App"
$surface = "$app\artifacts\SurfaceTrial"
$null = New-Item -ItemType Directory -Path "$app\tools","$surface\Plugin","$surface\Renderer","$app\build"
Copy-Item -LiteralPath "$PSScriptRoot\Install.ps1" -Destination $stage
Copy-Item -LiteralPath "$repo\build\Build-SurfaceLauncher.ps1","$repo\build\SurfacePackages.targets" -Destination "$app\build"
foreach ($script in 'Language','DisplayMode','Test-LauncherSupport','New-Trial','Trial-PluginConfig','Display','Start-Trial','Update-TrialRenderer') {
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
Copy-Item -LiteralPath "$repo\artifacts\SurfaceBuild\ReShade\LICENSE.md" -Destination "$app\ReShade-LICENSE.md"
foreach ($part in 'Observer','Preview') {
    dotnet publish "$repo\src\$part" -r win-x64 -c Release --self-contained true -p:RuntimeFrameworkVersion=10.0.16 -o "$surface\$part" --source https://api.nuget.org/v3/index.json -p:DebugType=None -v:q
    if ($LASTEXITCODE) {throw "Publish failed: $part"}
}
& "$PSScriptRoot/Write-Notices.ps1" -App $app
& "$PSScriptRoot/Test-Distribution.ps1" -App $app
[IO.Compression.ZipFile]::CreateFromDirectory($stage,"$build\app.zip",[IO.Compression.CompressionLevel]::Fastest,$false)
$out = "$repo\artifacts\XIVHeadless-Setup.exe"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /platform:x64 /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/resource:$build\app.zip,payload" "/out:$out" "$PSScriptRoot\Setup.cs" "$repo\src\Desktop\Language.cs"
if ($LASTEXITCODE) {throw 'Setup build failed'}
Get-Item -LiteralPath $out | Select-Object FullName,Length
