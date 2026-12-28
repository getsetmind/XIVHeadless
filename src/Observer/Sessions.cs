using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace XIVHeadless;

// HTTP readers drive sampling. Each process has at most one in-flight
// snapshot, even if several tabs subscribe to different endpoints.
internal sealed class Sessions(int pinned, CancellationToken stop)
{
    private readonly Lock gate = new();
    private Feed[] feeds = [];
    private long discoverAfter;
    private string? batch;

    internal sealed record Sample(string Json, string? MapKey, long At);

    private static IEnumerable<(int Pid, string Key)> Discover(int pid)
    {
        if (pid > 0) { yield return (pid, pid.ToString()); yield break; }
        foreach (var game in Process.GetProcessesByName("ffxiv_dx11"))
        {
            using (game)
            {
                long start;
                try { start = game.StartTime.ToUniversalTime().Ticks; }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { continue; }
                yield return (game.Id, $"{game.Id}-{start}");
            }
        }
    }

    private void DiscoverIfDue(long now)
    {
        if (now < discoverAfter) return;
        var active = Discover(pinned).OrderBy(x => x.Pid)
            .Select(x => feeds.FirstOrDefault(f => f.Key == x.Key) ?? new Feed(x.Pid, x.Key)).ToArray();
        if (!active.AsSpan().SequenceEqual(feeds)) batch = null;
        feeds = active;
        discoverAfter = pinned > 0 ? long.MaxValue : now + 2000;
    }

    internal Task<Sample?> Read(string? session = null)
    {
        lock (gate)
        {
            long now = Environment.TickCount64;
            DiscoverIfDue(now);
            var feed = session != null ? feeds.FirstOrDefault(f => f.Key == session)
                : feeds is [var only] ? only : null;
            return feed?.Poll(now, stop) ?? Task.FromResult<Sample?>(null);
        }
    }

    internal string ReadAll(out int delayMs)
    {
        lock (gate)
        {
            long now = Environment.TickCount64;
            DiscoverIfDue(now);
            delayMs = feeds.Length == 0 ? 500 : 100;
            foreach (var feed in feeds)
            {
                // A busy or offline plugin must not hold up the other clients.
                var read = feed.Poll(now, stop);
                // Align the next request with the earliest due feed. A fixed
                // poll interval would round every 100 ms cooldown up again.
                delayMs = Math.Min(delayMs, read.IsCompleted ? feed.Delay(now) : 50);
                var latest = feed.Latest;
                if (latest != null && now - latest.At > 2000) latest = null;
                if (ReferenceEquals(latest, feed.Published)) continue;
                feed.Published = latest;
                batch = null;
            }
            if (batch != null) return batch;
            var json = new StringBuilder("[");
            foreach (var feed in feeds)
            {
                if (json.Length > 1) json.Append(',');
                json.Append("{\"key\":\"").Append(feed.Key).Append("\",\"pid\":").Append(feed.Pid)
                    .Append(",\"world\":").Append(feed.Published?.Json ?? "null").Append('}');
            }
            return batch = json.Append(']').ToString();
        }
    }

    private sealed class Feed(int pid, string key)
    {
        public int Pid { get; } = pid;
        public string Key { get; } = key;
        public volatile Sample? Latest;
        public Sample? Published;
        private Task<Sample?>? current;
        private long next;

        public int Delay(long now) => (int)Math.Clamp(next - now, 10, 100);

        public Task<Sample?> Poll(long now, CancellationToken token)
        {
            if (current == null || (current.IsCompleted && now >= next))
                current = Query(token);
            return current;
        }

        private async Task<Sample?> Query(CancellationToken token)
        {
            Sample? value = null;
            try
            {
                var reply = await Wire.Query(Pid, RenderCommand.Snapshot, token).ConfigureAwait(false);
                if (reply is { Ok: true, World: { } w })
                    value = new(JsonSerializer.Serialize(w, Protocol.Json), w.MapKey, Environment.TickCount64);
            }
            catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException or JsonException or InvalidDataException or UnauthorizedAccessException) { }
            next = Environment.TickCount64 + (value == null ? 1000 : 100);
            return Latest = value;
        }
    }
}
