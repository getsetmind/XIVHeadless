#requires -Version 7
function Get-TrialRenderer([bool]$Windowless) {
    if ($Windowless) {
        $setup = $binary = "$PSScriptRoot/../artifacts/SurfaceTrial/Renderer"
    } else {
        $setup = "$PSScriptRoot/../artifacts/ReShade/bin/AnyCPU/Release"
        $binary = "$PSScriptRoot/../artifacts/ReShade/bin/x64/Release"
    }
    [pscustomobject]@{
        Setup = Join-Path $setup 'ReShade Setup.exe'
        Hash = (Get-FileHash -LiteralPath "$binary/ReShade64.dll").Hash
    }
}

function Assert-PrivateRenderer([string]$Trial, [string]$GameRoot) {
    if (!$GameRoot -or $GameRoot -eq "$Trial\Client" -or !(Test-Path -LiteralPath "$Trial/Profile/dalamudConfig.json")) {
        throw 'Not a test client'
    }
    foreach ($relative in '.','Client','Client/game','Client/game/ffxiv_dx11.exe','Client/game/dxgi.dll','trial.json') {
        $item = Get-Item -LiteralPath (Join-Path $Trial $relative) -Force -ErrorAction Stop
        if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Renderer updates require private files and directories.'
        }
    }
}
