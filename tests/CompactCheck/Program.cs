using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Lumina.Data;
using Lumina.Data.Files;
using XIVHeadless.Compact;

if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine("CompactCheck <original game folder> <new trial> [--zones | --warp | --sample-source | --sample-compact | relative file]");
    Console.Error.WriteLine("CompactCheck <original game folder> --survey");
    return 2;
}

Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;
var source = Path.GetFullPath(args[0]);
if (args is [_, "--survey"])
{
    PackSurvey.Run(source);
    return 0;
}
var target = Path.GetFullPath(Path.Combine(args[1], "Client", "game"));
if (args is [_, _, "--zones"])
{
    ZoneCheck.Verify(source, target);
    return 0;
}
var total = Stopwatch.StartNew();
var oldBuffer = new byte[1024 * 1024];
var newBuffer = new byte[oldBuffer.Length];
long identical = 0, verified = 0, discarded = 0, rawOriginal = 0, rawCompact = 0;
long diskOriginal = 0, diskCompact = 0;
var files = AssetSet.Files(source).ToDictionary(f => Path.GetRelativePath(source, f.FullName));
if (args is [_, _, "--warp" or "--sample-source" or "--sample-compact"])
{
    using var warp = args[2] == "--warp" ? new WarpCheck() : null;
    List<(TexFile.TexHeader Header, byte[] Data)> originalSample = [], compactSample = [];
    (TexFile.TexHeader Header, byte[] Data)? warmup = null;
    var manifest = JsonSerializer.Deserialize<CompactManifest>(
        File.ReadAllBytes(Path.Combine(args[1], CompactCopy.ManifestName)))!;
    foreach (var item in manifest.Files.Where(item => item.Textures > 0))
    {
        if (!files.Remove(item.Path, out var file) || !Archive.IsCandidate(file.Name))
            throw new InvalidDataException($"Unexpected archive: {item.Path}");
        using var a = AssetSet.OpenSource(file.FullName);
        using var b = AssetSet.OpenSource(Path.Combine(target, item.Path));
        var offsets = PackIndex.Read(Path.ChangeExtension(file.FullName, "index"))[file.Name[^1] - '0'];
        int count = 0;
        foreach (var change in Archive.ReadChanges(a, offsets, manifest.MaxEdge))
        {
            long position = verified + count++;
            if (warp != null)
            {
                var image = ReadTexture(b, change.Address, change.Image.PackedSize);
                warp.Upload(image.Header, image.Data);
                continue;
            }
            // Both trials decode the same pairs in the same order and warm
            // up with one identical texture outside the measured sample.
            if (position == 0) warmup = ReadTexture(b, change.Address, change.Image.PackedSize);
            if (position % 256 != 128) continue;
            originalSample.Add(ReadTexture(a, change.Address, change.Image.OriginalSize));
            compactSample.Add(ReadTexture(b, change.Address, change.Image.PackedSize));
        }
        if (count != item.Textures) throw new InvalidDataException($"Unexpected upload count: {item.Path}");
        verified += count;
        if (warp != null) Console.WriteLine($"{item.Path}: {count} uploaded, {total.Elapsed.TotalSeconds:F1}s");
    }
    if (verified == 0 || verified != manifest.Textures) throw new InvalidDataException("Incomplete WARP test.");
    if (warp != null) warp.Report();
    else
    {
        WarpCheck.Measure(args[2] == "--sample-source" ? originalSample : compactSample,
            warmup ?? throw new InvalidDataException("No warmup texture."));
        GC.KeepAlive(originalSample);
        GC.KeepAlive(compactSample);
    }
    return 0;
}
if (args.Length == 3)
{
    Check(files[args[2]]);
}
else
{
    var manifest = JsonSerializer.Deserialize<CompactManifest>(
        File.ReadAllBytes(Path.Combine(args[1], CompactCopy.ManifestName)))!;
    if (manifest.Schema != 1 || manifest.MaxEdge != 64 || files.Count != manifest.Files.Length ||
        manifest.Version != File.ReadAllText(Path.Combine(source, "ffxivgame.ver")).Trim() ||
        manifest.Version != File.ReadAllText(Path.Combine(target, "ffxivgame.ver")).Trim() ||
        manifest.SourceBytes != files.Values.Sum(file => file.Length) ||
        AssetSet.Files(target).Count() != files.Count)
        throw new InvalidDataException("Incompatible manifest or missing files.");
    foreach (var entry in manifest.Files)
    {
        if (!files.Remove(entry.Path, out var file)) throw new InvalidDataException("Missing or duplicate file.");
        if (file.Length != entry.Bytes) throw new InvalidDataException($"Size mismatch: {entry.Path}");
        int count = Check(file);
        if (count != entry.Textures) throw new InvalidDataException($"Unexpected record count: {entry.Path}");
    }
    if (verified != manifest.Textures || verified == 0) throw new InvalidDataException("Texture count mismatch.");
    if (discarded != manifest.PackedRemoved || rawOriginal != manifest.TextureRawBefore ||
        rawCompact != manifest.TextureRawAfter)
        throw new InvalidDataException("Texture sizes disagree with the manifest.");
    if (diskCompact >= diskOriginal)
        throw new InvalidDataException("No space saved on disk. Check sparse file and NTFS compression support.");
}
Console.WriteLine($"Measured {diskOriginal} -> {diskCompact} bytes on disk, {discarded} bytes in verified zero ranges.");
Console.WriteLine($"Verified {verified} changed textures and {identical} unchanged bytes in {total.Elapsed.TotalSeconds:F1}s.");
return 0;

int Check(FileInfo file)
{
    string relative = Path.GetRelativePath(source, file.FullName);
    string copy = Path.Combine(target, relative);
    using var a = AssetSet.OpenSource(file.FullName);
    using var b = AssetSet.OpenSource(copy);
    if (a.Length != b.Length) throw new InvalidDataException($"Length mismatch: {relative}");
    diskOriginal += Ntfs.Allocation(file.FullName);
    diskCompact += Ntfs.Allocation(copy);
    long cursor = 0;
    int count = 0;
    if (Archive.IsCandidate(file.Name) && relative.StartsWith("sqpack" + Path.DirectorySeparatorChar))
    {
        var offsets = PackIndex.Read(Path.ChangeExtension(file.FullName, "index"))[file.Name[^1] - '0'];
        // Decode through the library used by Dalamud, independently of the writer.
        foreach (var change in Archive.ReadChanges(a, offsets, 64))
        {
            Compare(change.Address);
            var original = ReadTexture(a, change.Address, change.Image.OriginalSize);
            var replacement = ReadTexture(b, change.Address, change.Image.PackedSize);
            int trimmed = original.Header.MipCount - replacement.Header.MipCount;
            if (trimmed < 1 || trimmed != change.Image.Dropped || replacement.Header.MipCount < 3 ||
                replacement.Header.Format != original.Header.Format || replacement.Header.Type != original.Header.Type ||
                replacement.Header.Width != (original.Header.Width >> trimmed) ||
                replacement.Header.Height != (original.Header.Height >> trimmed) ||
                !original.Data.AsSpan(Offset(original, trimmed)).SequenceEqual(replacement.Data.AsSpan(80)))
                throw new InvalidDataException($"Mip content mismatch at {relative} + {change.Address}.");
            for (int i = 0; i < replacement.Header.MipCount; i++)
                if (Offset(replacement, i) != 80 + Offset(original, i + trimmed) - Offset(original, trimmed))
                    throw new InvalidDataException($"Mip offset mismatch at {relative} + {change.Address}.");
            rawOriginal += original.Data.Length;
            rawCompact += replacement.Data.Length;
            // Read the discarded high-resolution region too. Decoding alone
            // cannot distinguish a sparse hole from leftover packed data.
            long end = change.Address + change.Image.OriginalSize;
            for (long position = change.Address + change.Image.PackedSize; position < end;)
            {
                int amount = (int)Math.Min(newBuffer.Length, end - position);
                b.ReadExactly(newBuffer, 0, amount);
                if (newBuffer.AsSpan(0, amount).ContainsAnyExcept((byte)0))
                    throw new InvalidDataException($"Non-empty discarded region at {relative} + {position}.");
                position += amount;
                discarded += amount;
            }
            cursor = end;
            count++;
        }
    }
    Compare(a.Length);
    verified += count;
    if (file.Length > 1024 * 1024)
        Console.WriteLine($"{relative}: {count} textures verified, {a.Length} bytes, {total.Elapsed.TotalSeconds:F1}s");
    return count;

    void Compare(long end)
    {
        a.Position = cursor;
        b.Position = cursor;
        while (cursor < end)
        {
            int amount = (int)Math.Min(end - cursor, oldBuffer.Length);
            a.ReadExactly(oldBuffer, 0, amount);
            b.ReadExactly(newBuffer, 0, amount);
            if (!oldBuffer.AsSpan(0, amount).SequenceEqual(newBuffer.AsSpan(0, amount)))
                throw new InvalidDataException($"Unexpected change at {relative} near {cursor}.");
            cursor += amount;
            identical += amount;
        }
    }
}
// Lumina can decompress the complete TEX even for formats (e.g. 0x6120)
// that its optional image conversion layer does not support.
static (TexFile.TexHeader Header, byte[] Data) ReadTexture(FileStream file, long at, int size)
{
    // Bound the decoder to this entry. A bad offset must not be able to
    // read a neighbouring texture or the zero-filled reserve.
    var packed = ArrayPool<byte>.Shared.Rent(size);
    try
    {
        file.Position = at;
        file.ReadExactly(packed, 0, size);
        using var stream = new MemoryStream(packed, 0, size, false);
        using var reader = new SqPackStream(stream, Lumina.Data.Structs.PlatformId.Win32);
        var bytes = reader.ReadFile<FileResource>(0).Data;
        return (MemoryMarshal.Read<TexFile.TexHeader>(bytes), bytes);
    }
    finally { ArrayPool<byte>.Shared.Return(packed); }
}

static int Offset((TexFile.TexHeader Header, byte[] Data) file, int i) =>
    BinaryPrimitives.ReadInt32LittleEndian(file.Data.AsSpan(28 + 4 * i));
