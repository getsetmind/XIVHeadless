using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using TerraFX.Interop.DirectX;
using XIVHeadless.Preview;

namespace XIVHeadless;

internal static class ViewerCheck
{
    internal static unsafe void Run(nint device, IDXGISwapChain* chain)
    {
        using var map = MemoryMappedFile.OpenExisting($@"Local\XIVHeadless-Preview-{Environment.ProcessId}");
        using var demand = new PreviewDemand();
        using var viewer = new FrameReader(map);
        if (!demand.CanSleep(Environment.TickCount64) || !ActiveDevice.PaceIdle(device, true))
            throw new InvalidOperationException("Idle surface not ready");
        using (var region = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
            if (region.Capacity != Environment.SystemPageSize)
                throw new InvalidOperationException("Viewer allocated pixels before a frame arrived");

        for (int round = 0; round < 2; ++round)
        {
            viewer.Request();
            if (demand.CanSleep(Environment.TickCount64)) throw new InvalidOperationException("Preview missed");
            int count = 0;
            for (int i = 0; i < 11; ++i)
            {
                Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                if (!viewer.TryRead(out int w, out int h)) continue;
                ++count;
                if (w <= 0 || h <= 0 || viewer.Buffer.Length != 4 * w * h)
                    throw new InvalidOperationException("Wrong byte count");
            }
            if (count != 2) throw new InvalidOperationException("Expected two new frames from eleven presents");
            using var region = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            long expected = 64 + viewer.Buffer.Length;
            if (region.Capacity < expected || region.Capacity >= expected + Environment.SystemPageSize)
                throw new InvalidOperationException("Managed reader committed more than one frame");
            Console.WriteLine($"Viewer: {count} frames, {region.Capacity} committed bytes");
            viewer.Stop();
            Marshal.ThrowExceptionForHR(chain->Present(0, 0));
            if (!demand.CanSleep(Environment.TickCount64) || viewer.Buffer.Length != 0)
                throw new InvalidOperationException("Viewer did not release demand");
        }
        if (!ActiveDevice.PaceIdle(device, false)) throw new InvalidOperationException("Idle release failed");
    }
}
