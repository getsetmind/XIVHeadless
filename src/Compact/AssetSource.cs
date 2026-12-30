namespace XIVHeadless.Compact;

// A patch index can present the same seekable files as a directory, without
// writing the full-size game to disk first.
internal sealed record AssetFile(string Name, long Length, long Modified);

internal interface IAssetSource
{
    string Root { get; }
    string Identity { get; }
    IEnumerable<AssetFile> Inventory();
    Stream Open(string relative);
    long Allocation(Asset item);
    void Check(Asset item);
}

internal sealed class InstalledGame(string path) : IAssetSource
{
    public string Root { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    public string Identity => Root;

    public IEnumerable<AssetFile> Inventory() => AssetSet.Files(Root).Select(file =>
        new AssetFile(Path.GetRelativePath(Root, file.FullName), file.Length, file.LastWriteTimeUtc.Ticks));

    public Stream Open(string relative)
    {
        var file = new FileInfo(Path.Combine(Root, relative));
        AssetSet.EnsureLocal(file);
        return AssetSet.OpenSource(file.FullName);
    }

    public long Allocation(Asset item) => Ntfs.Allocation(Path.Combine(Root, item.Relative));

    public void Check(Asset item)
    {
        var file = new FileInfo(Path.Combine(Root, item.Relative));
        AssetSet.EnsureLocal(file);
        if (file.Length != item.Length || file.LastWriteTimeUtc.Ticks != item.Modified)
            throw new IOException($"Source changed during the build: {item.Relative}");
    }
}
