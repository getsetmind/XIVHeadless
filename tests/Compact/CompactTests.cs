using System.Buffers.Binary;
using System.Text.Json;
using XIVHeadless.Compact;

namespace XIVHeadless;

internal static class CompactTests
{
    internal static void Verify(Action<bool, string> check)
    {
        check(Archive.IsCandidate("020505.win32.dat3") && Archive.IsCandidate("040000.win32.dat0") &&
            !Archive.IsCandidate("060000.win32.dat0") && !Archive.IsCandidate("040000.win32.index") &&
            !Archive.IsCandidate("01ffff.win32.dat8"), "only background and character archives");
        check(Archive.IsDataFile("060000.win32.dat0") && !Archive.IsDataFile("zz0000.win32.dat0") &&
            !Archive.IsDataFile("030000.win32.dat9") && !Archive.IsDataFile("030000.win32.index"),
            "read-only survey keeps other packs out of the copy policy");
        check(new[] { 0x1130, 0x1450, 0x3420, 0x3430, 0x3431, 0x6120, 0x6230, 0x6432 }
            .All(TextureTail.SupportsFormat) && !TextureTail.SupportsFormat(0x6330),
            "limit reductions to validated pixel types");
        check(CompactCopy.CompressPack(Path.Combine("sqpack", "060000.win32.dat0"), 1048576) &&
            !CompactCopy.CompressPack(Path.Combine("movie", "00001.bk2"), 1048576) &&
            !CompactCopy.CompressPack(Path.Combine("sqpack", "small"), 1024), "only large packs use lossless compression");
        var entry = Sample();
        var plan = TextureTail.Plan(entry, entry.Length, 64)!;
        check(plan is { Dropped: 2, TailOffset: 720, TailLength: 432, PackedSize: 768, OriginalSize: 1152 },
            "retain complete compressed subblocks and trailing alignment");
        var header = plan!.Prefix;
        check(Get(header, 0) == 256 && Get(header, 12) == 7 && Get(header, 16) == 4 &&
            Get(header, 20) == 3 && Get(header, 8) == 80 + 1024 + 256 + 64, "reduced size, unchanged allocation");
        check(Get(header, 24) == 80 && Get(header, 36) == 0 && Get(header, 44) == 208 &&
            Get(header, 56) == 1 && Get(header, 64) == 336 && Get(header, 76) == 2,
            "relative compressed offsets and block table rebased");
        check(header[256 + 8] == 64 && header[256 + 10] == 32 && header[256 + 14] == 0x83 &&
            Get(header, 256 + 28) == 80 && Get(header, 256 + 32) == 1104 &&
            Get(header, 256 + 36) == 1360 && Get(header, 256 + 40) == 0, "TEX dimensions, high bit and offsets");
        check(TextureTail.Plan(header, entry.Length, 64) == null, "already reduced asset is stable");
        check(TextureTail.Plan(entry, entry.Length - 1, 64) == null, "do not cross next entry");
        check(TextureTail.Plan(entry.AsSpan(0, 300), entry.Length, 64) == null, "truncated TEX header");
        check(TextureTail.Plan(entry, entry.Length, 256) == null, "no resizing at the original edge");
        check(TextureTail.Plan(entry, entry.Length, 128) is { Dropped: 1 }, "one high level dropped");
        check(TextureTail.Plan(entry, entry.Length, 4) is { Dropped: 2 }, "always leave three levels");
        var wrongLayout = (byte[])entry.Clone();
        Put(wrongLayout, 260, 0x3431);
        check(TextureTail.Plan(wrongLayout, wrongLayout.Length, 64) == null,
            "mip sizes incompatible with pixel format are preserved");
        var thin = Sample(8);
        check(TextureTail.Plan(thin, thin.Length, 64) is { Dropped: 1 }, "short side never below four");
        var array = (byte[])entry.Clone();
        array[271] = 1;
        check(TextureTail.Plan(array, array.Length, 64) == null, "array textures preserved");
        var cube = (byte[])entry.Clone();
        Put(cube, 256, 0x02000000);
        check(TextureTail.Plan(cube, cube.Length, 64) == null, "cube textures preserved");
        foreach (int pos in new[] { 0, 4, 8, 12, 16, 20, 24, 28, 32, 36, 40, 124, 256, 260, 268, 272, 284 })
        {
            var bad = (byte[])entry.Clone();
            Put(bad, pos, int.MaxValue);
            check(TextureTail.Plan(bad, entry.Length, 64) == null, $"unsupported metadata preserved at {pos}");
        }
        if (!OperatingSystem.IsWindows()) return;
        var dir = Directory.CreateTempSubdirectory("xh-assets-");
        try
        {
            string ix = Path.Combine(dir.FullName, "010000.win32.index");
            Index(ix, 16, [0x102, 0x100, 0x101]);
            Index(ix+"2", 8, [0x100, 0x120]);
            var sets = PackIndex.Read(ix);
            check(sets[0].SequenceEqual([2048L, 2304L]) && sets[1].SequenceEqual([2048L]),
                "deduplicate offsets across indices and ignore indirect records");
            Index(ix+"2", 8, [0x10]);
            check(Invalid(() => PackIndex.Read(ix)), "index into file header is rejected");
            Index(ix+"2", 8, [0x100]);
            var invalid = File.ReadAllBytes(ix);
            Put(invalid, 1036, int.MaxValue - 15);
            File.WriteAllBytes(ix, invalid);
            check(Invalid(() => PackIndex.Read(ix)), "index pointing past EOF is rejected");
            File.WriteAllBytes(ix, "SqPack"u8.ToArray());
            check(Invalid(() => PackIndex.Read(ix)), "truncated index is rejected");
            var path = Path.Combine(dir.FullName, "source");
            var dest = Path.Combine(dir.FullName, "copy");
            var data = Enumerable.Repeat((byte)0xad, 2048 + entry.Length + 256).ToArray();
            entry.CopyTo(data, 2048);
            File.WriteAllBytes(path, data);
            using (var input = AssetSet.OpenSource(path))
            using (var output = new FileStream(dest, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                var changes = Archive.ReadChanges(input, [2048], 64).ToList();
                check(changes.Count == 1, "find texture through index address");
                check(Invalid(() => Archive.ReadChanges(input, [data.Length], 64).ToList()),
                    "reject address outside the actual archive");
                check(Invalid(() => Archive.ReadChanges(input, [2048, 2048], 64).ToList()),
                    "reject overlapping archive addresses");
                Archive.Write(input, output, changes);
            }
            var copy = File.ReadAllBytes(dest);
            check(File.ReadAllBytes(path).SequenceEqual(data) && copy.Length == data.Length &&
                copy.AsSpan(0, 2048).SequenceEqual(data.AsSpan(0, 2048)) &&
                copy.AsSpan(2048 + entry.Length).SequenceEqual(data.AsSpan(2048 + entry.Length)),
                "source and adjacent opaque bytes unchanged");
            check(copy.AsSpan(2048, header.Length).SequenceEqual(header) &&
                copy.AsSpan(2048 + header.Length, plan.TailLength).SequenceEqual(entry.AsSpan(plan.TailOffset)) &&
                !copy.AsSpan(2048 + plan.PackedSize, plan.OriginalSize - plan.PackedSize).ContainsAnyExcept((byte)0),
                "high mips gone, tail copied verbatim, hole returns zero");
            using (var input = AssetSet.OpenSource(dest))
                check(!Archive.ReadChanges(input, [2048], 64).Any(), "no further changes on a second pass");
            var plain = Path.Combine(dir.FullName, "opaque");
            var compressed = Path.Combine(dir.FullName, "opaque-copy");
            var sample = new byte[2 * 1048576];
            data.CopyTo(sample, 0);
            data.CopyTo(sample, sample.Length - data.Length);
            File.WriteAllBytes(plain, sample);
            var asset = new Asset(Path.Combine("sqpack", "060000.win32.dat0"), sample.Length, 0, []);
            using (var input = AssetSet.OpenSource(plain)) CompactCopy.WriteAsset(input, compressed, asset);
            check(File.ReadAllBytes(compressed).SequenceEqual(sample) && Ntfs.Allocation(compressed) < sample.Length,
                "compress unmodified packs without changing their bytes");
            bool refused = false;
            try { using var input = AssetSet.OpenSource(plain); CompactCopy.WriteAsset(input, compressed, asset); }
            catch (IOException) { refused = true; }
            check(refused && File.ReadAllBytes(compressed).SequenceEqual(sample), "do not overwrite an existing asset");
            Directory.CreateDirectory(Path.Combine(dir.FullName, "sqpack"));
            Directory.CreateDirectory(Path.Combine(dir.FullName, "movie"));
            check(Invalid(() => AssetSet.Plan(dir.FullName, 64)), "empty install is never a successful plan");
            if (new DriveInfo(Path.GetPathRoot(dir.FullName)!).AvailableFreeSpace > (9L << 30))
                CheckSmallTrial(dir.FullName, sample, check);
        }
        finally { dir.Delete(true); }
    }

    internal static void CreateFixture(string directory)
    {
        if (Path.Exists(directory)) throw new IOException("Choose a new test fixture directory.");
        Directory.CreateDirectory(Path.Combine(directory, "boot"));
        var source = Path.Combine(directory, "game");
        var data = new byte[2 * 1048576];
        Sample().CopyTo(data, 2048);
        CreateAssets(source, data);
        File.WriteAllText(Path.Combine(source, "ffxivgame.ver"), "test");
        // A real x64 PE for the renderer setup CLI. Never start the copy.
        File.Copy(Environment.ProcessPath!, Path.Combine(source, "ffxiv_dx11.exe"));
    }

    static void CreateAssets(string source, byte[] data)
    {
        var pack = Path.Combine(source, "sqpack", "ffxiv");
        Directory.CreateDirectory(pack);
        Directory.CreateDirectory(Path.Combine(source, "movie"));
        var name = Path.Combine(pack, "010000.win32");
        Index(name + ".index", 16, [0x100]);
        Index(name + ".index2", 8, [0x100]);
        File.WriteAllBytes(name + ".dat0", data);
        File.WriteAllText(Path.Combine(source, "movie", "opaque"), "test video");
    }

    static void CheckSmallTrial(string root, byte[] data, Action<bool, string> check)
    {
        var source = Path.Combine(root, "source-game");
        var trial = Path.Combine(root, "trial");
        var target = Path.Combine(trial, "Client", "game");
        CreateAssets(source, data);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "ffxiv_dx11.exe"), "stub");
        File.WriteAllText(Path.Combine(target, "dxgi.dll"), "stub");
        foreach (string dir in new[] { source, target })
            File.WriteAllText(Path.Combine(dir, "ffxivgame.ver"), "test");

        var name = Path.Combine(source, "sqpack", "ffxiv", "010000.win32");
        var plan = AssetSet.Plan(source, 64);
        check(plan.Count == 4 && plan.Sum(a => a.Changes.Count) == 1, "small trial plan");
        CompactCopy.Build(source, trial, 64);
        var report = Measurement.Read(trial);
        check(report is { Files: 4, Textures: 1, SavedBytes: > 0, PacksWithReducedTextures: 1 } &&
            report.CompactOnDiskAtBuild == report.CurrentOnDisk &&
            File.ReadAllBytes(name + ".dat0").SequenceEqual(data), "measure the independent trial");
        check(File.ReadAllText(Path.Combine(target, "movie", "opaque")) == "test video",
            "keep original movie content");
        bool refused = false;
        try { CompactCopy.Build(source, trial, 64); }
        catch (IOException) { refused = true; }
        check(refused, "refuse to build on top of a trial");
        RecoveryTests.Verify(source, trial, check);
        CheckReport(root, trial, check);
        File.WriteAllText(Path.Combine(target, "movie", "extra"), "extra");
        check(Invalid(() => Measurement.Read(trial)), "measurement rejects unexpected files");
    }

    static void CheckReport(string root, string trial, Action<bool, string> check)
    {
        var original = CompactManifest.Read(Path.Combine(trial, CompactCopy.ManifestName));
        string path = Path.Combine(root, "saved.json");
        File.WriteAllText(path, JsonSerializer.Serialize(original));
        var report = StorageReport.Read(path);
        check(report.Groups is [{ Name: "sqpack/01", Files: 3, Textures: 1 }, { Name: "movie", Files: 1 }] &&
            report.Groups.Sum(g => g.OnDisk) == original.OnDisk &&
            report.OnDiskWithoutTextureChanges == original.Files.Where(f => f.Textures == 0).Sum(f => f.OnDisk),
            "standalone breakdown reconciles to saved bytes");
        File.WriteAllText(path, JsonSerializer.Serialize(original with { SourceBytes = 0 }));
        check(Invalid(() => StorageReport.Read(path)), "reject irreconcilable saved totals");
        var originalPath = original.Files[0].Path;
        foreach (var altered in new[] { "../source", "x:/outside", original.Files[1].Path.Replace('\\', '/') })
        {
            original.Files[0] = original.Files[0] with { Path = altered };
            File.WriteAllText(path, JsonSerializer.Serialize(original));
            check(Invalid(() => StorageReport.Read(path)), "reject invalid or duplicated asset paths");
        }
        original.Files[0] = original.Files[0] with { Path = originalPath };
    }

    static bool Invalid(Action act)
    {
        try { act(); return false; }
        catch (InvalidDataException) { return true; }
    }

    static void Index(string name, int stride, int[] entries)
    {
        byte[] file = new byte[2048 + stride * entries.Length];
        "SqPack"u8.CopyTo(file);
        Put(file, 12, 1024); Put(file, 20, 2);
        Put(file, 1032, 2048); Put(file, 1036, entries.Length * stride);
        for (int i = 0; i < entries.Length; i++) Put(file, 2048 + i * stride + stride / 2, entries[i]);
        File.WriteAllBytes(name, file);
    }

    static byte[] Sample(int height = 128)
    {
        byte[] bytes = new byte[256 + 7 * 128];
        Put(bytes, 0, 256); Put(bytes, 4, 4);
        Put(bytes, 12, 7); Put(bytes, 16, 7); Put(bytes, 20, 5);
        Put(bytes, 256, 0x800000); Put(bytes, 260, 0x3420);
        Put(bytes, 264, (height << 16) | 256); Put(bytes, 268, (0x85 << 16) | 1);
        Put(bytes, 276, 1); Put(bytes, 280, 2);
        int parts = 0, offset = 80;
        for (int i=0; i<5; i++)
        {
            int p = 24 + 20 * i, n = i == 0 ? 2 : 1;
            Put(bytes, p, 80 + parts * 128); Put(bytes, p + 4, n * 128);
            int levelBytes = (64 >> i) * Math.Max(1, height >> (2 + i)) * 8;
            Put(bytes, p + 8, levelBytes); Put(bytes, p + 12, parts); Put(bytes, p + 16, n);
            Put(bytes, 284 + i * 4, offset); offset += levelBytes;
            for (int j = 0; j < n; j++) bytes[124 + 2 * parts++] = 128;
        }
        Put(bytes, 8, offset);
        for (int i=336; i<bytes.Length; i++) bytes[i] = (byte)(1 + i % 253);
        return bytes;
    }

    static void Put(byte[] data, int index, int value) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(index), value);
    static int Get(byte[] data, int index) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(index));
}
