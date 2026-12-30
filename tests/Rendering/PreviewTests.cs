using System.IO.MemoryMappedFiles;
using XIVHeadless.Preview;

namespace XIVHeadless;

internal static class PreviewTests
{
    internal static void Verify(Action<bool, string> check)
    {
        check(PreviewClock.Active(2501, 1) && !PreviewClock.Active(2502, 1) && !PreviewClock.Active(5, 5)
            && !PreviewClock.Active(0, 50) && !PreviewClock.Active(-1, 0), "viewer deadline matches native limits");

        // A small mapping also proves the reader never asks for a full 4K view.
        using var map = MemoryMappedFile.CreateNew(null, 64 + 4 * 800 * 600);
        using var publisher = map.CreateViewAccessor();
        using var reader = new FrameReader(map);
        void Publish(int sequence, int width, int height)
        {
            publisher.Write(12, width);
            publisher.Write(16, height);
            publisher.Write(64, (byte)sequence);
            publisher.Write(8, sequence);
        }

        Publish(2, 40, 30);
        reader.Request();
        check(PreviewClock.Active(publisher.ReadInt64(0)), "heartbeat uses the renderer clock");
        check(!reader.TryRead(out _, out _) && reader.Buffer.Length == 0, "no stale first frame or allocation");
        Publish(3, 40, 30);
        check(!reader.TryRead(out _, out _), "ignore in-progress preview");
        Publish(4, 40, 30);
        check(reader.TryRead(out int w, out int h) && w == 40 && h == 30 &&
            reader.Buffer.Length == 4800 && reader.Buffer[0] == 4, "read exact preview extent");

        var buffer = reader.Buffer;
        reader.Request();
        Publish(6, 40, 30);
        check(reader.TryRead(out _, out _) && buffer == reader.Buffer && buffer[0] == 6, "reuse preview buffer");
        Publish(8, 800, 600);
        check(reader.TryRead(out _, out _) && reader.Buffer.Length == 1920000, "grow preview");
        Publish(10, 40, 30);
        check(reader.TryRead(out _, out _) && reader.Buffer.Length == 4800, "shrink preview");
        Publish(12, 3841, 20);
        check(!reader.TryRead(out _, out _), "invalid size rejected");

        reader.Stop();
        check(publisher.ReadInt64(0) == 0 && reader.Buffer.Length == 0, "minimize releases demand and buffer");
        Publish(14, 40, 30);
        reader.Request();
        check(!reader.TryRead(out _, out _), "resume waits for fresh frame");
        Publish(16, 40, 30);
        check(reader.TryRead(out _, out _) && reader.Buffer[0] == 16, "resume gets fresh frame");
    }
}
