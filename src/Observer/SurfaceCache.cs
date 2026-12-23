using System.Runtime.InteropServices;
namespace XIVHeadless;

internal sealed record Surface(byte[] Bytes, int Version, bool Multiple);

internal sealed class SurfaceCache
{
    private readonly object gate = new();
    private string? lastKey;
    private Task<Surface?>? pending;
    private long started;
    public Task<Surface?> Get(string key)
    {
        lock (gate)
        {
            if (pending != null && key == lastKey &&
                (!pending.IsCompleted || Environment.TickCount64 - started < 60000))
                return pending;
            lastKey = key;
            started = Environment.TickCount64;
            return pending = Task.Run(() => Fetch(key));
        }
    }
    private static Surface? Fetch(string key)
    {
        try
        {
            var t = Terrain.Find(key);
            if (t != null)
                return new Surface(MemoryMarshal.AsBytes(t.Packed.AsSpan()).ToArray(), t.Version, t.Multiple);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Surface unavailable ({e.GetType().Name})");
        }
        return null;
    }
}
