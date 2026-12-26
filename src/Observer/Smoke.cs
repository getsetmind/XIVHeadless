using System.Text.Json;

namespace XIVHeadless;

internal static class Smoke
{
    public static async Task Run(int pid, int port, CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(TimeSpan.FromSeconds(18));
        var token = timeout.Token;
        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}/")
        };
        var serving = Dashboard.Serve(pid, port, token);
        try
        {
            for (int i = 0; i < 40; ++i)
            {
                if (serving.IsCompleted) { await serving; throw new InvalidOperationException("Server stopped"); }
                try
                {
                    using var initial = await client.GetAsync("api/world", token);
                    if (initial.IsSuccessStatusCode) break;
                }
                catch (HttpRequestException) { }
                await Task.Delay(100, token);
            }
            foreach (var path in new[] { "", "style.css", "app.js", "radar.js", "model.js", "i18n.js" })
            {
                using var response = await client.GetAsync(path, token);
                response.EnsureSuccessStatusCode();
                if (!response.Headers.Contains("Content-Security-Policy") || (await response.Content.ReadAsStringAsync(token)).Length < 100)
                    throw new InvalidDataException("Static resource missing or unprotected");
            }
            using var post = await client.PostAsync("api/world", null, token);
            using var cross = new HttpRequestMessage(HttpMethod.Get, "api/world");
            cross.Headers.Add("Origin", "https://example.org");
            using var foreign = await client.SendAsync(cross, token);
            using var badHost = new HttpRequestMessage(HttpMethod.Get, "api/world");
            badHost.Headers.Host = "example.org";
            using var host = await client.SendAsync(badHost, token);
            using var wrongKey = await client.GetAsync("api/surface?map=unrelated", token);
            if ((int)post.StatusCode != 403 || (int)foreign.StatusCode != 403 ||
                (int)host.StatusCode != 403 || (int)wrongKey.StatusCode != 404)
                throw new InvalidDataException("Unexpected HTTP exposure");
            Console.WriteLine("HTTP assets, origin, method, host and map checks passed");
            using var stream = await client.GetStreamAsync("api/live", token);
            using var reader = new StreamReader(stream);
            var samples = new List<World>();
            while (samples.Count < 20)
            {
                string line = await reader.ReadLineAsync(token) ?? throw new EndOfStreamException();
                if (!line.StartsWith("data: ")) continue;
                var sample = JsonSerializer.Deserialize<World>(line[6..], Protocol.Json);
                if (sample == null || sample.Pid != pid || (samples.Count > 0 && sample.Frame <= samples[^1].Frame))
                    throw new InvalidDataException("Stale or missing world sample");
                samples.Add(sample);
            }
            var w = samples[^1];
            var stats = samples.Select(v => v.SampleMicroseconds).Order().ToArray();
            Console.WriteLine($"Stream: {samples.Count} frames, {w.Phase}, {w.Nearby.Length} nearby, median {stats[10]} us, max {stats[^1]} us");
            if (!string.IsNullOrEmpty(w.MapKey))
            {
                using var map = await client.GetAsync("api/surface?map=" + Uri.EscapeDataString(w.MapKey), token);
                if (map.IsSuccessStatusCode)
                {
                    var bytes = await map.Content.ReadAsByteArrayAsync(token);
                    if (bytes.Length == 0 || bytes.Length % 4 != 0) throw new InvalidDataException("Empty surface");
                    Console.WriteLine($"Walkable surface: {bytes.Length} bytes");
                }
                else if ((int)map.StatusCode == 404) Console.WriteLine("No cached surface");
                else map.EnsureSuccessStatusCode();
            }
        }
        finally
        {
            timeout.Cancel();
            try { await serving; } catch (OperationCanceledException) when (timeout.IsCancellationRequested) { }
        }
    }
}
