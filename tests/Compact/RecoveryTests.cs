using System.Text.Json;
using XIVHeadless.Compact;

namespace XIVHeadless;

internal static class RecoveryTests
{
    // Report an oversized movie in the inventory only. The test never
    // allocates a large file or changes the free space on the host.
    sealed class OversizedSource(InstalledGame game, long size) : IAssetSource
    {
        public string Root => game.Root;
        public string Identity => game.Identity;
        public IEnumerable<AssetFile> Inventory() => game.Inventory()
            .Select(file => file.Name == Path.Combine("movie", "opaque") ? file with { Length = size } : file);
        public Stream Open(string name) => game.Open(name);
        public long Allocation(Asset item) => throw new Exception("Started copying without space.");
        public void Check(Asset item) { }
    }

    public static void Verify(string source, string previous, Action<bool, string> check)
    {
        var trial = previous + "-新版";
        var target = Path.Combine(trial, "Client", "game");
        var pack = Path.Combine("sqpack", "ffxiv", "010000.win32.dat0");
        var copy = Path.Combine(target, pack);
        var video = Path.Combine("movie", "opaque");
        var marker = Path.Combine(trial, CopyWorkspace.Marker);
        var manifest = Path.Combine(trial, CompactCopy.ManifestName);
        var published = Path.Combine(trial, "trial.json");
        var oldReport = Measurement.Read(previous);
        var oldManifest = File.ReadAllBytes(Path.Combine(previous, CompactCopy.ManifestName));

        Directory.CreateDirectory(target);
        foreach (var name in new[] { "ffxiv_dx11.exe", "ffxivgame.ver", "dxgi.dll" })
            File.Copy(Path.Combine(previous, "Client", "game", name), Path.Combine(target, name));
        void Resume() => CompactCopy.Build(source, trial, 64, resume: true);
        void Refuse(Action action, string expected, string label)
        {
            try { action(); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                check(ex.Message.Contains(expected, StringComparison.OrdinalIgnoreCase), $"{label}: {ex.Message}");
                return;
            }
            throw new Exception("Unexpectedly accepted " + label);
        }

        Refuse(Resume, "interrupted", "resume without a marker");
        var capacity = new DriveInfo(Path.GetPathRoot(trial)!).TotalSize;
        var oversized = new OversizedSource(new InstalledGame(source), capacity);
        Refuse(() => CompactCopy.Build(oversized, trial, 64, resume: false), "Need at least", "not enough space");
        check(File.Exists(marker) && !File.Exists(copy) && !File.Exists(manifest) && !File.Exists(published),
            "insufficient space stops the copy before the first archive");
        File.Delete(marker);
        Directory.Delete(Path.Combine(target, "movie"));
        Directory.Delete(Path.Combine(target, "sqpack"));
        // Lock the last input to model a read failure after three commits.
        using (File.Open(Path.Combine(source, video), FileMode.Open, FileAccess.Read, FileShare.None))
            Refuse(() => CompactCopy.Build(source, trial, 64), "", "blocked movie source");
        check(File.Exists(marker) && File.Exists(copy) && !File.Exists(Path.Combine(target, video)) &&
            !File.Exists(manifest) && !File.Exists(published), "only completed files visible after interruption");
        Refuse(() => CompactCopy.Build(source, trial, 64), "interrupted", "implicit resume");
        using (File.Open(marker, FileMode.Open, FileAccess.Read, FileShare.None))
            Refuse(Resume, "", "concurrent resume");

        using var json = JsonDocument.Parse(File.ReadAllBytes(marker));
        string part = Path.Combine(trial, $".compact-{json.RootElement.GetProperty("Id").GetGuid():N}.part");
        File.WriteAllText(part, "incomplete");
        var extra = Path.Combine(source, "movie", "next");
        File.WriteAllText(extra, "updated");
        Refuse(Resume, "changed", "added source file");
        File.Delete(extra);
        var stamp = File.GetLastWriteTimeUtc(Path.Combine(source, pack));
        File.SetLastWriteTimeUtc(Path.Combine(source, pack), stamp.AddHours(-1));
        Refuse(Resume, "changed", "modified source stamp");
        File.SetLastWriteTimeUtc(Path.Combine(source, pack), stamp);
        Refuse(() => CompactCopy.Build(source, trial, 16, resume: true), "changed", "incompatible policy");
        string version = Path.Combine(source, "ffxivgame.ver");
        string initialVersion = File.ReadAllText(version);
        File.WriteAllText(version, "next-version");
        Refuse(Resume, "version", "different game version");
        File.WriteAllText(version, initialVersion);
        string unwanted = Path.Combine(target, "movie", "other");
        File.WriteAllText(unwanted, "foreign");
        Refuse(Resume, "Unexpected file", "unknown file in partial build");
        check(File.ReadAllText(unwanted) == "foreign" && File.Exists(part), "reject before editing any file");
        File.Delete(unwanted);

        var committed = File.ReadAllBytes(copy);
        var written = File.GetLastWriteTimeUtc(copy);
        var created = File.GetCreationTimeUtc(copy);
        foreach (var offset in new[] { 0, 2048, 2048 + 767, 2048 + 768, committed.Length - 1 })
        {
            using (var edit = File.OpenWrite(copy))
            {
                edit.Position = offset;
                edit.WriteByte((byte)(committed[offset] ^ 0x80));
            }
            File.SetLastWriteTimeUtc(copy, written);
            Refuse(Resume, "Cannot reuse", $"same-size content change at {offset}");
            using var repair = File.OpenWrite(copy);
            repair.Position = offset;
            repair.WriteByte(committed[offset]);
        }
        File.SetLastWriteTimeUtc(copy, written);
        check(!File.Exists(manifest) && !File.Exists(published), "no partial release on mismatch");
        check(Measurement.Read(previous) == oldReport &&
            oldManifest.SequenceEqual(File.ReadAllBytes(Path.Combine(previous, CompactCopy.ManifestName))),
            "previous trial still valid after failed update");

        Resume();
        check(!File.Exists(part) && File.ReadAllBytes(copy).SequenceEqual(committed) &&
            File.GetLastWriteTimeUtc(copy) == written && File.GetCreationTimeUtc(copy) == created,
            "reuse the committed file and discard only the unfinished output");
        check(Measurement.Read(trial) == oldReport &&
            File.ReadAllText(Path.Combine(target, video)) == "test video", "resumed result matches uninterrupted build");
        var finalized = File.ReadAllBytes(manifest);
        var manifestTime = File.GetLastWriteTimeUtc(manifest);
        Resume();
        check(File.ReadAllBytes(manifest).SequenceEqual(finalized) && File.GetLastWriteTimeUtc(manifest) == manifestTime,
            "resume between manifest and profile publication preserves the manifest");
        File.WriteAllText(published, "published");
        Refuse(Resume, "published", "any resume after publication");
        File.Delete(published);
        File.Delete(Path.Combine(target, video));
        Refuse(Resume, "files are missing", "missing finalized data");
        check(!File.Exists(Path.Combine(target, video)), "never silently recreate a finalized file");
    }
}
