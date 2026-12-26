namespace XIVHeadless;

internal static class SurfaceCheck
{
    // Require independent progress on both the framework thread and DXGI.
    // A paused device with old private data cannot pass by polling it again.
    internal sealed class Sequence
    {
        private World? first, previous, counted;
        internal int Count { get; private set; }
        internal uint SurfaceFrames { get; private set; }

        internal bool Accept(World w)
        {
            if (w.Phase != "world" || w.Player == null || w.TerritoryId == 0 || w.Missing.Length > 0 ||
                !w.Graphics.Windowless || w.Graphics.Surface is not { } surface || w.Graphics.Draw is not { } draw)
                throw new InvalidOperationException("Expected a live WARP composition surface, no game window and complete world data.");
            first ??= w;
            if (previous is { } last && last.Graphics.Surface is { } prior &&
                (w.TerritoryId != last.TerritoryId || w.Frame < last.Frame || surface.Frame < prior.Frame ||
                 draw.Presents < last.Graphics.Draw!.Presents || surface.Requests != prior.Requests ||
                 surface.Generation != prior.Generation || surface.Width != prior.Width || surface.Height != prior.Height))
                throw new InvalidOperationException("World or surface changed.");
            previous = w;
            if (counted == null || (w.Frame > counted.Frame && draw.Presents > counted.Graphics.Draw!.Presents))
            {
                counted = w;
                Count++;
            }
            SurfaceFrames = surface.Frame - first.Graphics.Surface!.Value.Frame;
            return Count >= 20 && SurfaceFrames >= 15;
        }
    }

    internal static async Task Run(int pid, CancellationToken stop)
    {
        var sequence = new Sequence();
        for (int i = 0; i < 85; i++)
        {
            var reply = await Wire.Query(pid, RenderCommand.Snapshot, stop);
            if (reply is not { Ok: true, World: { } w })
                throw new InvalidOperationException("No live game data.");
            if (sequence.Accept(w))
            {
                var surface = w.Graphics.Surface!.Value;
                Console.WriteLine($"Verified WARP composition on PID {pid}: OutputWindow=NULL, FFXIVGAME windows=0, " +
                    $"requests={surface.Requests}, {surface.Width}x{surface.Height}, {sequence.Count} in-world samples, " +
                    $"surface frames +{sequence.SurfaceFrames}, {w.Nearby.Length} nearby.");
                return;
            }
            await Task.Delay(200, stop);
        }
        throw new InvalidOperationException("No advancing windowless surface.");
    }
}
