#requires -Version 7
# Make a private test installation. The original game and normal launcher settings are never written.
[CmdletBinding()]
param(
    [string]$GameRoot = "$([Environment]::GetFolderPath('ProgramFilesX86'))\SquareEnix\FINAL FANTASY XIV - A Realm Reborn",
    [switch]$Windowless,
    [string]$Trial,
    [string]$McpDll = "$PSScriptRoot\..\..\DalamudMCP\src\DalamudMCP.Plugin\bin\Release\DalamudMCP.dll"
)
$ErrorActionPreference='Stop'
$game = (Resolve-Path -LiteralPath $GameRoot).Path
$root = Split-Path $PSScriptRoot
if (!$Trial) { $Trial = Join-Path "$env:LOCALAPPDATA\XIVHeadless" $(if ($Windowless) {'Windowless'} else {'Trial'}) }
if ($Windowless) {
    $setup = (Resolve-Path "$root/artifacts/SurfaceTrial/Renderer/ReShade Setup.exe").Path
    $renderer = (Resolve-Path "$root/artifacts/SurfaceTrial/Renderer/ReShade64.dll").Path
    $plugin = (Resolve-Path "$root/artifacts/SurfaceTrial/Plugin/XIVHeadless.dll").Path
} else {
    $setup = (Resolve-Path "$root/artifacts/ReShade/bin/AnyCPU/Release/ReShade Setup.exe").Path
    $renderer = (Resolve-Path "$root/artifacts/ReShade/bin/x64/Release/ReShade64.dll").Path
    $plugin = (Resolve-Path "$root/src/Plugin/bin/Release/net10.0-windows/XIVHeadless.dll").Path
}
$Trial = [IO.Path]::GetFullPath($Trial)
if (Test-Path -LiteralPath $Trial) {throw 'Trial already exists. Choose an empty new trial path.'}
if ($Trial.StartsWith($game + '\',[StringComparison]::OrdinalIgnoreCase)) {throw 'Trial must be outside game folder'}
$install = Join-Path $Trial 'Client'
$profile = Join-Path $Trial 'Profile'
$exe = Join-Path $install 'game\ffxiv_dx11.exe'
$names = @('ffxiv_dx11.exe','ffxivgame.bck','ffxivgame.ver','fileinfo.fiin','bink2w32.dll','bink2w64.dll','nvngx_dlss.dll','XInputXIV3.dll','XInputXIV9.dll')
foreach ($name in 'boot','game\movie','game\sqpack','game\ffxiv_dx11.exe','game\ffxivgame.ver') {
    if (!(Test-Path -LiteralPath (Join-Path $game $name))) {throw "Missing $name"}
}
$null = New-Item -Type Directory "$install\game",$profile
Copy-Item -LiteralPath "$game\boot" -Destination "$install\boot" -Recurse
foreach ($name in $names) {
    $src = Join-Path "$game\game" $name
    if (Test-Path -LiteralPath $src -PathType Leaf) {Copy-Item -LiteralPath $src -Destination "$install\game"}
}
if ((Get-FileHash -LiteralPath $exe).Hash -ne (Get-FileHash -LiteralPath "$game\game\ffxiv_dx11.exe").Hash) {
    throw 'Client copy mismatch'
}
# Use the upstream setup command, exclusively against the new local copy.
$p = Start-Process -FilePath $setup -ArgumentList @('--headless','--api','dxgi',('"' + $exe + '"')) -PassThru -Wait -WindowStyle Hidden -WorkingDirectory $Trial -RedirectStandardOutput "$Trial\setup.log" -RedirectStandardError "$Trial\setup-errors.log"
if ($p.ExitCode -ne 0) {throw "Test setup failed. Check $Trial\setup.log"}
if ((Get-FileHash -LiteralPath "$install\game\dxgi.dll").Hash -ne (Get-FileHash -LiteralPath $renderer).Hash) {
    throw 'Unexpected graphics backend. Stop before launch.'
}
$locations = @(@{Path=$plugin; IsEnabled=$true})
if ($McpDll -and (Test-Path -LiteralPath $McpDll)) {
    $locations += @{Path=(Resolve-Path -LiteralPath $McpDll).Path; IsEnabled=$true}
}
$launcherConfig = @{
  GamePath=$install
  AutologinEnabled=$false
  InGameAddonEnabled=$true
  AskBeforePatchInstall=$true
  UniqueIdCacheEnabled=$false
  OtpServerEnabled=$false
  Language='Japanese'
  LauncherLanguage='Japanese'
}
if ($Windowless) { $launcherConfig.AdditionalInjectorArgs = '--no-wait' }
$launcherConfig | ConvertTo-Json | Set-Content -LiteralPath "$profile\launcherConfigV3.json" -Encoding utf8NoBOM
$settings=@{}
$plugins=@()
foreach ($location in $locations) {
    $id = [guid]::NewGuid().ToString()
    $settings[$location.Path]=@{StartOnBoot=$true; WorkingPluginId=$id; AutomaticReloading=$false}
    $plugins+=@{InternalName=[IO.Path]::GetFileNameWithoutExtension($location.Path);WorkingPluginId=$id;IsEnabled=$true}
}
$dalamudConfig = @{
    DevPluginLoadLocations=$locations; DevMode=$true; DevPluginSettings=$settings
    DefaultProfile=@{'$type'='Dalamud.Plugin.Internal.Profiles.ProfileModelV1, Dalamud'
        id=[guid]::Empty.ToString(); n='DEFAULT'; e=$true; Plugins=$plugins}
}
if ($Windowless) { $dalamudConfig.IsDisableViewport = $true }
$dalamudConfig | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$profile\dalamudConfig.json" -Encoding utf8NoBOM
# Last step. Link the two existing content directories, never copy, update or delete their contents.
# Never patch or repair this trial. Run updates via the normal game installation.
foreach ($folder in 'movie','sqpack') {
    $null = New-Item -ItemType Junction -Path "$install\game\$folder" -Target "$game\game\$folder"
}
@{GameRoot=$game; Windowless=[bool]$Windowless; Version=(Get-Content -LiteralPath "$game\game\ffxivgame.ver" -Raw).Trim()
  Renderer=(Get-FileHash -LiteralPath $renderer).Hash} | ConvertTo-Json | Set-Content -LiteralPath "$Trial\trial.json" -Encoding utf8NoBOM
"Ready: $Trial. No launch performed."
