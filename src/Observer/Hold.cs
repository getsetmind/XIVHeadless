using System.Diagnostics;

namespace XIVHeadless;

internal static class Hold
{
    // No scheduled tasks or background service. Each extension is conditional
    // on the original lease. A manual 'off' prevents further renewals.
    public static async Task Run(int pid, int? seconds, CancellationToken stop)
    {
        int owner = Random.Shared.Next(1, RenderCommand.OwnerMask + 1);
        var baseline = await Wire.Query(pid, RenderCommand.Snapshot, stop);
        if (baseline is not { Ok: true, World: { Phase: "world", Player: not null } initial } ||
            initial.Graphics is not { Disabled3D: false, OwnsFlag: false, Draw: { Active: false } reference })
            throw new InvalidOperationException("Start a Switch or Warp trial and enter the world with drawing enabled.");

        var clock = Stopwatch.StartNew();
        long frame = initial.Frame;
        DrawStats? last = null;
        bool active = false;
        try
        {
            var result = await Wire.Query(pid, RenderCommand.HoldStart | owner, stop);
            if (!result.Ok || result.World?.Graphics.OwnsFlag != true)
                throw new InvalidOperationException(result.Error ?? "Hold rejected. Check the plugin version.");
            Console.WriteLine("Waiting for draw counters. Press Ctrl+C to restore.");
            long nextRenew = clock.ElapsedMilliseconds + 2000;
            long startDeadline = clock.ElapsedMilliseconds + (reference.Backend == "warp" ? 6000 : 2000);
            while (true)
            {
                await Task.Delay(250, stop);
                bool renew = active && clock.ElapsedMilliseconds >= nextRenew;
                var reply = await Wire.Query(pid, renew ? RenderCommand.HoldExtend | owner : RenderCommand.Snapshot, stop);
                if (reply is not { Ok: true, World: { } current }) throw new InvalidOperationException(reply.Error ?? "No signal");
                if (!current.Graphics.OwnsFlag || current.Graphics.State is not ("blank" or "pending"))
                {
                    Console.WriteLine("Hold released.");
                    return;
                }
                if (current.Phase != "world" || current.Player == null || current.TerritoryId != initial.TerritoryId ||
                    current.Graphics.Draw is not { } draw || draw.Backend != reference.Backend ||
                    current.Graphics.ActiveAdapter != initial.Graphics.ActiveAdapter || current.Frame <= frame)
                    throw new InvalidOperationException("Session changed or stopped updating.");
                frame = current.Frame;
                if (!draw.Active || draw.SkippedDraws <= reference.SkippedDraws)
                {
                    if (active || clock.ElapsedMilliseconds > startDeadline) throw new InvalidOperationException("No active draw suppression.");
                    continue;
                }
                if (last != null && (draw.ForwardedDraws != last.ForwardedDraws || draw.Presents < last.Presents))
                    throw new InvalidOperationException("Draws resumed or device changed.");
                if (renew) nextRenew = clock.ElapsedMilliseconds + 2000;
                if (!active)
                {
                    Console.WriteLine($"Draw suppression active on {draw.Backend} for PID {pid}. Press Ctrl+C to restore.");
                    active = true;
                }
                last = draw;
                if (seconds.HasValue && clock.Elapsed.TotalSeconds >= seconds.Value) return;
            }
        }
        finally
        {
            try
            {
                var release = await Wire.Query(pid, RenderCommand.HoldEnd | owner, CancellationToken.None);
                if (release.Ok) Console.WriteLine("Released draw suppression.");
                else if (release.Error != "Hold is no longer active") Console.Error.WriteLine(release.Error);
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or OperationCanceledException)
            {
                Console.Error.WriteLine("Release not acknowledged. The last lease expires after eight seconds of normal game updates.");
            }
        }
    }
}
