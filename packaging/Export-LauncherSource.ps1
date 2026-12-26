#requires -Version 7
param([Parameter(Mandatory)][string]$Build,[Parameter(Mandatory)][string]$App)
$ErrorActionPreference='Stop'
$repo = Split-Path $PSScriptRoot
$info = Get-Content "$App/artifacts/DisplayLauncher/build-info.json" -Raw | ConvertFrom-Json
$patchId = (Get-FileHash "$repo/launcher/LauncherDisplay.patch").Hash.Substring(0,12)
if ($info.patch -ne $patchId) {throw "Rebuild the distribution launcher after changing the patch."}
$dir = "$repo/artifacts/DisplayLauncherSource-$patchId"
if (!$info.display -or $info.commit -ne (git -C $dir rev-parse HEAD)) {throw 'Wrong launcher source revision'}
$diff = git -C $dir -c diff.suppressBlankEmpty=true diff --no-color HEAD
if ($LASTEXITCODE -or ($diff -join [Environment]::NewLine) -cne ((Get-Content "$repo/launcher/LauncherDisplay.patch") -join [Environment]::NewLine)) {
    throw 'Source differs from the launcher patch'
}
foreach ($file in $info.files) {
    if ((Get-FileHash -LiteralPath "$App/artifacts/DisplayLauncher/$($file.Name)").Hash -ne $file.SHA256) {throw "Changed file $($file.Name)"}
}
$dest = "$Build/Source"
$files = git -C $dir -c core.quotePath=false ls-files -- LICENSE src
if ($LASTEXITCODE -or !$files) {throw 'Missing tracked launcher sources'}
foreach ($path in $files) {
    if ($path -match '^src/\.idea/|\.(dll|exe|so|dylib)$') {continue}
    $null = [IO.Directory]::CreateDirectory((Split-Path "$dest/$path"))
    Copy-Item -LiteralPath "$dir/$path" -Destination "$dest/$path"
}
$null = New-Item -Type Directory "$dest/launcher"
foreach ($name in 'Build-Source.ps1','SurfacePackages.targets','LauncherDisplay.patch','README.md','LICENSE') {
    Copy-Item -LiteralPath "$repo/launcher/$name" -Destination "$dest/launcher"
}
[IO.Compression.ZipFile]::CreateFromDirectory($dest,"$App/XIVLauncher-Source.zip")
