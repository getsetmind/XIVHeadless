using System.Text.Json;
using XIVHeadless.Compact;

// Read headers from the categories the builder deliberately leaves intact.
// Potentially removable bytes in the archive are not physical NTFS savings.
internal static class PackSurvey
{
    internal static void Run(string source)
    {
        string version = File.ReadAllText(Path.Combine(source, "ffxivgame.ver")).Trim();
        var files = AssetSet.Files(source)
            .Where(f => Path.GetRelativePath(source, f.FullName).StartsWith("sqpack" + Path.DirectorySeparatorChar) &&
                Archive.IsDataFile(f.Name) && !Archive.IsCandidate(f.Name))
            .ToList();
        var results = new List<object>();
        foreach (var family in files.GroupBy(f => f.Name[..2].ToLowerInvariant()).OrderBy(g => g.Key))
        {
            long indexed = 0, textures = 0, packed = 0;
            foreach (var pack in family.GroupBy(f => Path.ChangeExtension(f.FullName, "index")))
            {
                var addresses = PackIndex.Read(pack.Key);
                foreach (var file in pack)
                {
                    using var input = AssetSet.OpenSource(file.FullName);
                    var offsets = addresses[file.Name[^1] - '0'];
                    indexed += offsets.LongLength;
                    foreach (var change in Archive.ReadChanges(input, offsets, 64))
                    {
                        textures++;
                        packed += change.Image.OriginalSize - change.Image.PackedSize;
                    }
                }
            }
            results.Add(new { Family = family.Key, DataFiles = family.Count(), IndexedEntries = indexed,
                EligibleTextures = textures, RemovablePackedBytes = packed });
        }
        foreach (var file in files)
        {
            var now = new FileInfo(file.FullName);
            if (!now.Exists || now.Length != file.Length || now.LastWriteTimeUtc != file.LastWriteTimeUtc)
                throw new IOException("Source changed while reading headers.");
        }
        if (File.ReadAllText(Path.Combine(source, "ffxivgame.ver")).Trim() != version)
            throw new IOException("Game updated while reading headers.");
        Console.WriteLine(JsonSerializer.Serialize(new { Version = version, MaxEdge = 64, Groups = results },
            new JsonSerializerOptions { WriteIndented = true }));
    }
}
