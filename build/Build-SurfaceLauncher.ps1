#requires -Version 7
[CmdletBinding()]
param(
    [string]$Destination = "$PSScriptRoot/../artifacts/SurfaceLauncher",
    [switch]$PortableSdk,
    [string]$SourceArchive,
    [string]$DownloadSources,
    [string]$CompactDll
)
$ErrorActionPreference = 'Stop'
$pin = '7caafa6066a9312eb661682efbb0ebfec015d8af'
$sourceHash = '5F0DF790AA9A367E41260BA714B3D0B20288ABC7394F9EA3D5F3688F48BD3D50'
$sdkHash = '0F6F74B00A3A610520F722AE54EF00FDD5039DF797EAE23F42ED705A0D7D156759CA4AEDBF888F5039D60D75E9A547E330E03E3F73A567A06C519FB09237C282'
$Destination = [IO.Path]::GetFullPath($Destination)
if ($DownloadSources) {
    if (!$PSBoundParameters.ContainsKey('Destination') -or (Test-Path -LiteralPath $Destination)) {
        throw 'The download-only launcher needs a new, separate directory.'
    }
    $DownloadSources = (Resolve-Path -LiteralPath $DownloadSources).Path
    $CompactDll = (Resolve-Path -LiteralPath $CompactDll).Path
}
$work = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('xh-build-' + [guid]::NewGuid()))).FullName
function Expand-VerifiedDownload($Url,$Hash,$Folder) {
    $zip = "$work/$Folder.zip"
    $ProgressPreference = 'SilentlyContinue'
    if ($Folder -eq 'source' -and $SourceArchive) {
        $zip = (Resolve-Path -LiteralPath $SourceArchive).Path
    } else {
        Invoke-WebRequest -Uri $Url -OutFile $zip -MaximumRetryCount 2
    }
    $algorithm = if ($Hash.Length -eq 128) {'SHA512'} else {'SHA256'}
    if ((Get-FileHash -LiteralPath $zip -Algorithm $algorithm).Hash -ne $Hash) {
        throw "Download changed. Refusing to use $Folder."
    }
    [IO.Compression.ZipFile]::ExtractToDirectory($zip,"$work/$Folder")
}
try {
    Expand-VerifiedDownload "https://codeload.github.com/goatcorp/FFXIVQuickLauncher/zip/$pin" $sourceHash source
    $source = "$work/source/FFXIVQuickLauncher-$pin/src"
    if ($DownloadSources) {
        . "$DownloadSources/Enable-Download.ps1"
        Enable-DownloadOnly $source
    }
    $dotnet = (Get-Command dotnet.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    if ($PortableSdk -or !$dotnet -or !((& $dotnet --list-sdks) -match '^10\.')) {
        Write-Host 'Downloading .NET 10 SDK (290 MiB)...'
        Expand-VerifiedDownload 'https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.405/dotnet-sdk-10.0.405-win-x64.zip' $sdkHash sdk
        $dotnet = "$work/sdk/dotnet.exe"
    }
    $common = @('-c','Release',"-p:BuildHash=$($pin.Substring(0,7))","-p:SourceRevisionId=$pin",'--source','https://api.nuget.org/v3/index.json','--nologo','-v:q','--disable-build-servers',
        "-p:CustomAfterMicrosoftCommonTargets=$PSScriptRoot/SurfacePackages.targets",'-p:WarningsAsErrors=NU1903%3BNU1904')
    Push-Location -LiteralPath $source
    try {
        & $dotnet build XIVLauncher.PatchInstaller/XIVLauncher.PatchInstaller.csproj @common
        if ($LASTEXITCODE) {throw 'Failed to build upstream dependencies'}
        & $dotnet publish XIVLauncher/XIVLauncher.csproj @common -r win-x64 --self-contained -p:RuntimeFrameworkVersion=10.0.16 -o $Destination
        if ($LASTEXITCODE) {throw 'Failed to publish upstream launcher'}
        if ($DownloadSources) {
            Copy-Item -LiteralPath "$DownloadSources/Reader" -Destination "$work/Reader" -Recurse
            & $dotnet publish "$work/Reader/XIVHeadless.PatchSource.csproj" @common -r win-x64 --self-contained -p:RuntimeFrameworkVersion=10.0.16 "-p:LauncherDir=$Destination" "-p:CompactDll=$CompactDll" -o "$Destination/Reader"
            if ($LASTEXITCODE) {throw 'Failed to build the local patch reader.'}
        }
    } finally { Pop-Location }
    $items = 'XIVLauncher.exe','XIVLauncher.dll','XIVLauncher.Common.Windows.dll','XIVLauncher.Common.dll','System.Text.Json.dll','coreclr.dll'
    $files = foreach ($name in $items) {
        [pscustomobject]@{Name=$name; SHA256=(Get-FileHash -LiteralPath "$Destination/$name").Hash}
    }
    $info = @{commit=$pin; sourceSha256=$sourceHash; files=$files}
    if ($DownloadSources) {$info.patch = 'download-only'}
    $info | ConvertTo-Json -Depth 4 |
        Set-Content -LiteralPath "$Destination/build-info.json" -Encoding utf8NoBOM
} finally {
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    if ([IO.Path]::GetRelativePath($temp,$work) -match '^xh-build-[a-zA-Z0-9._-]+$') {
        try { [IO.Directory]::Delete($work,$true) }
        catch { Write-Warning "Temporary files remain in $work" }
    }
}
