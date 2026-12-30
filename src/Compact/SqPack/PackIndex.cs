using System.Buffers.Binary;

namespace XIVHeadless.Compact;

// Names need not be resolved. The two indices can point at the same record,
// or use an indirect entry in one index and a direct entry in the other.
internal static class PackIndex
{
    public static long[][] Read(string index) => Read(index, AssetSet.OpenSource);

    public static long[][] Read(string index, Func<string, Stream> open)
    {
        var sets = Enumerable.Range(0, 8).Select(_ => new HashSet<long>()).ToArray();
        ReadTable(index, 16);
        ReadTable(index + "2", 8);
        return sets.Select(s => s.Order().ToArray()).ToArray();

        void ReadTable(string path, int stride)
        {
            using var file = open(path);
            if (file.Length > 128 * 1024 * 1024)
                throw new InvalidDataException("Oversized archive index.");
            var data = new byte[checked((int)file.Length)];
            file.ReadExactly(data);
            int Get(int where) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(where));
            if (data.Length < 24 || !data.AsSpan(0, 6).SequenceEqual("SqPack"u8) || data[8] != 0 || Get(20) != 2)
                throw new InvalidDataException("Expected a Windows SqPack index.");
            int pos = Get(12);
            if (pos < 24 || pos > data.Length - 16) throw new InvalidDataException("Invalid archive index header.");
            int start = Get(pos + 8), length = Get(pos + 12);
            if (start < pos + 16 || length < 0 || length % stride != 0 || start > data.Length - length)
                throw new InvalidDataException("Invalid archive index bounds.");
            for (int i = start; i < start + length; i += stride)
            {
                uint entry = unchecked((uint)Get(i + stride / 2));
                if ((entry & 1) != 0 || entry == 0) continue;
                long address = (long)(entry & ~15u) << 3;
                if (address < 2048) throw new InvalidDataException("Archive entry overlaps the header.");
                sets[entry >> 1 & 7].Add(address);
            }
        }
    }
}
