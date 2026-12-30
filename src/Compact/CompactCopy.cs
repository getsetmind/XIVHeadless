namespace XIVHeadless.Compact;

internal static class CompactCopy
{
    const long Headroom = 8L << 30;
    internal const string ManifestName = "compact-assets.json";
    static string VersionOf(string game) => File.ReadAllText(Path.Combine(game, "ffxivgame.ver")).Trim();

    static string Destination(string source, string trial, bool resume)
    {
        string target = Path.Combine(trial, "Client", "game");
        AssetSet.EnsureLocalParents(source);
        AssetSet.EnsureLocalParents(target);
        if (Inside(source, trial) || Inside(trial, source))
            throw new IOException("Use a trial outside the original game.");
        foreach (var name in new[] { "ffxiv_dx11.exe", "dxgi.dll", "ffxivgame.ver" })
            AssetSet.EnsureLocal(new FileInfo(Path.Combine(target, name)));
        AssetSet.EnsureLocal(new FileInfo(Path.Combine(source, "ffxivgame.ver")));
        if (Path.Exists(Path.Combine(trial, "trial.json")))
            throw new IOException("A published trial cannot be changed.");
        if (resume != Path.Exists(Path.Combine(trial, CopyWorkspace.Marker)))
            throw new IOException("Use resume only for an interrupted compact build.");
        if (!resume && (Path.Exists(Path.Combine(trial, ManifestName)) ||
            Path.Exists(Path.Combine(target, "movie")) || Path.Exists(Path.Combine(target, "sqpack"))))
            throw new IOException("Expected a newly prepared trial without existing asset directories.");
        return target;

        static bool Inside(string parent, string child)
        {
            var path = Path.GetRelativePath(parent, child);
            return !Path.IsPathRooted(path) && path.Split(Path.DirectorySeparatorChar)[0] != "..";
        }
    }

    // Large packs also contain compressible padding between entries. Preserve
    // their bytes, including index files. Movies and small files are copied as-is.
    internal static bool CompressPack(string relative, long length) =>
        length >= 1024 * 1024 && relative.StartsWith("sqpack" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    internal static void WriteAsset(Stream input, string path, Asset item)
    {
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536);
        if (item.Changes.Count == 0 && !CompressPack(item.Relative, item.Length))
        {
            input.CopyTo(output);
            output.Flush(true);
            return;
        }
        Archive.Write(input, output, item.Changes);
    }

    public static void Build(string source, string trial, int edge, bool resume = false) =>
        Build(new InstalledGame(source), trial, edge, resume);

    public static void Build(IAssetSource source, string trial, int edge, bool resume)
    {
        trial = Path.TrimEndingDirectorySeparator(Path.GetFullPath(trial));
        var target = Destination(source.Root, trial, resume);
        string version = VersionOf(source.Root);
        if (version.Length == 0 || version != VersionOf(target)) throw new IOException("Client version mismatch.");
        var drive = new DriveInfo(Path.GetPathRoot(target)!);
        if (drive.DriveFormat != "NTFS") throw new IOException("Use an NTFS volume for the compact trial.");

        using var workspace = CopyWorkspace.Open(source, trial, edge, version, resume);
        var plan = AssetSet.Plan(source, edge).OrderByDescending(a => a.PackedRemoved).ToList();
        workspace.CheckSource(source, edge, version);
        bool finalizing = Path.Exists(Path.Combine(trial, ManifestName));
        if (!finalizing)
            foreach (var folder in new[] { "sqpack", "movie" }) AssetSet.CreateDirectory(target, folder);
        var existing = VerifyExisting(source, target, plan, finalizing);
        workspace.DiscardPartial();

        var remaining = plan.Where(item => !existing.Contains(item.Relative)).ToList();
        long estimate = remaining.Sum(item => item.Length - item.WholeUnits);
        Console.WriteLine($"Verified {existing.Count}/{plan.Count} files. Remaining estimate: {estimate / 1073741824d:F2} GiB.");
        if (remaining.Count > 0 && drive.AvailableFreeSpace < estimate + Headroom)
            throw new IOException($"Need at least {(estimate + Headroom) / 1073741824d:F2} GiB available to finish.");

        List<FileStamp> stamps = [];
        long sourceOnDisk = 0;
        foreach (var item in plan)
        {
            source.Check(item);
            sourceOnDisk += source.Allocation(item);
            bool reuse = existing.Contains(item.Relative);
            if (!reuse)
            {
                if (drive.AvailableFreeSpace < item.Length + Headroom)
                    throw new IOException("Insufficient free space for the next archive.");
                workspace.Copy(source, target, item);
            }
            var result = new FileInfo(Path.Combine(target, item.Relative));
            long onDisk = Ntfs.Allocation(result.FullName);
            stamps.Add(new(item.Relative, item.Length, result.LastWriteTimeUtc.Ticks, onDisk, item.Changes.Count));
            if (!reuse && item.Length >= 1024 * 1024)
                Console.WriteLine($"Copy {stamps.Count}/{plan.Count} {item.Relative}: {item.Length / 1048576d:F1} -> {onDisk / 1048576d:F1} MiB");
        }
        workspace.CheckSource(source, edge, version);
        if (version != VersionOf(source.Root) || version != VersionOf(target))
            throw new IOException("The client was updated during the build.");
        var manifest = new CompactManifest(1, edge, version, plan.Sum(a => a.Length), sourceOnDisk,
            plan.Sum(a => a.PackedRemoved), plan.Sum(a => a.Changes.Sum(c => (long)c.Image.OriginalRaw)),
            plan.Sum(a => a.Changes.Sum(c => (long)c.Image.ReducedRaw)), stamps.ToArray());
        if (manifest.OnDisk >= manifest.SourceOnDisk) throw new IOException("No physical space saved.");
        manifest.Publish(trial, finalizing);
        Console.WriteLine($"On disk: {sourceOnDisk / 1073741824d:F2} -> {manifest.OnDisk / 1073741824d:F2} GiB");
    }

    static HashSet<string> VerifyExisting(IAssetSource source, string target, IReadOnlyList<Asset> plan, bool finalizing)
    {
        var pending = plan.ToDictionary(item => item.Relative, StringComparer.OrdinalIgnoreCase);
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in AssetSet.Files(target))
        {
            var relative = Path.GetRelativePath(target, file.FullName);
            if (!pending.Remove(relative, out var item))
                throw new IOException($"Unexpected file in partial trial: {relative}");
            using var input = source.Open(item.Relative);
            using var output = AssetSet.OpenSource(file.FullName);
            Ntfs.EnsureIndependent(output);
            try { Archive.Verify(input, output, item.Changes); }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"Cannot reuse {relative}: {error.Message}", error);
            }
            existing.Add(item.Relative);
            Console.WriteLine($"Verified {existing.Count}/{plan.Count} {item.Relative}");
        }
        if (finalizing && pending.Count != 0)
            throw new InvalidDataException("The manifest exists but files are missing.");
        return existing;
    }
}
