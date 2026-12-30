namespace XIVHeadless;

// Feed a small deterministic fixture through the real pipe. This has no game
// dependency and is separate from the real GPU and WARP integration tests.
internal static class DrawCheckTests
{
    public static async Task Verify(Action<bool, string> check)
    {
        foreach (var scenario in new[] { "pass", "forwarded", "lost", "cancel", "already-paused" })
        {
            using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var client = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            int pid = Environment.ProcessId;
            bool active = scenario == "already-paused";
            int requests = 0, restores = 0, samples = 0;
            ulong sent = 0, skipped = 0;
            long frame = 0;
            var serving = Wire.Listen(pid, (command, token) =>
            {
                if (RenderCommand.IsBlank(command)) { requests++; active = true; }
                else if (command == RenderCommand.Restore) { restores++; active = false; }
                frame++;
                if (active)
                {
                    samples++;
                    skipped += 10;
                    if (samples == 3 && scenario == "forwarded") sent++;
                }
                else sent += 100;
                var stats = new DrawStats("fixture", active, (ulong)frame, sent, skipped, 0, 0);
                var graphics = new Graphics(active ? "blank" : "normal", active, active, active ? 30000 : 0,
                    "fixture", ActiveAdapter: "fixture", Draw: stats);
                var hero = new Hero(new Point(1, 2, 3), 0, "TEST", 1, 1, 1, 1, 1, null, []);
                var world = new World(Protocol.Version, pid, frame, DateTimeOffset.UtcNow, "world", 1, "fixture",
                    hero, null, [], [], [], [], null, graphics, scenario == "lost" && active ? ["area"] : [], 100, 5);
                if (samples == 3 && active && scenario == "cancel") client.Cancel();
                return Task.FromResult(new Reply(true, null, world));
            }, _ => { }, lifetime.Token);
            bool success = false;
            try
            {
                var result = await DrawCheck.Run(pid, client.Token);
                success = result.Contains("forwarded draws +0, skipped draws +190", StringComparison.Ordinal);
            }
            catch (InvalidOperationException ex) when (scenario switch
            {
                "forwarded" => ex.Message.Contains("forwarded while blank", StringComparison.Ordinal),
                "lost" => ex.Message.Contains("Lost world", StringComparison.Ordinal),
                "already-paused" => ex.Message.Contains("drawing enabled", StringComparison.Ordinal),
                _ => false
            })
            { }
            catch (OperationCanceledException) when (scenario == "cancel" && client.IsCancellationRequested) { }
            finally
            {
                lifetime.Cancel();
                await serving.WaitAsync(TimeSpan.FromSeconds(1));
            }
            check(success == (scenario == "pass"), $"draw verification outcome {scenario}");
            check(scenario == "already-paused" ? requests == 0 && restores == 0 && active :
                requests == 1 && restores == 1 && !active, $"draw verification cleanup {scenario}");
        }
    }
}
