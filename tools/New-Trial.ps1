#requires -Version 7
# Make a private test installation. The original game and normal launcher settings are never written.
[CmdletBinding()]
param(
    [string]$GameRoot = "$([Environment]::GetFolderPath('ProgramFilesX86'))\SquareEnix\FINAL FANTASY XIV - A Realm Reborn",
    [switch]$Windowless,
    [switch]$Compact,
    [string]$PatchReader,
    [switch]$Resume,
    [string]$Trial,
    [string[]]$ExtraPlugin = @(),
    [string]$McpDll = "$PSScriptRoot\..\..\DalamudMCP\src\DalamudMCP.Plugin\bin\Release\DalamudMCP.dll"
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/Language.ps1"
. "$PSScriptRoot/Trial-Renderer.ps1"
$game = [IO.Path]::TrimEndingDirectorySeparator((Resolve-Path -LiteralPath $GameRoot).Path)
$root = Split-Path $PSScriptRoot
if ($Compact -and !$Windowless) {throw '-Compact requires -Windowless.'}
if ($PatchReader -and !$Compact) {throw 'A patch source requires -Compact.'}
if ($Resume -and !$Compact) {throw '-Resume requires -Windowless -Compact.'}
if ($Resume -and ($ExtraPlugin.Count -or $PSBoundParameters.ContainsKey('McpDll'))) {
    throw 'Resume uses the existing plugin configuration. Omit -ExtraPlugin and -McpDll.'
}
if (!$Trial) { $Trial = Join-Path "$env:LOCALAPPDATA\XIVHeadless" $(if ($Compact) {'Compact'} elseif ($Windowless) {'Windowless'} else {'Trial'}) }
$renderer = Get-TrialRenderer $Windowless
if (!$Resume) { $setup = (Resolve-Path -LiteralPath $renderer.Setup).Path }
$plugin = if ($Windowless) { "$root/artifacts/SurfaceTrial/Plugin/XIVHeadless.dll" }
          else { "$root/src/Plugin/bin/Release/net10.0-windows/XIVHeadless.dll" }
$plugin = (Resolve-Path -LiteralPath $plugin).Path
$Trial = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Trial))
if (!$Resume -and (Test-Path -LiteralPath $Trial)) {throw 'Trial already exists. Choose an empty new trial path.'}
if ($Trial -eq $game -or $Trial.StartsWith($game + '\',[StringComparison]::OrdinalIgnoreCase)) {throw 'Trial must be outside game folder'}
if ($Compact) {
    . "$PSScriptRoot/CompactAssets.ps1"
    if ($Resume) { Assert-CompactResume $Trial }
    else { Assert-CompactLocation $Trial }
    $copier = "$root/artifacts/SurfaceTrial/Compact/XIVHeadless.Compact.exe"
    if ($PatchReader) {
        $copier = $PatchReader
    } elseif (Test-Path -LiteralPath "$root/src/Compact/Compact.csproj" -PathType Leaf) {
        dotnet build "$root/src/Compact/Compact.csproj" -c Release -v:q --nologo
        if ($LASTEXITCODE) {throw 'Failed to build the compact asset tool.'}
        $copier = "$root/src/Compact/bin/Release/net10.0-windows/XIVHeadless.Compact.exe"
    }
    if (!(Test-Path -LiteralPath $copier -PathType Leaf)) {throw 'The compact installer is missing.'}
}
$install = Join-Path $Trial 'Client'
$profile = Join-Path $Trial 'Profile'
$exe = Join-Path $install 'game\ffxiv_dx11.exe'
$names = @('ffxiv_dx11.exe','ffxivgame.bck','ffxivgame.ver','fileinfo.fiin','bink2w32.dll','bink2w64.dll','nvngx_dlss.dll','XInputXIV3.dll','XInputXIV9.dll')
$required = @('boot','game\ffxiv_dx11.exe','game\ffxivgame.ver')
if (!$PatchReader) { $required += 'game\movie','game\sqpack' }
foreach ($name in $required) {
    if (!(Test-Path -LiteralPath (Join-Path $game $name))) {throw "Missing $name"}
}
if (!$Resume) {
    $null = New-Item -Type Directory "$install\game",$profile
    Copy-Item -LiteralPath "$game\boot" -Destination "$install\boot" -Recurse
    foreach ($name in $names) {
        $src = Join-Path "$game\game" $name
        if (Test-Path -LiteralPath $src -PathType Leaf) {Copy-Item -LiteralPath $src -Destination "$install\game"}
    }
}
$clientHash = (Get-FileHash -LiteralPath $exe).Hash
if ($clientHash -ne (Get-FileHash -LiteralPath "$game\game\ffxiv_dx11.exe").Hash) {
    throw 'Client copy mismatch'
}
if (!$Resume) {
    # Use the upstream setup command, exclusively against the new local copy.
    $p = Start-Process -FilePath $setup -ArgumentList @('--headless','--api','dxgi',('"' + $exe + '"')) -PassThru -Wait -WindowStyle Hidden -WorkingDirectory $Trial -RedirectStandardOutput "$Trial\setup.log" -RedirectStandardError "$Trial\setup-errors.log"
    if ($p.ExitCode -ne 0) {throw "Test setup failed. Check $Trial\setup.log"}
}
if ((Get-FileHash -LiteralPath "$install\game\dxgi.dll").Hash -ne $renderer.Hash) {
    throw 'Unexpected graphics backend. Stop before launch.'
}
. "$PSScriptRoot/Trial-PluginConfig.ps1"
if ($Resume) {
    $config = Get-Content -LiteralPath "$profile/launcherConfigV3.json" -Raw | ConvertFrom-Json
    if ($config.GamePath -ne $install -or $config.AutologinEnabled -or !$config.AskBeforePatchInstall -or
        !$config.InGameAddonEnabled -or $config.AdditionalInjectorArgs -cne '--no-wait') {
        throw 'Unexpected launcher settings in the partial trial.'
    }
    $null = Read-TrialPluginConfig -Json (Get-Content -LiteralPath "$profile/dalamudConfig.json" -Raw)
} else {
    $launcherConfig = @{
      GamePath=$install
      AutologinEnabled=$false
      InGameAddonEnabled=$true
      AskBeforePatchInstall=$true
      UniqueIdCacheEnabled=$false
      OtpServerEnabled=$false
      Language=(Get-XhText Japanese English English)
      LauncherLanguage=(Get-XhText Japanese English SimplifiedChinese)
    }
    if ($Windowless) { $launcherConfig.AdditionalInjectorArgs = '--no-wait' }
    $launcherConfig | ConvertTo-Json | Set-Content -LiteralPath "$profile\launcherConfigV3.json" -Encoding utf8NoBOM
    $dalamudConfig = New-TrialPluginConfig -Plugin $plugin -McpDll $McpDll -Windowless:$Windowless -ExtraPlugin $ExtraPlugin
    $json = $dalamudConfig | ConvertTo-Json -Depth 8
    $null = Read-TrialPluginConfig -Json $json
    $json | Set-Content -LiteralPath "$profile\dalamudConfig.json" -Encoding utf8NoBOM
    if ($Compact) { Set-Content -LiteralPath "$Trial/display-mode.txt" -Value fixed -Encoding utf8NoBOM }
}
# Publish trial.json only once the full asset tree is ready.
$meta = @{GameRoot=$game; Windowless=[bool]$Windowless; Version=(Get-Content -LiteralPath "$install\game\ffxivgame.ver" -Raw).Trim()
          Renderer=$renderer.Hash}
if ($Compact) {
    $action = if ($Resume) { 'resume' } else { 'build' }
    & $copier $action "$game\game" $Trial
    if ($LASTEXITCODE) {throw 'Compact copy incomplete. If compact-progress.json exists, fix the cause and retry with -Resume.'}
    $meta.Compact = (Get-FileHash -LiteralPath "$Trial/compact-assets.json").Hash
    $meta.ClientSHA256 = $clientHash
    Assert-CompactAssets -Trial $Trial -Stamp $meta.Compact -Version $meta.Version -ClientSHA256 $meta.ClientSHA256
} else {
    foreach ($folder in 'movie','sqpack') {
        $null = New-Item -ItemType Junction -Path "$install\game\$folder" -Target "$game\game\$folder"
    }
}
$draft = Join-Path $Trial ("trial." + [guid]::NewGuid().ToString('N') + ".tmp")
$meta | ConvertTo-Json | Set-Content -LiteralPath $draft -Encoding utf8NoBOM
[IO.File]::Move($draft, (Join-Path $Trial 'trial.json'))
if ($Compact) { [IO.File]::Delete((Join-Path $Trial 'compact-progress.json')) }
Get-XhText "専用環境を作成しました。 $Trial" "Created profile in $Trial" "已创建独立配置 $Trial"
