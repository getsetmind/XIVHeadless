#requires -Version 7
param([Parameter(Mandatory)][string]$Payload, [Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
$payload = (Resolve-Path -LiteralPath $Payload).Path
$surface = Join-Path $payload 'App/artifacts/SurfaceTrial'
# Keep the three publish outputs complete for inspection and local tests.
# Only the embedded archive stores identical runtime DLLs once.
$links = [Collections.Generic.List[string]]::new()
$zip = [IO.Compression.ZipFile]::Open($Output, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in Get-ChildItem -LiteralPath $payload -File -Recurse) {
        $name = [IO.Path]::GetRelativePath($payload, $file.FullName).Replace('\','/')
        if ($name -cmatch '^App/artifacts/SurfaceTrial/(Compact|Preview)/([^/]+\.dll)$') {
            $component = $Matches[1]
            $canonical = Join-Path "$surface/Observer" $file.Name
            if ((Test-Path -LiteralPath $canonical -PathType Leaf) -and
                (Get-FileHash -LiteralPath $canonical).Hash -ceq (Get-FileHash -LiteralPath $file.FullName).Hash) {
                $links.Add("$component/$($file.Name)")
                continue
            }
        }
        $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $name, [IO.Compression.CompressionLevel]::Optimal)
    }
    $writer = [IO.StreamWriter]::new($zip.CreateEntry('runtime-files.txt').Open())
    try { foreach ($link in $links) {$writer.WriteLine($link)} } finally {$writer.Dispose()}
} finally { $zip.Dispose() }
Write-Host "Stored $($links.Count) duplicate runtime DLLs as references."
