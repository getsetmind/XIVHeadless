using System.IO.MemoryMappedFiles;
using System.Numerics;
using XIVHeadless;
using XIVHeadless.Preview;

int count = 0;
void Check(bool valid, string name)
{
    if (!valid) throw new Exception(name);
    count++;
}
Check(RenderCommand.Parse(["pause", "1"], false) == 1, "pause minimum");
Check(RenderCommand.Parse(["blank", "300"], false) == 1300, "blank wire compatibility");
Check(RenderCommand.Parse(["blank", "1", "--visible"], true) == 2001, "CLI visible mode");
Check(RenderCommand.Parse(["blank", "1", "--visible"], false) == null, "chat rejects CLI-only mode");
Check(RenderCommand.Parse(["off"], false) == 0 && RenderCommand.Parse(["status"], false) == -1, "wire opcodes");
foreach (var invalid in new[] { "-1", "0", "301", "1.1", "2147483648" })
    Check(RenderCommand.Parse(["pause", invalid], true) == null, "reject duration " + invalid);
foreach (int invalid in new[] { -2, 301, 1000, 1301, 2000, 2301, RenderCommand.HoldStart, int.MaxValue })
    Check(!RenderCommand.IsValid(invalid), "reject invalid wire opcode " + invalid);
Check(RenderCommand.IsValid(RenderCommand.HoldExtend | 1), "accept hold renewal with owner");

#if TEST_DIALOG_TEXT
object nativeLabel = new Lumina.Text.ReadOnly.ReadOnlySeString("客室に移動する");
Check(DialogText.Read(nativeLabel) == "客室に移動する", "read a boxed in-game string");
Check(DialogText.Read("plain") == "plain", "read wide text");
Check(DialogText.Read(true) == null && DialogText.Read(42) == null && DialogText.Read(null) == null,
    "skip non-text dialog values");
#endif
var proof = new SurfaceReport(1, 1, 1280, 720, 1, 1, 0, 120);
var render = new DrawStats("warp", false, 134, 10, 0, 0, 0);
var verified = new Graphics("normal", false, false, 0, null, ActiveAdapter: "1414:008C", Draw: render, Surface: proof);
Check(verified.Windowless, "fresh composition evidence");
Check(!(verified with { Surface = null }).Windowless, "missing surface");
Check(!(verified with { ActiveAdapter = "0000:0000" }).Windowless, "wrong adapter");
Check(!(verified with { HiddenByPlugin = true }).Windowless, "hidden is not windowless");
Check(!(verified with { Draw = null }).Windowless, "missing frame clock");
Check(!(verified with { Draw = render with { Backend = "hardware" } }).Windowless, "wrong backend");
Check(!(verified with { Draw = render with { Presents = 135 } }).Windowless, "stale surface");
Check(!(verified with { Draw = render with { Presents = 119 } }).Windowless, "inconsistent surface clock");
foreach (var bad in new[] {
    proof with { Schema = 2 }, proof with { Requests = 0 }, proof with { Width = 0 }, proof with { Height = 0 },
    proof with { Generation = 0 }, proof with { OutputIsNull = 0 }, proof with { LiveGameWindows = 1 }, proof with { Frame = 0 } })
    Check(!(verified with { Surface = bad }).Windowless, "incomplete or windowed report");
var lease = new RenderLease();
bool value = false;
int writes = 0;
void Write(bool v) { value = v; writes++; }
void Tick(long t, bool ready = true, int id = 1) => lease.Observe(t, ready ? IdleScene.World : IdleScene.None, id, value, Write);
string? Pause(long t, int seconds = 10) => lease.Pause(t, seconds, 1, value, Write);
Tick(0);
Check(Pause(2999) != null && !value, "startup grace");
Tick(3000);
Check(Pause(3000, 301) != null && Pause(3000, 0) != null && writes == 0, "duration limits");
Check(Pause(3000) == null && value && lease.Owns, "pause");
Tick(12999);
Check(value && lease.Remaining(12999) == 1, "still paused");
Tick(13000);
Check(!value && !lease.Owns && writes == 2, "auto restore");
value = true;
Tick(13001);
Check(Pause(13002) != null && writes == 2, "external owner");
lease.Release(1, true, Write);
Check(value && writes == 2, "external flag preserved");
value = false;
Tick(14000);
Check(Pause(14000) == null, "resumed");
Tick(14001, false);
Check(!value && writes == 4, "loading restores");
Tick(16000);
Check(Pause(18000) != null, "grace after transition");
Check(Pause(19000) == null && Pause(24000) == null && writes == 5, "renew");
Tick(25000, true, 2);
Check(value && !lease.Owns && writes == 5, "manager replaced");
value = false;
Tick(26000, false, 0);
Check(lease.State == "unavailable", "no manager");
Tick(27000);
Check(Pause(30000) == null, "ready again");
value = false;
Tick(30100);
Check(!lease.Owns && writes == 6, "external release respected");
Tick(30200);
Check(Pause(30200) == null, "pause before dispose");
lease.Release(1, value, Write);
Check(!value && !lease.Owns, "unload restores");

Check(PreviewClock.Active(2501, 1) && !PreviewClock.Active(2502, 1) && !PreviewClock.Active(5, 5)
    && !PreviewClock.Active(0, 50) && !PreviewClock.Active(-1, 0), "viewer deadline matches native limits");
// A small mapping also proves the reader never asks for a full 4K view.
using (var map = MemoryMappedFile.CreateNew(null, 64 + 4 * 800 * 600))
using (var publisher = map.CreateViewAccessor())
using (var reader = new FrameReader(map))
{
    void Publish(int sequence, int width, int height)
    {
        publisher.Write(12, width);
        publisher.Write(16, height);
        publisher.Write(64, (byte)sequence);
        publisher.Write(8, sequence);
    }
    Publish(2, 40, 30);
    reader.Request();
    Check(PreviewClock.Active(publisher.ReadInt64(0)), "heartbeat uses the renderer clock");
    Check(!reader.TryRead(out _, out _) && reader.Buffer.Length == 0, "no stale first frame or allocation");
    Publish(3, 40, 30);
    Check(!reader.TryRead(out _, out _), "ignore in-progress preview");
    Publish(4, 40, 30);
    Check(reader.TryRead(out int w, out int h) && w == 40 && h == 30 &&
        reader.Buffer.Length == 4800 && reader.Buffer[0] == 4, "read exact preview extent");
    var buffer = reader.Buffer;
    reader.Request();
    Publish(6, 40, 30);
    Check(reader.TryRead(out _, out _) && buffer == reader.Buffer && buffer[0] == 6, "reuse preview buffer");
    Publish(8, 800, 600);
    Check(reader.TryRead(out _, out _) && reader.Buffer.Length == 1920000, "grow preview");
    Publish(10, 40, 30);
    Check(reader.TryRead(out _, out _) && reader.Buffer.Length == 4800, "shrink preview");
    Publish(12, 3841, 20);
    Check(!reader.TryRead(out _, out _), "invalid size rejected");
    reader.Stop();
    Check(publisher.ReadInt64(0) == 0 && reader.Buffer.Length == 0, "minimize releases demand and buffer");
    Publish(14, 40, 30);
    reader.Request();
    Check(!reader.TryRead(out _, out _), "resume waits for fresh frame");
    Publish(16, 40, 30);
    Check(reader.TryRead(out _, out _) && reader.Buffer[0] == 16, "resume gets fresh frame");
}

var idle = new RenderLease();
void IdleTick(long now, bool requested = true, bool safe = true)
{
    idle.Observe(now, safe ? IdleScene.World : IdleScene.None, 1, value, Write);
    idle.UpdateIdle(now, requested, 1, value, Write);
}
IdleTick(0);
IdleTick(2999);
Check(!value, "idle grace period");
IdleTick(3000);
Check(value && idle.Owns && idle.State == "idle3d", "verified idle windowless pause");
IdleTick(5100);
Check(value && idle.Remaining(5100) == 4000, "idle renewal");
IdleTick(5200, false);
Check(!value && !idle.Owns, "preview wakes rendering immediately");
IdleTick(5300);
IdleTick(8200);
Check(!value, "preview close grace period");
IdleTick(8300);
Check(value, "pause after viewer closes");
IdleTick(8400, safe: false);
Check(!value && !idle.Owns, "unsafe state clears idle pause");
IdleTick(9000);
IdleTick(12000);
idle.OverrideIdle();
IdleTick(12001);
IdleTick(19000);
Check(!value && !idle.Owns, "manual override stays in effect");
idle = new RenderLease();
value = true;
IdleTick(0);
IdleTick(3000);
IdleTick(3200, false);
Check(value && !idle.Owns, "preview leaves external 3D flag alone");
value = false;
IdleTick(4000);
IdleTick(7100);
value = false;
IdleTick(7200);
IdleTick(11000);
Check(!value && !idle.Owns, "do not fight an external release");

var lobby = new RenderLease();
void LobbyTick(long now, IdleScene scene, bool viewer = false)
{
    lobby.Observe(now, scene, 1, value, Write);
    lobby.UpdateIdle(now, !viewer, 1, value, Write);
}
LobbyTick(0, IdleScene.Disconnected);
LobbyTick(2999, IdleScene.Disconnected);
Check(!value, "disconnect needs grace");
LobbyTick(3000, IdleScene.Disconnected);
Check(value && lobby.Owns && lobby.State == "idle3d", "disconnect auto pause");
Check(lobby.ShouldPace(3000, null), "disconnected scene permits idle pacing");
Check(lobby.Pause(3100, 5, 1, true, Write) != null, "no manual pause on disconnect");
LobbyTick(3200, IdleScene.Title);
Check(!value && !lobby.Owns, "idle scene transition releases old pause");
LobbyTick(6100, IdleScene.Title);
Check(!value, "new scene has independent grace");
LobbyTick(6200, IdleScene.Title);
Check(value && lobby.Owns, "stable title auto pause");
LobbyTick(6300, IdleScene.Title, viewer: true);
Check(!value && !lobby.Owns, "preview wakes title");
Check(!lobby.ShouldPace(6300, null), "no pacing while viewing");
LobbyTick(6500, IdleScene.Title);
LobbyTick(9600, IdleScene.Title);
LobbyTick(9700, IdleScene.None);
Check(!value && !lobby.Owns, "connection or character select leaves auto pause");
LobbyTick(9800, IdleScene.Title);
LobbyTick(13000, IdleScene.Title);
LobbyTick(13100, IdleScene.World);
Check(!value && lobby.Pause(13100, 5, 1, value, Write) != null, "no grace carried into world");
LobbyTick(16200, IdleScene.World);
Check(value && lobby.Owns, "idle world still eligible");
var pose = new Vector4(1, 2, 3, 0);
Check(!lobby.ShouldPace(16200, pose), "stationary grace begins");
LobbyTick(19100, IdleScene.World);
Check(!lobby.ShouldPace(19100, pose), "wait for stable position");
LobbyTick(19200, IdleScene.World);
Check(lobby.ShouldPace(19200, pose), "stationary world permits pacing");
Check(!lobby.ShouldPace(19300, pose + Vector4.UnitX), "moving resets pacing");
Check(!lobby.ShouldPace(19400, pose + Vector4.UnitW), "turning resets pacing");
Check(!lobby.ShouldPace(19500, null), "non-normal condition resets pacing");
LobbyTick(19600, IdleScene.None);
Check(!lobby.ShouldPace(19600, null), "no pacing during scene transitions");

using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
int seen = 0;
var serve = Wire.Listen(Environment.ProcessId, (cmd, token) =>
{
    Interlocked.Increment(ref seen);
    return Task.FromResult(new Reply(true, cmd.ToString(), null));
}, ex => throw ex, cts.Token);
foreach (int v in new[] { -1, 0, 1, 300, 301, -2, int.MaxValue, 999, 1000, 1001, 1300, 1301 })
{
    var result = await Wire.Query(Environment.ProcessId, v, cts.Token);
    Check(v is >= -1 and <= 300 or >= 1001 and <= 1300 ? result.Ok && result.Error == v.ToString() : !result.Ok, "wire limits " + v);
}
Check(seen == 6, "invalid commands never dispatched");
foreach (var op in new[] { RenderCommand.HoldStart, RenderCommand.HoldExtend, RenderCommand.HoldEnd })
{
    Check(!(await Wire.Query(Environment.ProcessId, op, cts.Token)).Ok, "zero owner rejected");
    Check((await Wire.Query(Environment.ProcessId, op | 42, cts.Token)).Ok, "valid hold operation");
}
Check(seen == 9, "no empty owner dispatch");
// Legacy session and gameplay requests must never reach the render handler.
foreach (int retired in Enumerable.Range(-111, 12).Append(-200).Append(-210))
    Check(!(await Wire.Query(Environment.ProcessId, retired, cts.Token)).Ok && seen == 9,
        "gameplay command rejected: " + retired);
Check(RenderCommand.BlankDuration(2001) == 1 && RenderCommand.BlankDuration(2300) == 300 &&
    RenderCommand.IsBlank(2001) && RenderCommand.IsBlank(2300) && !RenderCommand.IsBlank(2000) && !RenderCommand.IsBlank(2301), "visible blank bounds");
cts.Cancel();
await serve.WaitAsync(TimeSpan.FromSeconds(1));
Check(Terrain.Find("../bad") == null, "map key checked");
foreach (var bytes in new[] { new byte[12], "NVMD"u8.ToArray() })
{
    try { Terrain.Parse(new MemoryStream(bytes), "", "", false); Check(false, "bad mesh"); }
    catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { count++; }
}
if (args.Length == 1)
{
    var terrain = Terrain.Find(args[0]) ?? throw new InvalidDataException("no local map");
    int polygons = 0;
    float minY = float.MaxValue, maxY = float.MinValue, distance = float.MaxValue;
    var a = terrain.Packed;
    for (int i = 0; i < a.Length;)
    {
        int corners = (int)a[i++];
        if (corners < 3 || corners > 32) throw new InvalidDataException("bad corners");
        polygons++;
        for (int j = 0; j < corners; j++)
        {
            float x = a[i++], y = a[i++], z = a[i++];
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
            distance = Math.Min(distance, MathF.Sqrt(MathF.Pow(x - 25.41f, 2) + MathF.Pow(y - 1.2f, 2) + MathF.Pow(z - 32.82f, 2)));
        }
    }
    Console.WriteLine($"v{terrain.Version} {terrain.Variant} {polygons} walkable polygons, {a.Length * 4} bytes, y {minY:F1}..{maxY:F1}, nearest {distance:F2}");
    Check(polygons > 0, "live mesh");
    if (Directory.Exists("artifacts/view-test"))
        File.WriteAllBytes("artifacts/view-test/surface.bin", System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan()).ToArray());
}
var title = new World(1, 1, 1, DateTimeOffset.UtcNow, "title", 0, "", null, null, [], [], [],
    [new("MovieStaffList", [])], null, new("normal", false, false, 0, null), [], 0, null);
Check(title.LobbyScreen == "title-movie", "movie is distinct from title menu");
Check((title with { Dialogs = [] }).LobbyScreen == "unknown", "no menu evidence");
Check((title with { Phase = "world" }).LobbyScreen == null, "no lobby during gameplay");
Check((title with { Dialogs = [new("LobbyWKT", []), new("_CharaSelectListMenu", [])] }).LobbyScreen == "login-wait", "queue status");
World SurfaceSample(int step)
{
    return title with
    {
        Phase = "world", TerritoryId = 1, Frame = 200 + step, Dialogs = [],
        Player = new Hero(new Point(0, 0, 0), 0, "TEST", 1, 1, 1, 1, 1, null, []),
        Graphics = verified with
        {
            Draw = render with { Presents = 120u + (uint)step },
            Surface = proof with { Frame = 120u + (uint)(step / 15 * 15) }
        }
    };
}
var liveSurface = new SurfaceCheck.Sequence();
Check(!Enumerable.Range(0, 19).Any(i => liveSurface.Accept(SurfaceSample(i))) && liveSurface.Accept(SurfaceSample(19)),
    "20 distinct world samples with live presents");
var frozenSurface = new SurfaceCheck.Sequence();
Check(!Enumerable.Range(0, 45).Any(i => frozenSurface.Accept(SurfaceSample(0) with { Frame = i + 1 })),
    "frozen renderer cannot pass with a live framework");
var frozenWorld = new SurfaceCheck.Sequence();
Check(!Enumerable.Range(0, 45).Any(i => frozenWorld.Accept(SurfaceSample(i) with { Frame = 1 })),
    "frozen framework cannot pass with a live renderer");
foreach (var unexpected in new[] {
    SurfaceSample(0) with { TerritoryId = 2 }, SurfaceSample(0) with { Player = null },
    SurfaceSample(0) with { Missing = ["scene"] }, SurfaceSample(0) with { Frame = 1 },
    SurfaceSample(0) with { Graphics = verified with { Surface = proof with { Generation = 2 } } },
    SurfaceSample(0) with { Graphics = verified with { Surface = proof with { Requests = 2 } } } })
{
    var sequence = new SurfaceCheck.Sequence();
    sequence.Accept(SurfaceSample(0));
    ExpectRefusal(() => sequence.Accept(unexpected), "refuse incomplete or changed windowless scene");
}
void ExpectRefusal(Action act, string scenario)
{
    try { act(); Check(false, scenario); }
    catch (InvalidOperationException) { Check(true, scenario); }
}
await SessionTests.Verify(Check);
await DrawCheckTests.Verify(Check);
Console.WriteLine($"{count} checks passed");
