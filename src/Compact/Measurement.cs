namespace XIVHeadless.Compact;

internal sealed record Measurement(string Version, int Files, int PacksWithReducedTextures, int Textures,
    long LogicalBytes, long SourceOnDiskAtBuild, long CompactOnDiskAtBuild, long CurrentOnDisk)
{
    public long SavedBytes => SourceOnDiskAtBuild - CurrentOnDisk;
    public double SavedPercent => Math.Round(100d * SavedBytes / SourceOnDiskAtBuild, 2);

    public static Measurement Read(string trial)
    {
        var game = Path.Combine(Path.GetFullPath(trial), "Client", "game");
        var recorded = CompactManifest.Read(Path.Combine(trial, CompactCopy.ManifestName));
        if (recorded.Version != File.ReadAllText(Path.Combine(game, "ffxivgame.ver")).Trim())
            throw new InvalidDataException("Expected a compact trial with a matching version.");

        // Enumerate the actual installation. Do not use paths from the
        // manifest for disk access, or assume a transferred file stayed sparse.
        var files = AssetSet.Files(game).ToDictionary(file => Path.GetRelativePath(game, file.FullName),
            StringComparer.OrdinalIgnoreCase);
        long current = 0;
        foreach (var stamp in recorded.Files)
        {
            if (!files.Remove(stamp.Path, out var file) || file.Length != stamp.Bytes)
                throw new InvalidDataException($"Missing, duplicated or resized file: {stamp.Path}");
            current += Ntfs.Allocation(file.FullName);
        }
        if (files.Count != 0)
            throw new InvalidDataException("Unexpected compact asset inventory.");
        return new(recorded.Version, recorded.Files.Length, recorded.Files.Count(s => s.Textures > 0),
            recorded.Textures, recorded.SourceBytes, recorded.SourceOnDisk, recorded.OnDisk, current);
    }
}
