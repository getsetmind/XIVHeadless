using System.Buffers.Binary;
using System.IO.Compression;

namespace XIVHeadless;

// Read the public NVMD v24/v25 walkable polygon section. Nothing here writes to a plugin cache.
// The volume, detail triangles and off-mesh connections are intentionally not displayed.
internal sealed record Terrain(string Key, string Variant, int Version, bool Multiple, float[] Packed)
{
    private const int MaxTiles = 65536, MaxPolys = 600000, MaxVertices = 1500000;
    public static Terrain? Find(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 150 ||
            key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')) return null;
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "XIVLauncher", "pluginConfigs");
        string cache = Path.Combine(root, "vnavmesh", "meshcache");
        if (!Directory.Exists(cache)) return null;
        var candidates = new DirectoryInfo(cache).EnumerateFiles(key + "__*.navmesh")
            .Where(f => (f.Attributes & FileAttributes.ReparsePoint) == 0 && f.Length is > 12 and <= 33554432)
            .Take(128).ToArray();
        if (candidates.Length == 0) return null;
        // Prefer the last variant visited by Navex. This remains a cached approximation.
        DateTime LastSeen(FileInfo f) => File.GetLastWriteTimeUtc(Path.Combine(root, "Navex", "meshcache",
            Path.GetFileNameWithoutExtension(f.Name) + ".ground.nvx.lastaccess"));
        var selected = candidates.OrderByDescending(LastSeen).ThenByDescending(f => f.LastWriteTimeUtc).First();
        using var stream = selected.OpenRead();
        return Parse(stream, key, Path.GetFileNameWithoutExtension(selected.Name)[key.Length..], candidates.Length > 1);
    }

    internal static Terrain Parse(Stream s, string key, string variant, bool multiple)
    {
        Span<byte> header = stackalloc byte[12];
        s.ReadExactly(header);
        int version = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
        if (!header[..4].SequenceEqual("NVMD"u8) || version is not (24 or 25))
            throw new InvalidDataException("Unsupported navmesh version");
        using var decoder = new BrotliStream(s, CompressionMode.Decompress, true);
        using var r = new BinaryReader(decoder);
        int Count(int max)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > max) throw new InvalidDataException("Invalid mesh size");
            return n;
        }
        byte[] scratch = new byte[8192];
        int budget = 128 * 1024 * 1024;
        void Skip(int bytes)
        {
            budget -= bytes;
            if (budget < 0) throw new InvalidDataException("Excessive detail data");
            while (bytes > 0)
            {
                int n = Math.Min(bytes, scratch.Length);
                decoder.ReadExactly(scratch.AsSpan(0, n));
                bytes -= n;
            }
        }
        var packed = new List<float>();
        int tiles = Count(MaxTiles);
        Skip(28);
        int maxCorners = Count(32);
        if (maxCorners < 3) throw new InvalidDataException("Invalid polygon size");
        int leftVertices = MaxVertices, leftPolys = MaxPolys;
        for (int tile = 0; tile < tiles; tile++)
        {
            Skip(60); // reference, tile coordinates, agent dimensions and bounding box
            int count = Count(Math.Min(leftVertices, 65535));
            leftVertices -= count;
            var v = new float[count * 3];
            for (int i = 0; i < v.Length; i++)
            {
                float x = r.ReadSingle();
                if (!float.IsFinite(x) || Math.Abs(x) > 100000) throw new InvalidDataException("Invalid coordinate");
                v[i] = x;
            }
            int polys = Count(leftPolys);
            leftPolys -= polys;
            for (int j = 0; j < polys; j++)
            {
                int n = r.ReadByte();
                byte areaType = r.ReadByte();
                int flags = r.ReadUInt16();
                if (n > maxCorners) throw new InvalidDataException("Invalid corner count");
                if (n < 3 || (areaType >> 6) != 0 || (flags & 0x10) != 0) { Skip(n * 4); continue; }
                if (packed.Count + n * 3 + 1 > 8000000) throw new InvalidDataException("Too many points");
                packed.Add(n);
                for (int k = 0; k < n; k++)
                {
                    int id = r.ReadUInt16();
                    if (id >= count) throw new InvalidDataException("Invalid vertex");
                    int offset = id * 3;
                    packed.Add(v[offset]); packed.Add(v[offset + 1]); packed.Add(v[offset + 2]);
                }
                Skip(n * 2);
            }
            Skip(Count(65535) * 10);
            Skip(Count(1000000) * 12);
            Skip(Count(1000000) * 4);
            Skip(4);
            Skip(Count(131072) * 28);
            Skip(4);
            Skip(Count(65535) * 36);
        }
        return new(key, variant, version, multiple, packed.ToArray());
    }
}
