#requires -Version 7
# Test two launch paths to one executable, without touching the installed game.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$renderer = Join-Path $root 'artifacts/SurfaceTrial/Renderer'
$setup = (Resolve-Path -LiteralPath "$renderer/ReShade Setup.exe").Path
$folder = Join-Path $root ("artifacts/SharedSurface-" + [guid]::NewGuid().ToString('N'))
$normal = Join-Path $folder 'Normal'
$isolated = Join-Path $folder 'Isolated'
$null = New-Item -ItemType Directory -Path $normal,$isolated
$name = 'XIVHeadless.RenderTest.exe'
Copy-Item -LiteralPath "$root/native/out/probe.exe" -Destination "$normal/$name"
$hash = (Get-FileHash -LiteralPath "$normal/$name").Hash
$null = New-Item -ItemType HardLink -Path "$isolated/$name" -Target "$normal/$name"
function Invoke-SharedProbe([string]$Directory, [string]$Tag, [switch]$Composition) {
    $psi = [Diagnostics.ProcessStartInfo]::new("$Directory/$name")
    $psi.WorkingDirectory = $Directory
    $psi.CreateNoWindow = $true
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    foreach ($key in 'XIVHEADLESS_DRIVER','XIVHEADLESS_SURFACE','XIVHEADLESS_HIDE') {
        $null = $psi.Environment.Remove($key)
    }
    if ($Composition) {
        $psi.Environment['XIVHEADLESS_DRIVER'] = 'warp'
        $psi.Environment['XIVHEADLESS_SURFACE'] = 'composition'
        $psi.Arguments = 'software surface'
    } else { $psi.Arguments = 'default game' }
    $p = [Diagnostics.Process]::Start($psi)
    try {
        $out = $p.StandardOutput.ReadToEndAsync()
        $err = $p.StandardError.ReadToEndAsync()
        if (!$p.WaitForExit(60000)) { throw "Timeout in $Tag" }
        $out.Result, $err.Result | Set-Content -LiteralPath "$folder/$Tag.txt"
        if ($p.ExitCode) { throw "Probe failed at $Tag. See $folder/$Tag.txt" }
        $adapter = ($out.Result -split '\r?\n' | Where-Object { $_ -match '^\s*adapter ' }) -join ' '
        if (!$adapter) { throw 'Missing adapter evidence' }
        if ($Composition -and ($adapter -notmatch '1414:008c' -or
            $out.Result -notmatch 'Surface: windows=0 frames=[1-9][0-9]* ')) {
            throw 'No verified WARP surface without a window'
        }
        Write-Host "$Tag $adapter"
        return $adapter
    } finally { $p.Dispose() }
}
$baseline = Invoke-SharedProbe $normal 'before'
$process = Start-Process -FilePath $setup -WorkingDirectory $isolated -WindowStyle Hidden -PassThru -Wait `
    -ArgumentList @('--headless','--api','dxgi',('"' + "$isolated\$name" + '"')) `
    -RedirectStandardOutput "$folder/setup-out.txt" -RedirectStandardError "$folder/setup-err.txt"
if ($process.ExitCode -or (Get-FileHash "$isolated/dxgi.dll").Hash -ne (Get-FileHash "$renderer/ReShade64.dll").Hash) {
    throw 'Renderer setup failed'
}
$null = Invoke-SharedProbe $isolated 'windowless' -Composition
$after = Invoke-SharedProbe $normal 'after'
if ($after -cne $baseline -or (Get-ChildItem $normal -Force | Where-Object Name -ne $name) -or
    (Get-Item "$normal/$name").LinkType -ne 'HardLink' -or (Get-FileHash "$normal/$name").Hash -ne $hash) {
    throw 'Normal launch changed'
}
Write-Host 'One shared executable. Baseline and normal replay match. No renderer files in normal directory.'
