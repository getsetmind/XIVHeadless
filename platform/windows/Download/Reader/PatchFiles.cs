// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using XIVHeadless.Compact;
using XIVLauncher.Common.Game.Patch;
using XIVLauncher.Common.Patching.IndexedZiPatch;
using XIVLauncher.Common.Patching.ZiPatch;

// The boot client is independent of the game archives. Only the small files
// needed by New-Trial are materialized in Client/game before the copy.
internal sealed class PatchFiles : IAssetSource, IDisposable
{
    private static readonly string[] ClientFiles =
        ["ffxiv_dx11.exe", "ffxivgame.bck", "ffxivgame.ver", "fileinfo.fiin", "bink2w32.dll",
         "bink2w64.dll", "nvngx_dlss.dll", "XInputXIV3.dll", "XInputXIV9.dll"];
    private sealed record Catalog(string Input, string Index);
    private readonly Dictionary<string, Func<Stream>> entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Stream> handles = [];
    private readonly StoredPatch[] patches;
    private readonly string workspace;
    private readonly string input;
    private readonly string catalog;
    private readonly string indexFile;

    public string Root { get; }
    public string Identity => Root + "|" + input;

    public PatchFiles(string game)
    {
        var dir = new DirectoryInfo(game);
        if (dir.Name != "game" || dir.Parent?.Name != "Client" || dir.Parent.Parent == null)
            throw new InvalidDataException("Expected the isolated Client/game folder.");
        Root = dir.FullName;
        AssetSet.EnsureLocalParents(Root);
        workspace = dir.Parent.Parent.FullName;
        var manifest = Path.Combine(workspace, "patches.json");
        AssetSet.EnsureLocal(new FileInfo(manifest));
        byte[] bytes = File.ReadAllBytes(manifest);
        input = Convert.ToHexString(SHA256.HashData(bytes));
        patches = JsonSerializer.Deserialize<StoredPatch[]>(bytes) ?? throw new InvalidDataException("Missing patches.");
        if (!patches.Any(x => x.Expansion == 0) || patches.Any(x => x.Expansion is < 0 or > 6) ||
            patches.DistinctBy(x => x.Path, StringComparer.OrdinalIgnoreCase).Count() != patches.Length)
            throw new InvalidDataException("Missing base game or duplicate patch.");
        catalog = Path.Combine(workspace, "catalog.json");
        indexFile = Path.Combine(workspace, "catalog.bin");
    }

    private List<Stream> OpenPatches(IGrouping<int, StoredPatch> group)
    {
        List<Stream> sources = [];
        foreach (var patch in group)
        {
            var path = SafeName(patch.Path);
            if (!path.StartsWith(@"game\", StringComparison.OrdinalIgnoreCase) ||
                !path.EndsWith(".patch", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid patch path.");
            var file = new FileInfo(Path.Combine(workspace, "Patches", path));
            AssetSet.EnsureLocalParents(file.DirectoryName!);
            AssetSet.EnsureLocal(file);
            // Hold the read lock from validation through the final asset copy.
            var stream = AssetSet.OpenSource(file.FullName);
            handles.Add(stream);
            if (!PatchManager.VerifyStoredPatch(patch, file))
                throw new InvalidDataException($"Patch changed: {file.Name}");
            sources.Add(stream);
        }
        if (sources.Count > IndexedZiPatchPartLocator.SourceIndexUnavailable)
            throw new InvalidDataException("Too many patches for the launcher index.");
        return sources;
    }

    public async Task Prepare()
    {
        if (File.Exists(catalog))
        {
            OpenPrepared();
            return;
        }
        var draft = indexFile + "." + Guid.NewGuid().ToString("N");
        try
        {
            await WriteIndex(draft);
            WriteClient();
            if (File.Exists(indexFile)) AssetSet.EnsureLocal(new FileInfo(indexFile));
            File.Move(draft, indexFile, overwrite: true);
        }
        finally { File.Delete(draft); }
        using var file = AssetSet.OpenSource(indexFile);
        CopyWorkspace.Publish(catalog, new Catalog(input, Convert.ToHexString(SHA256.HashData(file))));
    }

    private async Task WriteIndex(string draft)
    {
        using (var output = new BinaryWriter(File.Open(draft, FileMode.CreateNew, FileAccess.Write, FileShare.None)))
        {
            foreach (var group in patches.GroupBy(p => p.Expansion))
            {
                var sources = OpenPatches(group);
                var index = new IndexedZiPatchIndex(group.Key);
                foreach (var patch in group)
                {
                    Console.WriteLine($"Index {patch.Expansion}: {patch.Version}");
                    var path = Path.Combine(workspace, "Patches", patch.Path);
                    using var zip = new ZiPatchFile(AssetSet.OpenSource(path));
                    await index.ApplyZiPatch(Path.GetFileName(patch.Path), zip);
                }
                await index.CalculateCrc32(sources);
                index.WriteTo(output);
                Register(group, index, sources);
            }
        }
    }

    public void OpenPrepared()
    {
        AssetSet.EnsureLocal(new FileInfo(catalog));
        AssetSet.EnsureLocal(new FileInfo(indexFile));
        var stamp = JsonSerializer.Deserialize<Catalog>(File.ReadAllBytes(catalog));
        using var stream = AssetSet.OpenSource(indexFile);
        if (stamp?.Input != input || Convert.ToHexString(SHA256.HashData(stream)) != stamp.Index)
            throw new InvalidDataException("The patch catalog has changed.");
        stream.Position = 0;
        using var reader = new BinaryReader(stream);
        foreach (var group in patches.GroupBy(x => x.Expansion))
        {
            var index = new IndexedZiPatchIndex(reader, disposeReader: false);
            Register(group, index, OpenPatches(group));
        }
        if (stream.Position != stream.Length) throw new InvalidDataException("Unexpected patch catalog data.");
        WriteClient();
    }

    private static string SafeName(string path)
    {
        path = path.Replace('/', '\\');
        if (Path.IsPathRooted(path) || path.Split('\\').Any(x => x is "" or "." or ".." ||
            x.EndsWith('.') || x.EndsWith(' ') || x.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new InvalidDataException("Unexpected game data path.");
        return path;
    }

    private void Register(IGrouping<int, StoredPatch> group, IndexedZiPatchIndex index, List<Stream> sources)
    {
        if (index.ExpacVersion != group.Key ||
            !index.Sources.SequenceEqual(group.Select(p => Path.GetFileName(p.Path))))
            throw new InvalidDataException("Patch order mismatch.");
        foreach (var file in index.Targets)
        {
            var path = SafeName(file.RelativePath);
            if (!IsAsset(path) && !ClientFiles.Contains(path, StringComparer.OrdinalIgnoreCase)) continue;
            if (path.Equals(index.VersionFileVer.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase) ||
                path.Equals(index.VersionFileBck.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase)) continue;
            entries.Add(path, () => file.ToStream(sources, disposeStreams: false));
        }
        var version = group.Last().Version;
        if (!Regex.IsMatch(version, @"^\d{4}\.\d{2}\.\d{2}\.\d{4}\.\d{4}\z"))
            throw new InvalidDataException("Unexpected game version.");
        byte[] data = Encoding.ASCII.GetBytes(version);
        foreach (var path in new[] { index.VersionFileVer, index.VersionFileBck })
            entries.Add(SafeName(path), () => new MemoryStream(data, writable: false));
    }

    private void WriteClient()
    {
        if (!entries.ContainsKey("ffxiv_dx11.exe") || !entries.Keys.Any(x => x.StartsWith(@"sqpack\ffxiv\", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("A complete base game patch chain is required.");
        foreach (var file in ClientFiles.Where(entries.ContainsKey))
        {
            using var src = Open(file);
            var path = Path.Combine(Root, file);
            if (File.Exists(path))
            {
                AssetSet.EnsureLocal(new FileInfo(path));
                using var existing = AssetSet.OpenSource(path);
                if (!SHA256.HashData(existing).AsSpan().SequenceEqual(SHA256.HashData(src)))
                    throw new InvalidDataException($"Changed bootstrap file: {file}");
                continue;
            }
            var draft = path + "." + Guid.NewGuid().ToString("N");
            using (var dst = File.Open(draft, FileMode.CreateNew, FileAccess.Write, FileShare.None)) src.CopyTo(dst);
            File.Move(draft, path);
        }
    }

    private static bool IsAsset(string path) => path.StartsWith(@"sqpack\", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(@"movie\", StringComparison.OrdinalIgnoreCase);

    public IEnumerable<AssetFile> Inventory()
    {
        foreach (var key in entries.Keys.Where(IsAsset).Order(StringComparer.OrdinalIgnoreCase))
        {
            using var file = Open(key);
            yield return new(key, file.Length, 0);
        }
    }

    public Stream Open(string relative) => entries.TryGetValue(relative, out var open)
        ? open() : throw new InvalidDataException($"Missing patch target: {relative}");

    // For a virtual input the reference size is logical. No full install exists.
    public long Allocation(Asset item) => item.Length;
    public void Check(Asset item) { } // Files stay locked and indexed reads verify each chunk.
    public void Dispose()
    {
        foreach (var file in handles) file.Dispose();
    }
}
