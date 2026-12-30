using System.Text.Json;

namespace XIVHeadless.Compact;

internal sealed record FileStamp(string Path, long Bytes, long ModifiedUtc, long OnDisk, int Textures);

internal sealed record CompactManifest(int Schema, int MaxEdge, string Version, long SourceBytes, long SourceOnDisk,
    long PackedRemoved, long TextureRawBefore, long TextureRawAfter, FileStamp[] Files)
{
    public int Textures => Files.Sum(file => file.Textures);
    public long OnDisk => Files.Sum(file => file.OnDisk);

    public static CompactManifest Read(string path)
    {
        AssetSet.EnsureLocal(new FileInfo(path));
        using var input = AssetSet.OpenSource(path);
        var manifest = JsonSerializer.Deserialize<CompactManifest>(input);
        if (manifest is not { Schema: 1, MaxEdge: 64, SourceOnDisk: > 0, Files.Length: > 0 } ||
            string.IsNullOrWhiteSpace(manifest.Version) ||
            manifest.Files.Any(file => file == null || string.IsNullOrWhiteSpace(file.Path) ||
                file.Bytes < 0 || file.OnDisk < 0 || file.Textures < 0) ||
            manifest.Files.DistinctBy(f => f.Path.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase).Count() != manifest.Files.Length ||
            manifest.Files.Sum(file => file.Bytes) != manifest.SourceBytes || manifest.Textures <= 0 ||
            manifest.OnDisk <= 0 || manifest.OnDisk >= manifest.SourceOnDisk)
            throw new InvalidDataException("Invalid compact asset manifest.");
        return manifest;
    }

    public void Publish(string trial, bool finalizing)
    {
        var path = Path.Combine(trial, CompactCopy.ManifestName);
        if (!finalizing)
        {
            CopyWorkspace.Publish(path, this);
            return;
        }

        // The first invocation may have finished writing the manifest just
        // before the wrapper was interrupted. Do not rewrite it on retry.
        var previous = Read(path);
        if (previous with { Files = Files } != this || !Files.SequenceEqual(previous.Files))
            throw new InvalidDataException("The completed copy no longer matches its manifest.");
    }
}
