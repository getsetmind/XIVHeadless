namespace XIVHeadless;

internal static class TerrainTests
{
    internal static void Verify(Action<bool, string> check, string? mapKey)
    {
        check(Terrain.Find("../bad") == null, "map key checked");
        foreach (var bytes in new[] { new byte[12], "NVMD"u8.ToArray() })
        {
            bool rejected = false;
            try { Terrain.Parse(new MemoryStream(bytes), "", "", false); }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { rejected = true; }
            check(rejected, "reject malformed mesh");
        }

        if (mapKey == null) return;
        var terrain = Terrain.Find(mapKey) ?? throw new InvalidDataException("no local map");
        int polygons = 0;
        float minY = float.MaxValue, maxY = float.MinValue, distance = float.MaxValue;
        var a = terrain.Packed;
        for (int i = 0; i < a.Length;)
        {
            int corners = (int)a[i++];
            if (corners < 3 || corners > 32) throw new InvalidDataException("bad corners");
            polygons++;
            for (int j = 0; j < corners; j++)
            {
                float x = a[i++], y = a[i++], z = a[i++];
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
                distance = Math.Min(distance, MathF.Sqrt(MathF.Pow(x - 25.41f, 2) + MathF.Pow(y - 1.2f, 2) + MathF.Pow(z - 32.82f, 2)));
            }
        }
        Console.WriteLine($"v{terrain.Version} {terrain.Variant} {polygons} walkable polygons, {a.Length * 4} bytes, y {minY:F1}..{maxY:F1}, nearest {distance:F2}");
        check(polygons > 0, "live mesh");
        if (Directory.Exists("artifacts/view-test"))
            File.WriteAllBytes("artifacts/view-test/surface.bin", System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan()).ToArray());
    }
}
