namespace XIVHeadless.Compact;

internal sealed record Asset(string Relative, long Length, long Modified, List<Change> Changes)
{
    public long PackedRemoved => Changes.Sum(c => (long)c.Image.OriginalSize - c.Image.PackedSize);
    // NTFS can leave partially occupied 64 KiB units allocated. Count only
    // whole units entirely inside a discarded interval in the preflight.
    public long WholeUnits => Changes.Sum(c =>
    {
        long from = c.Address + c.Image.PackedSize, to = c.Address + c.Image.OriginalSize;
        return Math.Max(0, (to & ~65535L) - ((from + 65535) & ~65535L));
    });
}

internal static class AssetSet
{
    public static IEnumerable<FileInfo> Files(string root)
    {
        foreach (var dir in new[] { "sqpack", "movie" })
            foreach (var file in Walk(new DirectoryInfo(Path.Combine(root, dir))))
                yield return file;

        static IEnumerable<FileInfo> Walk(DirectoryInfo root)
        {
            EnsureLocal(root);
            foreach (var entry in root.EnumerateFileSystemInfos().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (entry is DirectoryInfo sub)
                    foreach (var child in Walk(sub)) yield return child;
                else
                {
                    EnsureLocal(entry);
                    yield return (FileInfo)entry;
                }
            }
        }
    }

    public static void EnsureLocal(FileSystemInfo entry)
    {
        if (!entry.Exists || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException($"Expected an existing path without links: {entry.FullName}");
    }

    public static void EnsureLocalParents(string directory)
    {
        for (var current = new DirectoryInfo(directory); current != null; current = current.Parent)
            EnsureLocal(current);
    }

    // Validate each existing ancestor before creating a child. In particular,
    // never create a directory through a junction left in a partial trial.
    public static void CreateDirectory(string parent, string relative)
    {
        EnsureLocalParents(parent);
        foreach (var name in relative.Split(Path.DirectorySeparatorChar))
        {
            if (name is "" or "." or ".." || Path.IsPathRooted(name))
                throw new IOException("Invalid relative directory.");
            parent = Path.Combine(parent, name);
            var dir = new DirectoryInfo(parent);
            if (!dir.Exists) dir.Create();
            EnsureLocal(dir);
        }
    }

    public static List<Asset> Plan(string root, int edge) => Plan(new InstalledGame(root), edge);

    public static List<Asset> Plan(IAssetSource source, int edge)
    {
        List<Asset> result = [];
        long[][]? tables = null;
        string? previous = null;
        foreach (var file in source.Inventory())
        {
            var relative = file.Name;
            var name = Path.GetFileName(relative);
            List<Change> changes = [];
            if (relative.StartsWith("sqpack" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Archive.IsCandidate(name))
            {
                string index = Path.ChangeExtension(relative, "index");
                if (index != previous)
                {
                    tables = PackIndex.Read(index, source.Open);
                    previous = index;
                }
                using var input = source.Open(relative);
                changes.AddRange(Archive.ReadChanges(input, tables![name[^1] - '0'], edge));
                Console.WriteLine($"Scan {relative}: {changes.Count:N0} textures, {changes.Sum(c => (long)c.Image.Dropped):N0} high mip levels");
            }
            result.Add(new(relative, file.Length, file.Modified, changes));
        }
        if (!result.Any(r => r.Changes.Count != 0))
            throw new InvalidDataException("No compatible textures. Check the source directory and version.");
        foreach (var item in result) source.Check(item);
        return result;
    }

    internal static FileStream OpenSource(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.RandomAccess);
}
