using System.Buffers.Binary;
using System.Numerics;

namespace XIVHeadless.Compact;

// One SqPack type-4 entry. The archive address, reserved blocks and all other
// entries stay in place. Only the TEX metadata and the mip tables are rebuilt.
internal sealed record TextureTail(byte[] Prefix, int TailOffset, int TailLength,
    int OriginalSize, int PackedSize, int OriginalRaw, int ReducedRaw, int Dropped)
{
    internal const int MaxHeader = 65536;
    internal const int TexSize = 80;

    // L8, BGRA8, BC1-5 and BC7 have been exercised with the WARP reader.
    internal static bool SupportsFormat(int format) =>
        format is 0x1130 or 0x1450 or 0x3420 or 0x3430 or 0x3431 or 0x6120 or 0x6230 or 0x6432;
    // Every remaining mip must be large enough for Direct3D to read it.
    // Reject unexpected padding or alternate layouts before writing a file.
    static long LevelBytes(int format, int width, int height)
    {
        if (format == 0x1130) return (long)width * height;
        if (format == 0x1450) return 4L * width * height;
        int bytesPerBlock = format is 0x3420 or 0x6120 ? 8 : 16;
        return (long)((width + 3) / 4) * ((height + 3) / 4) * bytesPerBlock;
    }

    const int FileHeader = 24, MipRecord = 20, TexOffsets = 28;
    const int Texture2D = 0x800000;

    static int Word(ReadOnlySpan<byte> data, int pos) => BinaryPrimitives.ReadInt32LittleEndian(data[pos..]);
    static int Short(ReadOnlySpan<byte> data, int pos) => BinaryPrimitives.ReadUInt16LittleEndian(data[pos..]);
    static void Put(Span<byte> data, int pos, int value) => BinaryPrimitives.WriteInt32LittleEndian(data[pos..], value);

    // Do not guess at array/cube layouts, unusual LOD policies, or custom formats.
    // A layout we do not recognize is copied unchanged.
    internal static TextureTail? Plan(ReadOnlySpan<byte> source, long extent, int edge)
    {
        if (source.Length < FileHeader || Word(source, 4) != 4) return null;
        int header = Word(source, 0), raw = Word(source, 8), reserve = Word(source, 12);
        int used = Word(source, 16), levels = Word(source, 20);
        if (header is < 128 or > MaxHeader || header % 128 != 0 || source.Length < header + TexSize ||
            levels is < 4 or > 13 || FileHeader + levels * MipRecord > header ||
            used < 1 || reserve < used || header + 128L * reserve > extent ||
            header + 128L * used > int.MaxValue || raw <= TexSize) return null;
        var tex = source.Slice(header, TexSize);
        int format = Word(tex, 4), width = Short(tex, 8), height = Short(tex, 10);
        if (Word(tex, 0) != Texture2D || !SupportsFormat(format) || Short(tex, 12) != 1 || tex[15] != 0 ||
            (tex[14] & 127) != levels || !BitOperations.IsPow2(width) || !BitOperations.IsPow2(height) ||
            Word(tex, 16) != 0 || (Word(tex, 20), Word(tex, 24)) is not ((1, 2) or (0, 0))) return null;
        int drop = 0;
        while (Math.Max(width, height) >> drop > edge && levels - drop > 3 &&
               (Math.Min(width, height) >> (drop + 1)) >= 4) drop++;
        if (drop == 0) return null;

        int table = FileHeader + levels * MipRecord;
        int parts = 0, skipParts = 0, packedAt = TexSize, rawAt = TexSize;
        int skipPacked = 0, skipRaw = 0;
        for (int i = 0; i < levels; i++)
        {
            int pos = FileHeader + i * MipRecord;
            int bytes = Word(source, pos + 4), decoded = Word(source, pos + 8), count = Word(source, pos + 16);
            if (Word(source, pos) != packedAt || Word(source, pos + 12) != parts ||
                Word(tex, TexOffsets + i * 4) != rawAt || bytes <= 0 || bytes > used * 128 - packedAt ||
                decoded != LevelBytes(format, Math.Max(1, width >> i), Math.Max(1, height >> i)) ||
                decoded > raw - rawAt || count < 1 || count > (header - table) / 2 - parts)
                return null;
            if (i == drop)
            {
                skipPacked = packedAt - TexSize;
                skipRaw = rawAt - TexSize;
                skipParts = parts;
            }
            int sum = 0;
            for (int j = 0; j < count; j++)
            {
                int size = Short(source, table + 2 * parts++);
                if (size == 0 || (size & 127) != 0) return null;
                sum += size;
            }
            if (sum != bytes) return null;
            packedAt += bytes;
            rawAt += decoded;
        }
        if (rawAt != raw || (packedAt + 127L) / 128 != used) return null;

        int keep = levels - drop;
        var result = new byte[header + TexSize];
        source[..FileHeader].CopyTo(result);
        var reduced = result.AsSpan(header);
        tex[..TexOffsets].CopyTo(reduced);
        BinaryPrimitives.WriteUInt16LittleEndian(reduced[8..], (ushort)(width >> drop));
        BinaryPrimitives.WriteUInt16LittleEndian(reduced[10..], (ushort)(height >> drop));
        reduced[14] = (byte)((tex[14] & 128) | keep);
        Put(result, 8, raw - skipRaw);
        Put(result, 16, used - skipPacked / 128);
        Put(result, 20, keep);
        for (int i = 0; i < keep; i++)
        {
            int dst = FileHeader + i * MipRecord;
            int src = dst + drop * MipRecord;
            source.Slice(src, MipRecord).CopyTo(result.AsSpan(dst));
            Put(result, dst, Word(source, src) - skipPacked);
            Put(result, dst + 12, Word(source, src + 12) - skipParts);
            Put(reduced, TexOffsets + i * 4, Word(tex, TexOffsets + (i + drop) * 4) - skipRaw);
        }
        source.Slice(table + 2 * skipParts, 2 * (parts - skipParts))
            .CopyTo(result.AsSpan(FileHeader + keep * MipRecord));
        int original = header + 128 * used;
        int tail = header + TexSize + skipPacked;
        return new(result, tail, original - tail, original, original - skipPacked, raw, raw - skipRaw, drop);
    }
}
