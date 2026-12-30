using System.Text.Json;
using XIVHeadless.Compact;

if (args is not (["plan" or "measure" or "breakdown", _] or ["build" or "resume", _, _]))
{
    Console.Error.WriteLine("Usage: XIVHeadless.Compact plan <game> | build <game> <new trial> | resume <game> <partial trial> | measure <trial> | breakdown <compact-assets.json>");
    return 2;
}

try
{
    if (args[0] is "measure" or "breakdown")
    {
        object report = args[0] == "measure" ? Measurement.Read(args[1]) : StorageReport.Read(args[1]);
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
    const int edge = 64;
    if (args[0] is "build" or "resume")
    {
        CompactCopy.Build(args[1], args[2], edge, resume: args[0] == "resume");
        return 0;
    }
    string source = Path.GetFullPath(args[1]);
    AssetSet.EnsureLocal(new DirectoryInfo(source));
    var plan = AssetSet.Plan(source, edge);
    Console.WriteLine($"Textures: {plan.Sum(a => a.Changes.Count):N0}, removed packed mip data: {plan.Sum(a => a.PackedRemoved) / 1073741824d:F2} GiB");
    Console.WriteLine($"Conservative size: {plan.Sum(a => a.Length - a.WholeUnits) / 1073741824d:F2} GiB plus 8 GiB free space.");
    return 0;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or JsonException or OverflowException or System.ComponentModel.Win32Exception)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
