using System.Net;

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
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(app.Lifetime.ApplicationStopping, stop);
        var pool = new Sessions(pid, cancel.Token);
        app.MapGet("/api/world", async (HttpContext ctx) =>
        {
            string? json = (await pool.Read().WaitAsync(ctx.RequestAborted))?.Json;
            return json == null ? Results.StatusCode(503) : Results.Text(json, "application/json");
        });
        var mesh = new SurfaceCache();
        app.MapGet("/api/surface", async (HttpContext ctx) =>
        {
            string? id = ctx.Request.Query["session"];
            var key = (await pool.Read(id).WaitAsync(ctx.RequestAborted))?.MapKey;
            if (key == null || ctx.Request.Query["map"] != key) return Results.NotFound();
            var surface = await mesh.Get(key);
            if (surface == null || surface.Bytes.Length == 0) return Results.NotFound();
            if (key != (await pool.Read(id).WaitAsync(ctx.RequestAborted))?.MapKey) return Results.NotFound();
            ctx.Response.Headers["X-Surface-Variants"] = surface.Multiple ? "multiple" : "single";
            ctx.Response.Headers["X-Surface-Version"] = surface.Version.ToString();
            return Results.Bytes(surface.Bytes, "application/octet-stream");
        });
        app.MapGet("/api/live", (HttpContext ctx) => Stream(ctx, false));
        app.MapGet("/api/sessions", (HttpContext ctx) => Stream(ctx, true));
        async Task Stream(HttpContext ctx, bool all)
        {
            using var close = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, app.Lifetime.ApplicationStopping);
            var token = close.Token;
            ctx.Response.ContentType = "text/event-stream";
            string? last = null;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    int delayMs = 100;
                    var json = all ? pool.ReadAll(out delayMs) : (await pool.Read().WaitAsync(token))?.Json ?? "null";
                    if (json != last)
                    {
                        await ctx.Response.WriteAsync($"data: {json}\n\n", token);
                        await ctx.Response.Body.FlushAsync(token);
                        last = json;
                    }
                    await Task.Delay(delayMs, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        }
        await app.StartAsync(stop);
        Console.WriteLine($"XIVHeadless PID {pid}  {url}/");
        await app.WaitForShutdownAsync(stop);
    }
}
