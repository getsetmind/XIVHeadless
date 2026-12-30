using System.Buffers.Binary;

namespace XIVHeadless.Compact;

internal readonly record struct Change(long Address, TextureTail Image);

internal static class Archive
{
    // Only the three Windows background/character pack families participate.
    public static bool IsCandidate(string file) => IsDataFile(file) && file[..2] is "01" or "02" or "04";

    public static bool IsDataFile(string file) =>
        file.Length == 17 && file.AsSpan(6, 10).Equals(".win32.dat", StringComparison.OrdinalIgnoreCase) &&
        file[^1] is >= '0' and <= '7' && file.AsSpan(0, 6).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0;

    public static IEnumerable<Change> ReadChanges(Stream file, long[] addresses, int edge)
    {
        byte[] buffer = new byte[TextureTail.MaxHeader + TextureTail.TexSize];
        int page = 4096;
        long length = file.Length;
        for (int i = 0; i < addresses.Length; i++)
        {
            long address = addresses[i], end = i + 1 < addresses.Length ? addresses[i + 1] : length;
            if (address < 2048 || end > length || end - address < 24)
                throw new InvalidDataException("An index points outside the data file.");
            int first = (int)Math.Min(page, end - address);
            file.Position = address;
            file.ReadExactly(buffer, 0, first);
            if (BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(4)) != 4) continue;
            int head = BinaryPrimitives.ReadInt32LittleEndian(buffer);
            if (head is < 128 or > TextureTail.MaxHeader || head + TextureTail.TexSize > end - address) continue;
            int total = head + TextureTail.TexSize;
            if (total > first) file.ReadExactly(buffer, first, total - first);
            if (TextureTail.Plan(buffer.AsSpan(0, total), end - address, edge) is { } image)
                yield return new(address, image);
        }
    }

    // Leave the original data-file and index offsets intact. Each hole is
    // confined to high mips in a single entry. Non-target bytes are copied.
    public static void Write(Stream source, FileStream target, IReadOnlyList<Change> changes)
    {
        if (target.Length != 0 || target.Position != 0) throw new IOException("Expected a new, empty file.");
        Ntfs.Prepare(target);
        Replay(source, changes, target.Write, bytes => target.Position += bytes);
        target.SetLength(source.Length);
        target.Flush(true);
    }

    // A completed file can be reused after an interruption only if it still
    // matches the output we would write now, including every sparse interval.
    internal static void Verify(Stream source, FileStream target, IReadOnlyList<Change> changes)
    {
        if (target.Length != source.Length) throw new InvalidDataException("Wrong length.");
        var buffer = new byte[(int)Math.Min(source.Length, BufferSize)];
        Replay(source, changes, Compare, CheckHole);
        if (target.Position != target.Length) throw new InvalidDataException("Unexpected trailing data.");

        void Compare(ReadOnlySpan<byte> expected)
        {
            var actual = buffer.AsSpan(0, expected.Length);
            target.ReadExactly(actual);
            if (!expected.SequenceEqual(actual)) throw new InvalidDataException("Content mismatch.");
        }

        void CheckHole(long bytes)
        {
            while (bytes > 0)
            {
                var actual = buffer.AsSpan(0, (int)Math.Min(buffer.Length, bytes));
                target.ReadExactly(actual);
                if (actual.ContainsAnyExcept((byte)0)) throw new InvalidDataException("Nonzero data in a sparse interval.");
                bytes -= actual.Length;
            }
        }
    }

    const int BufferSize = 1024 * 1024;

    static void Replay(Stream source, IReadOnlyList<Change> changes, Action<ReadOnlySpan<byte>> write, Action<long> skip)
    {
        var buffer = new byte[(int)Math.Min(source.Length, BufferSize)];
        long cursor = 0;
        foreach (var (address, image) in changes)
        {
            if (address < cursor || address > source.Length - image.OriginalSize)
                throw new InvalidDataException("Invalid texture interval.");
            Copy(cursor, address - cursor);
            write(image.Prefix);
            Copy(address + image.TailOffset, image.TailLength);
            skip(image.OriginalSize - image.PackedSize);
            cursor = address + image.OriginalSize;
        }
        Copy(cursor, source.Length - cursor);

        void Copy(long offset, long bytes)
        {
            source.Position = offset;
            while (bytes > 0)
            {
                int take = (int)Math.Min(buffer.Length, bytes);
                source.ReadExactly(buffer, 0, take);
                write(buffer.AsSpan(0, take));
                bytes -= take;
            }
        }
    }
}
