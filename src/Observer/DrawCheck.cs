namespace XIVHeadless;

internal static class DrawCheck
{
    // Test the same device before, during and after a short lease. Do not
    // interrupt an existing lease, or accept a frozen game/observer as a pass.
    internal static async Task<string> Run(int pid, CancellationToken token)
    {
        async Task<World> Get(int command, CancellationToken ct)
        {
            var result = await Wire.Query(pid, command, ct);
            if (result is not { Ok: true, World: { } w })
                throw new InvalidOperationException(result.Error ?? "No data");
            return w;
        }

        var before = await Get(RenderCommand.Snapshot, token);
        if (before.Phase != "world" || before.Graphics is not { Disabled3D: false, OwnsFlag: false, Draw: { Active: false } start })
            throw new InvalidOperationException("Start a Switch or Warp trial and enter the world with drawing enabled.");
        await Task.Delay(600, token);
        var normal = await Get(RenderCommand.Snapshot, token);
        if (normal.Graphics.Draw is not { Active: false } ready || ready.ForwardedDraws <= start.ForwardedDraws ||
            normal.Graphics is not { Disabled3D: false, OwnsFlag: false } || before.TerritoryId != normal.TerritoryId)
            throw new InvalidOperationException("No baseline rendering or area changed.");
        bool requested = false;
        World? first = null, previous = null;
        try
        {
            var accepted = await Get(RenderCommand.BlankBase + 30, token);
            requested = true;
            if (!accepted.Graphics.OwnsFlag) throw new InvalidOperationException("Request rejected.");
            int count = 0;
            for (int i = 0; i < 70 && count < 20; i++)
            {
                await Task.Delay(160, token);
                var w = await Get(RenderCommand.Snapshot, token);
                if (w.Phase != "world" || w.Player == null || w.TerritoryId != before.TerritoryId ||
                    w.Graphics is not { OwnsFlag: true, Disabled3D: true, Draw: { } d } ||
                    d.Backend != ready.Backend || w.Missing.Length > 0 || w.Graphics.ActiveAdapter != before.Graphics.ActiveAdapter)
                    throw new InvalidOperationException("Lost world, renderer or telemetry during the test.");
                if (!d.Active && first == null) continue;
                if (!d.Active || w.Graphics.State != "blank")
                    throw new InvalidOperationException("Renderer released early.");
                if (previous != null && (w.Frame <= previous.Frame || d.Presents <= previous.Graphics.Draw!.Presents)) continue;
                first ??= w;
                if (d.ForwardedDraws != first.Graphics.Draw!.ForwardedDraws)
                    throw new InvalidOperationException("A Draw call was forwarded while blank.");
                previous = w;
                count++;
            }
            if (count < 20 || first?.Graphics.Draw == null || previous?.Graphics.Draw == null ||
                previous.Graphics.Draw.SkippedDraws <= first.Graphics.Draw.SkippedDraws)
                throw new InvalidOperationException("Not enough advancing in-world samples and skipped draws.");
        }
        finally
        {
            if (requested) await Get(RenderCommand.Restore, CancellationToken.None);
        }

        var a = first.Graphics.Draw;
        var b = previous.Graphics.Draw;
        for (int i = 0; i < 15; i++)
        {
            await Task.Delay(250, token);
            var w = await Get(RenderCommand.Snapshot, token);
            if (w.Phase == "world" && w.Frame > previous.Frame &&
                w.Graphics is { Disabled3D: false, OwnsFlag: false, HiddenByPlugin: false, Draw: { Active: false } restored } &&
                restored.ForwardedDraws > b.ForwardedDraws)
            {
                return $"Verified {b.Backend} across 20 in-world samples. Presents +{b.Presents - a.Presents}, " +
                    $"forwarded draws +0, skipped draws +{b.SkippedDraws - a.SkippedDraws}, dispatches +{b.SkippedDispatches - a.SkippedDispatches}, " +
                    $"clears +{b.SkippedClears - a.SkippedClears}, hidden={previous.Graphics.HiddenByPlugin}. Rendering restored.";
            }
        }
        throw new InvalidOperationException("Restoration not confirmed.");
    }
}
