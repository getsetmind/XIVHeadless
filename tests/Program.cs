using XIVHeadless;

int count = 0;
void Check(bool valid, string name)
{
    if (!valid) throw new Exception(name);
    count++;
}
#if TEST_DIALOG_TEXT
object nativeLabel = new Lumina.Text.ReadOnly.ReadOnlySeString("客室に移動する");
Check(DialogText.Read(nativeLabel) == "客室に移動する", "read a boxed in-game string");
Check(DialogText.Read("plain") == "plain", "read wide text");
Check(DialogText.Read(true) == null && DialogText.Read(42) == null && DialogText.Read(null) == null,
    "skip non-text dialog values");
#endif
const string exitPrompt = "Log out and exit?\nConfirm action.";
Check(TrialShutdown.Matches("Log out and exit? Confirm action.", exitPrompt), "shutdown allows formatting only");
Check(!TrialShutdown.Matches("Cancel queue, log out and exit? Confirm action.", exitPrompt), "do not drop a queue");
Check(!TrialShutdown.Matches("Exit?", exitPrompt), "do not accept generic exit");
Check(!TrialShutdown.Matches(exitPrompt + " Also change settings?", exitPrompt), "do not accept an extended prompt");
Check(!TrialShutdown.Matches(" ", "\t\n"), "missing localized prompt");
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
Check(Wire.IsCharacterName("Valid Example"), "valid character name");
Check(Wire.IsCharacterName("Val'id Ex-Ample"), "allowed name punctuation");
foreach (var name in new[] { "", "123456", "NoSpace", "Too Many Words", "a b", "Name  Last",
    "Name Last\n", "Name/Path Last", "ReallyLongCharacterName Last", "Name Last!" })
    Check(!Wire.IsCharacterName(name), "lobby rejects invalid data");
var lease = new RenderLease();
bool value = false;
int writes = 0;
void Write(bool v) { value = v; writes++; }
void Tick(long t, bool ready = true, int id = 1) => lease.Observe(t, ready, id, value, Write);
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
foreach (var op in new[] { Wire.HoldStart, Wire.HoldExtend, Wire.HoldEnd })
{
    Check(!(await Wire.Query(Environment.ProcessId, op, cts.Token)).Ok, "zero owner rejected");
    Check((await Wire.Query(Environment.ProcessId, op | 42, cts.Token)).Ok, "valid hold operation");
}
Check(seen == 9, "no empty owner dispatch");
Check(!(await Wire.Query(Environment.ProcessId, Wire.ExitWindowless - 1, cts.Token)).Ok &&
      !(await Wire.Query(Environment.ProcessId, Wire.ExitWindowless + 1, cts.Token)).Ok && seen == 9,
      "closed command range");
var exitReply = await Wire.Query(Environment.ProcessId, Wire.ExitWindowless, cts.Token);
Check(exitReply.Ok && exitReply.Error == Wire.ExitWindowless.ToString() && seen == 10, "windowless exit reaches handler once");
Check(!(await Wire.Query(Environment.ProcessId, (int)LobbyRequest.ExitWarp, cts.Token, "Valid Example")).Ok &&
    seen == 10, "ordinary trial shutdown requires the named character handler");
foreach (var step in Enum.GetValues<LobbyRequest>().Where(r => Wire.IsInn((int)r)))
    Check(!(await Wire.Query(Environment.ProcessId, (int)step, cts.Token, "Valid Example")).Ok &&
        seen == 10, "inn operation requires named handler: " + step);
Check(!Wire.IsInn((int)LobbyRequest.ExitWarp) && !Wire.IsInn((int)LobbyRequest.InnEnter - 1) &&
    !Wire.IsInn(-210), "closed named inn range");
Check(Wire.BlankDuration(2001) == 1 && Wire.BlankDuration(2300) == 300 &&
    Wire.IsBlank(2001) && Wire.IsBlank(2300) && !Wire.IsBlank(2000) && !Wire.IsBlank(2301), "visible blank bounds");
Check(!(await Wire.Query(Environment.ProcessId, Wire.Enter, cts.Token, "Valid Example")).Ok, "no lobby by default");
cts.Cancel();
await serve.WaitAsync(TimeSpan.FromSeconds(1));
using (var narrow = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
{
    var endpoint = Wire.Listen(Environment.ProcessId, (command, cancellation) => throw new Exception("wrong handler"),
        ex => throw ex, narrow.Token,
        (stage, name, cancellation) => Task.FromResult(new Reply(name == "Valid Example", null, null, stage.ToString())));
    foreach (var stage in Enum.GetValues<LobbyRequest>())
    {
        var step = await Wire.Query(Environment.ProcessId, (int)stage, narrow.Token, "Valid Example");
        Check(step is { Ok: true, World: null } && step.Step == stage.ToString(), "lobby stage " + stage);
    }
    foreach (int unknown in new[] { (int)LobbyRequest.Single + 1, (int)LobbyRequest.InnEnter - 1 })
        Check(!(await Wire.Query(Environment.ProcessId, unknown, narrow.Token)).Ok, "no unknown lobby request");
    narrow.Cancel();
    await endpoint.WaitAsync(TimeSpan.FromSeconds(1));
}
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
var menu = title with { Dialogs = [new("_TitleMenu", [])] };
var characters = title with { Dialogs = [new("_CharaSelectListMenu", [])] };
var prompt = title with { Dialogs = [new("SelectYesno", []), new("_CharaSelectListMenu", [])] };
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
Check(InnChoice.Find(["旅館「とまり木」とは？", "客室に移動する", "キャンセル"]) == 1, "specific room choice, not index zero");
Check(InnChoice.Find(["旅館「とまり木」とは？", "キャンセル"]) == -1, "information-only menu");
Check(InnChoice.Find(["客室に移動する", "客室に移動する"]) == -1, "duplicate room labels");
Check(InnChoice.Find(["客室に移動する（100ギル）", "やめる"]) == -1, "no changed terms");
Check(InnChoice.Find(["客室に移動する"]) == -1 && InnChoice.Find([]) == -1, "missing menu");
var joining = new JoinWorld();
void ExpectRefusal(Action act, string scenario)
{
    try { act(); Check(false, scenario); }
    catch (InvalidOperationException) { Check(true, scenario); }
}
Check(joining.Next(title) == null, "do not skip movie");
Check(joining.Next(menu with { Dialogs = [new("Title", [])] }) == null, "wait for ready title menu");
Check(joining.Next(characters with { Dialogs = [new("CharaSelect", [])] }) == null, "wait for character list");
Check(joining.Next(menu with { Phase = "loading" }) == null, "loading blocks start");
Check(joining.Next(menu with { Dialogs = [new("LobbyWKT", []), new("_CharaSelectListMenu", [])] }) == null, "no queue operations");
ExpectRefusal(() => joining.Next(prompt), "foreign prompt");
ExpectRefusal(() => joining.Next(menu with { Missing = ["dialog.SelectYesno"] }), "partial snapshot");
foreach (var dialog in new[] { "Error", "SelectOk", "Dialogue", "TitleDCWorldMap" })
    ExpectRefusal(() => joining.Next(menu with { Dialogs = [new(dialog, []), new("_TitleMenu", [])] }), "stop at " + dialog);
Check(joining.Next(menu) == LobbyRequest.Start, "start when title ready");
joining.Record(EntryAction.Start);
Check(joining.Next(menu) == null, "no repeat start");
ExpectRefusal(() => joining.Record(EntryAction.Start), "duplicate start");
Check(joining.Next(characters) == LobbyRequest.Select, "ready to select");
joining.Record(EntryAction.Focus);
Check(joining.Next(characters) == LobbyRequest.Choose, "verify focused row");
ExpectRefusal(() => joining.Next(prompt), "no prompt after focus");
ExpectRefusal(() => joining.Record(EntryAction.Focus), "no repeat focus");
joining.Record(EntryAction.Choose);
Check(joining.Next(characters) == null, "no repeat selection");
ExpectRefusal(() => joining.Next(menu with { Dialogs = [new("SelectYesno", []), new("_TitleMenu", [])] }), "wrong prompt location");
Check(joining.Next(prompt) == LobbyRequest.Confirm, "prompt after selection");
var notice = characters with { Dialogs = [new("SelectOk", []), new("_CharaSelectListMenu", []), new("CharaSelect", [])] };
ExpectRefusal(() => joining.Next(notice), "notice before login");
joining.Record(EntryAction.Confirm);
Check(joining.Next(notice) == null && joining.Next(notice) == null, "do not touch queue notice after login");
ExpectRefusal(() => joining.Next(notice with { Dialogs = [.. notice.Dialogs, new("Error", [])] }), "queue with error");
ExpectRefusal(() => joining.Next(notice with { Dialogs = [.. notice.Dialogs, new("SelectYesno", [])] }), "queue with prompt");
Check(joining.Next(prompt) == null, "no repeat confirmation");
Check(joining.Next(menu with { Phase = "world", Player = null }) == null, "wait for player");
Check(joining.Next(menu with { Phase = "world", Player = new(new(0, 0, 0), 0, "PLD", 1, 1, 1, 0, 0, null, []) }) == LobbyRequest.Verify, "world only verifies name");
var alreadySelected = new JoinWorld();
alreadySelected.Record(EntryAction.Choose);
Check(alreadySelected.Next(prompt) == LobbyRequest.Confirm, "start at character list");
await JoinWorldTests.Verify(title, Check);
await DrawCheckTests.Verify(Check);
Console.WriteLine($"{count} checks passed");
