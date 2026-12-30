using System.Security.Cryptography;
using System.Text.Json;

namespace XIVHeadless.Compact;

// Only the original source and this trial determine file names. The marker
// stores the inventory fingerprint and a nonce, never a list of paths to write.
internal sealed class CopyWorkspace : IDisposable
{
    internal const string Marker = "compact-progress.json";
    sealed record Progress(Guid Id, string Fingerprint);

    readonly FileStream lease;
    readonly Progress progress;
    readonly string trial;
    readonly string partial;

    CopyWorkspace(string trial, FileStream lease, Progress progress)
    {
        this.trial = trial;
        this.lease = lease;
        this.progress = progress;
        partial = Path.Combine(trial, $".compact-{progress.Id:N}.part");
    }

    public static CopyWorkspace Open(IAssetSource source, string trial, int edge, string version, bool resume)
    {
        var marker = Path.Combine(trial, Marker);
        var key = Fingerprint(source, trial, edge, version);
        if (!resume) Publish(marker, new Progress(Guid.NewGuid(), key));
        AssetSet.EnsureLocal(new FileInfo(marker));
        // A crash releases this lock without requiring stale-lock cleanup.
        var lease = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.None);
        try
        {
            Ntfs.EnsureIndependent(lease);
            var progress = JsonSerializer.Deserialize<Progress>(lease);
            if (progress == null || progress.Id == Guid.Empty || progress.Fingerprint != key)
                throw new IOException("Source, trial or copy settings changed. Use a new trial.");
            return new(trial, lease, progress);
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    public void CheckSource(IAssetSource source, int edge, string version)
    {
        if (Fingerprint(source, trial, edge, version) != progress.Fingerprint)
            throw new IOException("The source inventory changed during the build.");
    }

    static string Fingerprint(IAssetSource input, string trial, int edge, string version)
    {
        var source = input.Identity;
        var inventory = input.Inventory();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { Schema = 1, source, trial, edge, version, inventory });
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    public void DiscardPartial()
    {
        if (!Path.Exists(partial)) return;
        AssetSet.EnsureLocal(new FileInfo(partial));
        using (var file = File.Open(partial, FileMode.Open, FileAccess.Read, FileShare.None))
            Ntfs.EnsureIndependent(file);
        File.Delete(partial);
    }

    public void Copy(IAssetSource source, string target, Asset item)
    {
        var path = Path.Combine(target, item.Relative);
        AssetSet.CreateDirectory(target, Path.GetDirectoryName(item.Relative)!);
        using var input = source.Open(item.Relative);
        CompactCopy.WriteAsset(input, partial, item);
        source.Check(item);
        if (new FileInfo(partial).Length != item.Length)
            throw new IOException($"Length mismatch: {item.Relative}");
        // Only complete files appear inside movie or sqpack. Never replace one.
        File.Move(partial, path);
    }

    public static void Publish<T>(string path, T value)
    {
        string draft = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using (var file = new FileStream(draft, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, value, new JsonSerializerOptions { WriteIndented = true });
            file.Flush(true);
        }
        File.Move(draft, path);
    }

    public void Dispose() => lease.Dispose();
}
