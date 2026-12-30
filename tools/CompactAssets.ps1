#requires -Version 7
function Assert-CompactLocation([string]$Trial) {
    # Check before creating boot or game files. A parent junction can point
    # back into a normal installation even if the supplied paths look distinct.
    for ($dir = [IO.DirectoryInfo]::new([IO.Path]::GetFullPath($Trial)); $dir; $dir = $dir.Parent) {
        if ($dir.Exists -and ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Compact trials require a destination without directory links.'
        }
    }
}

function Assert-CompactResume([string]$Trial) {
    Assert-CompactLocation $Trial
    if ((Test-Path -LiteralPath "$Trial/trial.json") -or !(Test-Path -LiteralPath "$Trial/compact-progress.json" -PathType Leaf)) {
        throw 'Resume requires an incomplete compact trial with compact-progress.json and no trial.json.'
    }
    foreach ($relative in 'compact-progress.json','Client','Client/game','Client/game/ffxiv_dx11.exe',
        'Client/game/ffxivgame.ver','Client/game/dxgi.dll','Profile','Profile/launcherConfigV3.json',
        'Profile/dalamudConfig.json','display-mode.txt') {
        $item = Get-Item -LiteralPath (Join-Path $Trial $relative) -Force -ErrorAction Stop
        if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Unexpected link in the partial trial.'
        }
    }
    if ((Get-Content -LiteralPath "$Trial/display-mode.txt" -Raw).Trim() -cne 'fixed') {
        throw 'Expected fixed mode in the partial trial.'
    }
}

function Assert-CompactAssets([string]$Trial, [string]$Stamp, [string]$Version, [string]$ClientSHA256) {
    Assert-CompactLocation $Trial
    $game = Join-Path $Trial 'Client/game'
    $file = Join-Path $Trial 'compact-assets.json'
    foreach ($path in "$Trial/Client",$game,$file,"$game/ffxivgame.ver","$game/ffxiv_dx11.exe") {
        $item = Get-Item -LiteralPath $path -Force -ErrorAction Stop
        if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Compact trials require an independent client.'
        }
    }
    if (!$ClientSHA256 -or (Get-FileHash -LiteralPath "$game/ffxiv_dx11.exe").Hash -cne $ClientSHA256) {
        throw 'Compact client changed. Create a fresh trial.'
    }
    if (!$Stamp -or (Get-FileHash -LiteralPath $file).Hash -cne $Stamp) {
        throw 'Missing or changed compact asset manifest. Create a fresh trial.'
    }
    $info = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    if ($info.Schema -ne 1 -or $info.MaxEdge -ne 64 -or !$Version -or $info.Version -cne $Version -or
        $info.Textures -le 0 -or $info.OnDisk -le 0 -or $info.OnDisk -ge $info.SourceOnDisk) {
        throw 'Incomplete or incompatible compact asset set.'
    }
    if ((Get-Content -LiteralPath "$game/ffxivgame.ver" -Raw).Trim() -cne $Version) {
        throw 'Compact assets do not match this game version.'
    }
    $files = @{}
    $queue = [Collections.Generic.Queue[string]]::new()
    foreach ($folder in 'sqpack','movie') { $queue.Enqueue((Join-Path $game $folder)) }
    while ($queue.Count) {
        $dir = Get-Item -LiteralPath $queue.Dequeue() -Force -ErrorAction Stop
        if (!$dir.PSIsContainer -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Compact trials require independent asset folders.'
        }
        foreach ($item in (Get-ChildItem -LiteralPath $dir.FullName -Force -ErrorAction Stop)) {
            if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Unexpected link inside compact assets.'
            }
            if ($item.PSIsContainer) { $queue.Enqueue($item.FullName) }
            else { $files.Add([IO.Path]::GetRelativePath($game, $item.FullName), $item) }
        }
    }
    [long]$textures = 0
    [long]$onDisk = 0
    foreach ($stampFile in $info.Files) {
        $item = $files[$stampFile.Path]
        if (!$item -or $item.Length -ne $stampFile.Bytes -or $item.LastWriteTimeUtc.Ticks -ne $stampFile.ModifiedUtc) {
            throw "Compact data file missing or changed: $($stampFile.Path)"
        }
        $files.Remove($stampFile.Path)
        $textures += $stampFile.Textures
        $onDisk += $stampFile.OnDisk
    }
    if ($textures -ne $info.Textures -or $onDisk -ne $info.OnDisk) {throw 'Incomplete or incompatible compact asset set.'}
    if ($files.Count) {throw 'Unexpected files in compact assets. Create a new trial.'}
}
