#requires -Version 7
# Read metadata only. Do not load assemblies or launch a game.
[CmdletBinding()]
param([string]$Directory = "$env:LOCALAPPDATA\XIVLauncher\current")
$ErrorActionPreference = 'Stop'
function Test-LauncherMember([string]$File, [string]$Type, [switch]$Runner) {
    $stream = [IO.File]::OpenRead($File)
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
        try {
            $reader = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            foreach ($id in $reader.TypeDefinitions) {
                $definition = $reader.GetTypeDefinition($id)
                if ($reader.GetString($definition.Name) -cne $Type) { continue }
                if ($Runner) {
                    foreach ($handle in $definition.GetMethods()) {
                        $method = $reader.GetMethodDefinition($handle)
                        if ($reader.GetString($method.Name) -cne 'Run') { continue }
                        foreach ($parameter in $method.GetParameters()) {
                            if ($reader.GetString($reader.GetParameter($parameter).Name) -ceq 'additionalInjectorArgs') { return $true }
                        }
                    }
                } else {
                    foreach ($handle in $definition.GetProperties()) {
                        if ($reader.GetString($reader.GetPropertyDefinition($handle).Name) -ceq 'AdditionalInjectorArgs') { return $true }
                    }
                }
            }
            return $false
        } finally { $pe.Dispose() }
    } finally { $stream.Dispose() }
}
$dir = (Resolve-Path -LiteralPath $Directory).Path
$settings = Test-LauncherMember "$dir/XIVLauncher.dll" 'ILauncherSettingsV3'
$runner = Test-LauncherMember "$dir/XIVLauncher.Common.Windows.dll" 'WindowsDalamudRunner' -Runner
[pscustomobject]@{
    Version = (Get-Item -LiteralPath "$dir/XIVLauncher.exe").VersionInfo.ProductVersion
    HasInjectorSetting = $settings
    HasRunnerParameter = $runner
    CanRequestNoWait = $settings -and $runner
}
