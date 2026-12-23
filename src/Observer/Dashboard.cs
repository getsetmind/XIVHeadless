using System.Net;
using System.Text.Json;

namespace XIVHeadless;

internal static class Dashboard
{
    internal static async Task Serve(int pid, int port, CancellationToken stop)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            WebRootPath = "wwwroot",
            Args = []
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server =>
        {
            server.AddServerHeader = false;
            server.Listen(IPAddress.Loopback, port);
            server.Limits.MaxRequestBodySize = 0;
            server.Limits.MaxConcurrentConnections = 24;
        });
        await using var app = builder.Build();
        string host = $"127.0.0.1:{port}";
        string url = "http://" + host;
        app.Use(async (ctx, next) =>
        {
            var req = ctx.Request;
            if (req.Host.Value != host || req.Method != "GET" ||
                (req.Headers.TryGetValue("Origin", out var origin) && origin != url) ||
                (req.Headers.TryGetValue("Sec-Fetch-Site", out var site) && site != "none" && site != "same-origin"))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            var h = ctx.Response.Headers;
            h.CacheControl = "no-store";
            h.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'; object-src 'none'; base-uri 'none'";
            h.XContentTypeOptions = "nosniff";
            h["Cross-Origin-Resource-Policy"] = "same-origin";
            await next();
        });
        app.UseDefaultFiles();
        app.UseStaticFiles();
        var feed = new Feed(pid);
        app.MapGet("/api/world", () =>
        {
            string? json = feed.Latest;
            return json == null ? Results.StatusCode(503) : Results.Text(json, "application/json");
        });
        var mesh = new SurfaceCache();
        app.MapGet("/api/surface", async (HttpContext ctx) =>
        {
            var key = feed.MapKey;
            if (key == null || ctx.Request.Query["map"] != key) return Results.NotFound();
            var surface = await mesh.Get(key);
            if (surface == null || surface.Bytes.Length == 0 || key != feed.MapKey) return Results.NotFound();
            ctx.Response.Headers["X-Surface-Variants"] = surface.Multiple ? "multiple" : "single";
            ctx.Response.Headers["X-Surface-Version"] = surface.Version.ToString();
            return Results.Bytes(surface.Bytes, "application/octet-stream");
        });
        app.MapGet("/api/live", async (HttpContext ctx) =>
        {
            using var close = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, app.Lifetime.ApplicationStopping);
            var token = close.Token;
            ctx.Response.ContentType = "text/event-stream";
            string? last = null;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    var json = feed.Latest ?? "null";
                    if (json != last)
                    {
                        await ctx.Response.WriteAsync($"data: {json}\n\n", token);
                        await ctx.Response.Body.FlushAsync(token);
                        last = json;
                    }
                    await Task.Delay(50, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        });
        await app.StartAsync(stop);
        Console.WriteLine($"XIVHeadless PID {pid}  {url}/");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(app.Lifetime.ApplicationStopping, stop);
        var reader = feed.Pump(cancel.Token);
        await app.WaitForShutdownAsync(stop);
        cancel.Cancel();
        await reader;
    }

    private sealed class Feed(int pid)
    {
        public volatile string? Latest;
        public volatile string? MapKey;
        public async Task Pump(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var reply = await Wire.Query(pid, Wire.Snapshot, token);
                    MapKey = reply.Ok ? reply.World?.MapKey : null;
                    Latest = reply.Ok && reply.World != null ? JsonSerializer.Serialize(reply.World, Protocol.Json) : null;
                }
                catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException or JsonException or InvalidDataException or UnauthorizedAccessException)
                {
                    MapKey = null;
                    Latest = null;
                }
                try { await Task.Delay(Latest == null ? 1000 : 100, token); }
                catch (OperationCanceledException) { break; }
            }
        }
    }
}
