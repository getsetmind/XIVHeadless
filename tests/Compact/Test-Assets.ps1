#requires -Version 7
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../../tools/CompactAssets.ps1"

$fixture = [IO.Directory]::CreateTempSubdirectory('xh-compact-').FullName
$game = Join-Path $fixture 'Client/game'
$pack = Join-Path $game 'sqpack/ffxiv'
$movie = Join-Path $game 'movie'
$manifest = Join-Path $fixture 'compact-assets.json'
$exe = Join-Path $game 'ffxiv_dx11.exe'
$data = Join-Path $pack '010000.win32.dat0'
$extra = Join-Path $pack 'extra'
$version = Join-Path $game 'ffxivgame.ver'
function Assert-Rejected([string]$Reason, [string]$Expected) {
    try { Assert-CompactAssets @params }
    catch {
        if ($_.Exception.Message -notlike "*$Expected*") { throw }
        return
    }
    throw "Accepted $Reason"
}
try {
    $null = [IO.Directory]::CreateDirectory($pack)
    $null = [IO.Directory]::CreateDirectory($movie)
    [IO.File]::WriteAllText($exe, 'test client')
    [IO.File]::WriteAllText($version, 'test')
    [IO.File]::WriteAllText($data, 'data')
    $file = Get-Item -LiteralPath $data
    $info = @{
        Schema=1; MaxEdge=64; Version='test'; Textures=1; OnDisk=3; SourceOnDisk=4
        Files=@(@{Path=[IO.Path]::GetRelativePath($game,$data); Bytes=$file.Length; ModifiedUtc=$file.LastWriteTimeUtc.Ticks; Textures=1; OnDisk=3})
    }
    $info | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifest
    $params = @{
        Trial=$fixture; Stamp=(Get-FileHash -LiteralPath $manifest).Hash; Version='test'
        ClientSHA256=(Get-FileHash -LiteralPath $exe).Hash
    }
    Assert-CompactAssets @params
    [IO.File]::WriteAllText($extra, 'unexpected')
    Assert-Rejected 'unlisted file' 'Unexpected files'
    [IO.File]::Delete($extra)
    [IO.File]::WriteAllText($version, 'new version')
    Assert-Rejected 'different client version' 'do not match'
    [IO.File]::WriteAllText($version, 'test')
    if ($IsWindows) {
        $null = New-Item -ItemType HardLink -Path $extra -Target $data
        try { Assert-Rejected 'shared file' 'Unexpected link' }
        finally { [IO.File]::Delete($extra) }
        $null = New-Item -ItemType Junction -Path $extra -Target $movie
        try {
            Assert-Rejected 'shared directory' 'Unexpected link'
            try {
                Assert-CompactLocation "$extra/new/child"
                throw 'Accepted destination beneath a junction'
            } catch {
                if ($_.Exception.Message -notlike '*without directory links*') { throw }
            }
        } finally { [IO.Directory]::Delete($extra) }
        if (!(Test-Path -LiteralPath $movie -PathType Container)) {throw 'Lost target of test link'}
    }
    [IO.File]::SetLastWriteTimeUtc($data, $file.LastWriteTimeUtc.AddSeconds(-5))
    Assert-Rejected 'different write time' 'missing or changed'
    [IO.File]::AppendAllText($data, 'modified')
    [IO.File]::SetLastWriteTimeUtc($data, $file.LastWriteTimeUtc)
    Assert-Rejected 'different length' 'missing or changed'
    [IO.File]::Delete($data)
    Assert-Rejected 'missing file' 'missing or changed'
    [IO.File]::AppendAllText($manifest, ' ')
    Assert-Rejected 'modified manifest' 'changed compact asset manifest'
    [IO.File]::AppendAllText($exe, ' ')
    Assert-Rejected 'modified client' 'Compact client changed'
    Write-Host 'Compact preflight checks passed.'
} finally {
    foreach ($path in $extra,$data,$version,$exe,$manifest) { [IO.File]::Delete($path) }
    foreach ($path in $pack,"$game/sqpack",$movie,$game,"$fixture/Client",$fixture) { [IO.Directory]::Delete($path) }
}
