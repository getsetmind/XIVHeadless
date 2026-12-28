using System.IO.MemoryMappedFiles;

namespace XIVHeadless.Preview;

// A producer marks the sequence odd during a write. Keep the heartbeat
// mapped, but only open the pixels covered by a published frame.
internal sealed class FrameReader(MemoryMappedFile map) : IDisposable
{
    private readonly MemoryMappedViewAccessor header = map.CreateViewAccessor(0, 64);
    private MemoryMappedViewAccessor? pixels;
    private int? last;
    internal byte[] Buffer { get; private set; } = [];

    internal void Request()
    {
        last ??= header.ReadInt32(8);
        header.Write(0, PreviewClock.Deadline());
    }

    internal void Stop()
    {
        header.Write(0, 0L);
        last = null;
        pixels?.Dispose();
        pixels = null;
        Buffer = [];
    }

    internal bool TryRead(out int width, out int height)
    {
        width = height = 0;
        int sequence = header.ReadInt32(8);
        if (last == null || (sequence & 1) != 0 || sequence == last) return false;
        Thread.MemoryBarrier();
        int w = header.ReadInt32(12), h = header.ReadInt32(16);
        if (w is < 1 or > 3840 || h is < 1 or > 2160) return false;
        Thread.MemoryBarrier();
        if (header.ReadInt32(8) != sequence) return false;
        int bytes = w * h * 4;
        if (pixels == null || pixels.Capacity < bytes)
        {
            var next = map.CreateViewAccessor(64, bytes, MemoryMappedFileAccess.Read);
            pixels?.Dispose();
            pixels = next;
        }
        if (Buffer.Length != bytes) Buffer = new byte[bytes];
        pixels.ReadArray(0, Buffer, 0, bytes);
        Thread.MemoryBarrier();
        if (header.ReadInt32(8) != sequence) return false;
        last = sequence;
        width = w;
        height = h;
        return true;
    }

    public void Dispose()
    {
        Stop();
        header.Dispose();
    }
}
