using System.Text.Json;

namespace XIVHeadless;

internal static class SessionTests
{
    internal static async Task Verify(Action<bool, string> check)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var pid = Environment.ProcessId;
        int reads = 0;
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = Wire.Listen(pid, async (command, token) =>
        {
            int count = Interlocked.Increment(ref reads);
            await ready.Task.WaitAsync(token);
            var world = new World(Protocol.Version, pid, count, DateTimeOffset.UtcNow, "title", 0, "",
                null, null, [], [], [], [], null, new Graphics("normal", false, false, 0, null), [], 15, null);
            return new Reply(command == RenderCommand.Snapshot, null, world);
        }, ex => throw ex, stop.Token);
        try
        {
            var pool = new Sessions(pid, stop.Token);
            await Task.Delay(250);
            check(reads == 0, "no observer polling until an HTTP reader arrives");
            check(await pool.Read("unrelated") == null && reads == 0, "ignore unknown session");
            var first = pool.Read();
            var other = pool.Read(pid.ToString());
            check(ReferenceEquals(first, other), "single and session readers share work");
            using (var initial = JsonDocument.Parse(pool.ReadAll(out _)))
                check(initial.RootElement[0].GetProperty("world").ValueKind == JsonValueKind.Null,
                    "a blocked plugin does not block the roster");
            ready.SetResult();
            var sample = await first;
            check(sample != null && reads == 1, "one query for concurrent clients");
            var batch = pool.ReadAll(out _);
            using (var result = JsonDocument.Parse(batch))
                check(result.RootElement[0].GetProperty("world").GetRawText() == sample!.Json, "same snapshot for SSE and GET");
            check(ReferenceEquals(batch, pool.ReadAll(out _)), "no duplicate roster encoding");
            await Task.Delay(350);
            check(reads == 1, "no further IPC when clients leave");
            var resumed = await pool.Read();
            check(reads == 2 && resumed != null && resumed.Json != sample!.Json, "next request refreshes after idle");
        }
        finally
        {
            stop.Cancel();
            await server;
        }
    }
}
