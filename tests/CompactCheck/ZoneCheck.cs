using Lumina;
using Lumina.Excel.Sheets;

internal static class ZoneCheck
{
    // Use public game paths here, not the compact writer's index reader.
    // Only count a resource when the original installation supplies it.
    public static void Verify(string source, string target)
    {
        using var original = Open(source);
        using var compact = Open(target);
        var zones = original.GetExcelSheet<TerritoryType>() ?? throw new InvalidDataException("Missing territory list.");
        var maps = original.GetExcelSheet<Map>() ?? throw new InvalidDataException("Missing map list.");
        var targetZones = compact.GetExcelSheet<TerritoryType>() ?? throw new InvalidDataException("Missing compact territories.");
        var targetMaps = compact.GetExcelSheet<Map>() ?? throw new InvalidDataException("Missing compact maps.");

        if (!zones.Select(x => (x.RowId, x.Bg.ToString())).SequenceEqual(targetZones.Select(x => (x.RowId, x.Bg.ToString()))) ||
            !maps.Select(x => (x.RowId, x.Id.ToString())).SequenceEqual(targetMaps.Select(x => (x.RowId, x.Id.ToString()))))
            throw new InvalidDataException("The territory or map table changed.");

        int levels = 0, layouts = 0, images = 0;
        long bytes = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in zones)
        {
            string bg = row.Bg.ToString();
            int slash = bg.LastIndexOf('/');
            if (slash <= 0) continue;
            levels += Compare($"bg/{bg}.lvb");
            var directory = "bg/" + bg[..(slash + 1)];
            layouts += Compare(directory + "bg.lgb") + Compare(directory + "planmap.lgb");
        }
        foreach (var row in maps)
        {
            string id = row.Id.ToString();
            if (id.Length == 0) continue;
            images += Compare($"ui/map/{id}/{id.Replace("/", "")}_m.tex");
        }
        if (levels == 0 || layouts == 0 || images == 0) throw new InvalidDataException("Incomplete zone comparison.");
        Console.WriteLine($"Read {zones.Count} territories and {maps.Count} maps. Compared {levels} levels, {layouts} layouts, {images} map textures ({bytes} bytes).");

        int Compare(string path)
        {
            if (!seen.Add(path)) return 0;
            var a = original.GetFile(path);
            var b = compact.GetFile(path);
            if (a is null && b is null) return 0;
            if (a is null || b is null || !a.Data.AsSpan().SequenceEqual(b.Data))
                throw new InvalidDataException($"Zone resource differs: {path}");
            bytes += a.Data.Length;
            return 1;
        }
    }

    static GameData Open(string game) =>
        new(Path.Combine(game, "sqpack"), new LuminaOptions { CacheFileResources = false });
}
