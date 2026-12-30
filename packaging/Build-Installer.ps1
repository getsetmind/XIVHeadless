#requires -Version 7
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$build = "$repo\artifacts\installer-$([guid]::NewGuid())"
$stage = "$build\Payload"
$app = "$stage\App"
$surface = "$app\artifacts\SurfaceTrial"
$null = New-Item -ItemType Directory -Path "$app\tools","$surface\Plugin","$surface\Renderer","$app\build"
Copy-Item -LiteralPath "$PSScriptRoot\Install.ps1" -Destination $stage
Copy-Item -LiteralPath "$repo\build\Build-SurfaceLauncher.ps1","$repo\build\SurfacePackages.targets","$PSScriptRoot\InstallData.ps1" -Destination "$app\build"
Copy-Item -LiteralPath "$PSScriptRoot\Download.ps1" -Destination "$app\build"
$download = "$app\build\Download"
$null = New-Item -ItemType Directory -Path "$download\Reader"
foreach ($file in 'COPYING','DownloadOnly.cs','Enable-Download.ps1','Reader/XIVHeadless.PatchSource.csproj','Reader/Program.cs','Reader/PatchFiles.cs') {
    Copy-Item -LiteralPath "$repo/platform/windows/Download/$file" -Destination "$download/$file"
}
foreach ($script in 'Language','DisplayMode','Test-LauncherSupport','New-Trial','Trial-PluginConfig','Trial-Renderer','CompactAssets','Display','Start-Trial','Update-TrialRenderer') {
    Copy-Item -LiteralPath "$repo\tools\$script.ps1" -Destination "$app\tools"
}
Copy-Item -LiteralPath "$repo\XIVHeadless.cmd","$repo\Preview.cmd","$repo\Observe.cmd","$repo\xh.cmd" -Destination $app
dotnet build "$repo\src\Plugin" -c Release --artifacts-path "$build\managed" --source https://api.nuget.org/v3/index.json -p:DebugType=None -v:q
if ($LASTEXITCODE) {throw 'Plugin build failed'}
foreach ($name in 'XIVHeadless.dll','XIVHeadless.json') {
    Copy-Item -LiteralPath "$build\managed\bin\XIVHeadless\release\$name" -Destination "$surface\Plugin"
}
Copy-Item -LiteralPath "$repo\LICENSE","$repo\THIRD_PARTY.md" -Destination $app
# Package the same renderer as the Mac archive without replacing the one
# used by a developer's existing Windowless trial.
& "$repo/build/Build-Setup.ps1" -Windowless -RendererDirectory "$surface/Renderer"
Copy-Item -LiteralPath "$repo\artifacts\SurfaceBuild\ReShade\LICENSE.md" -Destination "$app\ReShade-LICENSE.md"
foreach ($part in 'Observer','Preview','Compact') {
    dotnet publish "$repo\src\$part" -r win-x64 -c Release --self-contained true -p:RuntimeFrameworkVersion=10.0.16 -o "$surface\$part" --source https://api.nuget.org/v3/index.json -p:DebugType=None -v:q
    if ($LASTEXITCODE) {throw "Publish failed: $part"}
}
& "$PSScriptRoot/Write-Notices.ps1" -App $app
& "$PSScriptRoot/Test-Distribution.ps1" -App $app
& "$PSScriptRoot/New-SetupArchive.ps1" -Payload $stage -Output "$build/app.zip"
$out = "$repo\artifacts\XIVHeadless-Setup.exe"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /platform:x64 /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/resource:$build\app.zip,payload" "/out:$out" "$PSScriptRoot\Setup.cs" "$repo\src\Desktop\Language.cs"
if ($LASTEXITCODE) {throw 'Setup build failed'}
Get-Item -LiteralPath $out | Select-Object FullName,Length
