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
        xh --pid PID join "First Last"    enter the world after XIVLauncher authentication
        xh --pid PID enter "First Last"   one guarded in-game lobby step in a trial
        xh --pid PID verify-player "First Last"   check the current trial player only
        xh [--pid PID] pause SECONDS      skip 3D temporarily (1..300)
        xh [--pid PID] blank SECONDS [--visible] skip draws on Switch/Warp trials (1..300)
        xh [--pid PID] hold [SECONDS]     keep draws paused in foreground until Ctrl+C
        xh [--pid PID] check-blank        verify draws, suppression and restoration
        xh [--pid PID] off                release our 3D flag and show our hidden window
        xh [--pid PID] verify-null        require the active NULL device in a live world
        xh --pid PID verify-surface       verify in-world composition without a game HWND
        xh --pid PID inn STEP "First Last"  one Gridania trial step: walk, stop, interact, talk, enter
        xh --pid PID exit-warp "First Last"  log the named player out of the default WARP trial
        xh --pid PID exit-windowless      request normal exit of a windowless trial
        xh [--pid PID] watch [SECONDS]    stream JSON lines (5 Hz)
        xh [--pid PID] serve [PORT]       loopback observer (default 17351)
        xh [--pid PID] check [PORT]       local live integration test, then stop
        """);
        return 0;
    }
    bool explicitSession = args is ["--pid", _, ..];
    int pid;
    if (args is ["--pid", var p, ..] && int.TryParse(p, out pid) && pid > 0)
        args = args[2..];
    else
    {
        var games = Process.GetProcessesByName("ffxiv_dx11");
        if (games.Length != 1) throw new ArgumentException("Select one FFXIV session with --pid PID.");
        pid = games[0].Id;
        games[0].Dispose();
    }
    if (args is ["serve" or "check"] or ["serve" or "check", _])
    {
        int port = args.Length > 1 ? int.Parse(args[1]) : 17351;
        if (port is < 1024 or > 65535) throw new ArgumentException("Invalid port");
        if (args[0] == "check") await Smoke.Run(pid, port, stop.Token);
        else await Dashboard.Serve(pid, port, stop.Token);
        return 0;
    }
    if (args is ["hold"] or ["hold", _])
    {
        int? holdSeconds = args.Length == 1 ? null : int.Parse(args[1]);
        if (holdSeconds is <= 0) throw new ArgumentException("Duration must be positive");
        await Hold.Run(pid, holdSeconds, stop.Token);
        return 0;
    }
    if (args is ["inn", var action, var visitor])
    {
        if (!explicitSession || !Wire.IsCharacterName(visitor))
            throw new ArgumentException("Specify the windowless game PID and character.");
        var request = action switch
        {
            "walk" => LobbyRequest.InnWalk,
            "stop" => LobbyRequest.InnStop,
            "interact" => LobbyRequest.InnInteract,
            "talk" => LobbyRequest.InnTalk,
            "enter" => LobbyRequest.InnEnter,
            _ => throw new ArgumentException("Use walk, stop, interact, talk or enter.")
        };
        var result = await Wire.Query(pid, (int)request, stop.Token, visitor);
        if (!result.Ok) throw new InvalidOperationException(result.Error ?? "Inn step refused.");
        Console.WriteLine(result.Step);
        return 0;
    }
    if (args is ["exit-warp", var expected])
    {
        if (!explicitSession || !Wire.IsCharacterName(expected))
            throw new ArgumentException("Specify the default trial PID and character.");
        var result = await Wire.Query(pid, (int)LobbyRequest.ExitWarp, stop.Token, expected);
        if (!result.Ok) throw new InvalidOperationException(result.Error ?? "Exit refused.");
        Console.WriteLine(result.Step);
        return 0;
    }
    if (args is ["enter" or "join" or "verify-player", var name])
    {
        if (!explicitSession || !Wire.IsCharacterName(name))
            throw new ArgumentException("Use xh --pid PID join \"First Last\"");
        if (args[0] == "join")
        {
            await JoinWorld.Run(pid, name, stop.Token);
            return 0;
        }
        var commandId = args[0] == "enter" ? Wire.Enter : (int)LobbyRequest.Verify;
        var step = await Wire.Query(pid, commandId, stop.Token, name);
        if (!step.Ok) throw new InvalidOperationException(step.Error ?? "Lobby not ready.");
        Console.WriteLine(step.Step);
        return 0;
    }
    if (args is ["check-blank"])
    {
        Console.WriteLine(await DrawCheck.Run(pid, stop.Token));
        return 0;
    }
    if (args is ["verify-surface"] or ["exit-windowless"])
    {
        if (!explicitSession) throw new ArgumentException("Select one trial with --pid PID.");
        if (args[0] == "exit-windowless")
        {
            var result = await Wire.Query(pid, Wire.ExitWindowless, stop.Token);
            if (!result.Ok) throw new InvalidOperationException(result.Error ?? "Exit refused.");
            Console.WriteLine(result.Step);
            return 0;
        }
        await SurfaceCheck.Run(pid, stop.Token);
        return 0;
    }
    if (args is ["verify-null"])
    {
        World? last = null;
        for (int i = 0; i < 20; i++)
        {
            var result = await Wire.Query(pid, Wire.Snapshot, stop.Token);
            if (result is not { Ok: true, World: { } w }) throw new InvalidOperationException("Snapshot missing");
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
    var command = args switch
    {
        ["pause", var value] when int.TryParse(value, out int n) && n is > 0 and <= RenderLease.MaxSeconds => n,
        ["blank", var value] when int.TryParse(value, out int n) && n is > 0 and <= RenderLease.MaxSeconds => Wire.BlankBase + n,
        ["blank", var value, "--visible"] when int.TryParse(value, out int n) && n is > 0 and <= RenderLease.MaxSeconds => Wire.VisibleBlankBase + n,
        ["off"] => Wire.Restore,
        ["status"] => Wire.Snapshot,
        _ when watch => Wire.Snapshot,
        _ => throw new ArgumentException("Invalid command or duration. See xh --help.")
    };
    double seconds = watch && args.Length > 1 ? int.Parse(args[1]) : double.PositiveInfinity;
    if (seconds <= 0) throw new ArgumentException("Duration must be positive");
    var timer = Stopwatch.StartNew();
    do
    {
        var result = await Wire.Query(pid, command, stop.Token);
        if (!result.Ok || result.World == null) throw new InvalidOperationException(result.Error ?? "No data");
        Console.WriteLine(JsonSerializer.Serialize(result.World, Protocol.Json));
        if (!watch) break;
        await Task.Delay(200, stop.Token);
    } while (timer.Elapsed.TotalSeconds < seconds);
    return 0;
}
catch (OperationCanceledException) when (stop.IsCancellationRequested) { return args is ["join", _] ? 130 : 0; }
catch (Exception e)
{
    Console.Error.WriteLine(e is TimeoutException or OperationCanceledException ?
        "XIVHeadless did not answer. Check session PID and plugin state." : e.Message);
    return 1;
}
