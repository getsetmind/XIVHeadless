using System.Diagnostics;
using System.Text;
using System.Text.Json;
using XIVHeadless;

Console.OutputEncoding = Encoding.UTF8;
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
try
{
    if (args.Length == 0 || args[0] is "--help" or "-h")
    {
        Console.WriteLine("""
        xh [--pid PID] status             read a single world snapshot
        xh [--pid PID] pause SECONDS      skip 3D temporarily (1..300)
        xh [--pid PID] blank SECONDS [--visible] skip draws on Switch/Warp trials (1..300)
        xh [--pid PID] hold [SECONDS]     keep draws paused in foreground until Ctrl+C
        xh [--pid PID] check-blank        verify draws, suppression and restoration
        xh [--pid PID] off                release our 3D flag and show our hidden window
        xh [--pid PID] verify-null        require the active NULL device in a live world
        xh --pid PID verify-surface       verify in-world composition without a game HWND
        xh [--pid PID] watch [SECONDS]    stream JSON lines (5 Hz)
        xh serve-all [PORT]              observe all local XIVHeadless games
        xh [--pid PID] serve [PORT]       loopback observer (default 17351)
        xh [--pid PID] check [PORT]       local live integration test, then stop
        """);
        return 0;
    }
    int? selected = null;
    if (args[0] == "--pid")
    {
        if (args.Length < 3 || !int.TryParse(args[1], out int id) || id <= 0)
            throw new ArgumentException("Expected --pid PID followed by a command.");
        selected = id;
        args = args[2..];
    }
    if (args is ["serve" or "serve-all" or "check", ..] && args.Length <= 2)
    {
        int port = args.Length == 1 ? 17351 : int.Parse(args[1]);
        if (port is < 1024 or > 65535) throw new ArgumentException("Invalid port");
        if (args[0] == "serve-all" && selected.HasValue) throw new ArgumentException("Omit --pid for serve-all.");
        int session = args[0] == "serve-all" ? 0 : selected ?? SingleGame();
        if (args[0] == "check") await Smoke.Run(session, port, stop.Token);
        else await Dashboard.Serve(session, port, stop.Token);
        return 0;
    }
    if (args is ["verify-surface"])
    {
        if (selected == null) throw new ArgumentException("Select one trial with --pid PID.");
        await SurfaceCheck.Run(selected.Value, stop.Token);
        return 0;
    }
    int pid = selected ?? SingleGame();
    if (args is ["hold"] or ["hold", _])
    {
        await Hold.Run(pid, Duration(args), stop.Token);
        return 0;
    }
    if (args is ["check-blank"])
    {
        Console.WriteLine(await DrawCheck.Run(pid, stop.Token));
        return 0;
    }
    if (args is ["verify-null"])
    {
        World? last = null;
        for (int i = 0; i < 20; i++)
        {
            var w = await Wire.QueryWorld(pid, RenderCommand.Snapshot, stop.Token);
            if (!w.Graphics.NullRequested || !w.Graphics.NullVerified || w.Graphics.ActiveAdapter != "0000:0000")
                throw new InvalidOperationException($"Active NULL device not verified. State {w.Graphics.State}, adapter {w.Graphics.ActiveAdapter ?? "unknown"}.");
            if (w.Phase != "world" || w.Player == null)
                throw new InvalidOperationException($"NULL confirmed, game phase {w.Phase}. Waiting for in-world test.");
            if (last != null && (last.Frame >= w.Frame || last.TerritoryId != w.TerritoryId))
                throw new InvalidOperationException("No frame progress or territory changed.");
            if (w.Missing.Length != 0)
                throw new InvalidOperationException("Unavailable components: " + string.Join(", ", w.Missing));
            last = w;
            await Task.Delay(150, stop.Token);
        }
        Console.WriteLine($"Verified D3D11 NULL across 20 in-world frames, PID {pid}, {last!.Nearby.Length} nearby, hidden={last.Graphics.HiddenByPlugin}.");
        return 0;
    }
    bool watch = args is ["watch"] or ["watch", _];
    int command = watch ? RenderCommand.Snapshot : RenderCommand.Parse(args, allowVisible: true)
        ?? throw new ArgumentException("Invalid command or duration. See xh --help.");
    int? seconds = watch ? Duration(args) : null;
    var timer = Stopwatch.StartNew();
    do
    {
        var world = await Wire.QueryWorld(pid, command, stop.Token);
        Console.WriteLine(JsonSerializer.Serialize(world, Protocol.Json));
        if (!watch) break;
        await Task.Delay(200, stop.Token);
    } while (seconds == null || timer.Elapsed.TotalSeconds < seconds);
    return 0;
}
catch (OperationCanceledException) when (stop.IsCancellationRequested) { return 0; }
catch (Exception e)
{
    Console.Error.WriteLine(e is TimeoutException or OperationCanceledException ?
        "XIVHeadless did not answer. Check session PID and plugin state." : e.Message);
    return 1;
}

static int? Duration(string[] args)
{
    if (args.Length == 1) return null;
    return int.TryParse(args[1], out var seconds) && seconds > 0 ? seconds
        : throw new ArgumentException("Duration must be positive");
}

static int SingleGame()
{
    var games = Process.GetProcessesByName("ffxiv_dx11");
    try
    {
        return games is [var game] ? game.Id
            : throw new ArgumentException("Select one FFXIV session with --pid PID.");
    }
    finally { foreach (var game in games) game.Dispose(); }
}
