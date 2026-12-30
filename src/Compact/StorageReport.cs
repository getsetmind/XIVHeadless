namespace XIVHeadless.Compact;

// A saved manifest is sufficient. Do not resolve its paths or probe the
// current game: it may have been updated or removed since the measurement.
internal sealed record StorageReport(string Version, int Files, long LogicalBytes, long SourceOnDiskAtBuild,
    long CompactOnDiskAtBuild, long OnDiskWithoutTextureChanges, PackUsage[] Groups)
{
    public static StorageReport Read(string path)
    {
        var manifest = CompactManifest.Read(path);
        var groups = manifest.Files.GroupBy(file => Family(file.Path))
            .Select(group => new PackUsage(group.Key, group.Count(), group.Sum(f => f.Textures),
                group.Sum(f => f.Bytes), group.Sum(f => f.OnDisk)))
            .OrderByDescending(group => group.OnDisk)
            .ThenBy(group => group.Name, StringComparer.Ordinal)
            .ToArray();
        return new(manifest.Version, manifest.Files.Length, manifest.SourceBytes, manifest.SourceOnDisk,
            manifest.OnDisk, manifest.Files.Where(f => f.Textures == 0).Sum(f => f.OnDisk), groups);
    }

    static string Family(string relative)
    {
        string[] parts = relative.Replace('\\', '/').Split('/');
        if (parts.Length < 2 || parts.Any(p => p is "" or "." or ".." || p.Contains(':')))
            throw new InvalidDataException("Expected a relative asset name.");
        if (parts[0].Equals("movie", StringComparison.OrdinalIgnoreCase)) return "movie";
        if (!parts[0].Equals("sqpack", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unknown asset directory.");
        string name = parts[^1];
        if (name.Length > 13 && name.AsSpan(6).StartsWith(".win32.", StringComparison.OrdinalIgnoreCase) &&
            name.AsSpan(0, 6).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0)
            return "sqpack/" + name[..2].ToLowerInvariant();
        return "sqpack/other";
    }
}

internal sealed record PackUsage(string Name, int Files, int Textures, long LogicalBytes, long OnDisk);
