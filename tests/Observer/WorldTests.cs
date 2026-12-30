namespace XIVHeadless;

internal static class WorldTests
{
    internal static void Verify(Action<bool, string> check)
    {
        check(WorldStatus.Sample(4, false, false, 100) == new WorldStatus(4, 0, WorldPhase.Title),
            "stale player at title does not count");
        check(WorldStatus.Sample(5, false, true, null).Phase == WorldPhase.Loading,
            "area transition without player");
        check(WorldStatus.Sample(6, true, true, 100).Territory == 0,
            "old player during loading does not count");
        check(WorldStatus.Sample(7, true, false, null).Phase == WorldPhase.Loading,
            "logged in without local player");
        check(WorldStatus.Sample(8, true, false, 0).Phase == WorldPhase.Loading,
            "local player without valid territory");
        check(WorldStatus.Sample(9, true, false, 100) == new WorldStatus(9, 100, WorldPhase.World),
            "valid player and territory");
        check(WorldStatus.Sample(10, true, false, 0).PhaseName == "loading", "no world snapshot without a territory");
        check(WorldStatus.Sample(11, false, false, 100).PhaseName == "title", "no world snapshot after logout");
        check(WorldStatus.Sample(12, true, false, 100).PhaseName == "world", "valid world snapshot");

        var title = new World(1, 1, 1, DateTimeOffset.UtcNow, "title", 0, "", null, null, [], [], [],
            [new("MovieStaffList", [])], null, new("normal", false, false, 0, null), [], 0, null);
        check(title.LobbyScreen == "title-movie", "movie is distinct from title menu");
        check((title with { Dialogs = [] }).LobbyScreen == "unknown", "no menu evidence");
        check((title with { Phase = "world" }).LobbyScreen == null, "no lobby during gameplay");
        check((title with { Dialogs = [new("LobbyWKT", []), new("_CharaSelectListMenu", [])] }).LobbyScreen == "login-wait", "queue status");

#if TEST_DIALOG_TEXT
        check(DialogText.Allowed("Talk") && DialogText.Allowed("CutSceneSelectString"), "read supported dialogue");
        check(!DialogText.Allowed("Dialogue") && !DialogText.Allowed("ChatLog") && !DialogText.Allowed("_CharaSelectListMenu"),
            "exclude arbitrary UI text");
        object nativeLabel = new Lumina.Text.ReadOnly.ReadOnlySeString("客室に移動する");
        check(DialogText.Read(nativeLabel) == "客室に移動する", "read a boxed in-game string");
        check(DialogText.Read("plain") == "plain", "read wide text");
        check(DialogText.Read(true) == null && DialogText.Read(42) == null && DialogText.Read(null) == null,
            "skip non-text dialog values");
#endif

        VerifySurface(check, title);
    }

    private static void VerifySurface(Action<bool, string> check, World title)
    {
        var proof = new SurfaceReport(1, 1, 1280, 720, 1, 1, 0, 120);
        var render = new DrawStats("warp", false, 134, 10, 0, 0, 0);
        var verified = new Graphics("normal", false, false, 0, null, ActiveAdapter: "1414:008C", Draw: render, Surface: proof);
        check(verified.Windowless, "fresh composition evidence");
        check(!(verified with { Surface = null }).Windowless, "missing surface");
        check(!(verified with { ActiveAdapter = "0000:0000" }).Windowless, "wrong adapter");
        check(!(verified with { HiddenByPlugin = true }).Windowless, "hidden is not windowless");
        check(!(verified with { Draw = null }).Windowless, "missing frame clock");
        check(!(verified with { Draw = render with { Backend = "hardware" } }).Windowless, "wrong backend");
        check(!(verified with { Draw = render with { Presents = 135 } }).Windowless, "stale surface");
        check(!(verified with { Draw = render with { Presents = 119 } }).Windowless, "inconsistent surface clock");

        var textureProof = proof with { Schema = 2 };
        var textureDraw = render with { Backend = "texture" };
        var offscreen = verified with { Draw = textureDraw, ActiveAdapter = "106B:0001", Surface = textureProof };
        check(offscreen.Windowless, "offscreen texture with a live hardware adapter");
        foreach (var invalid in new[] { "1414:008C", "0000:0000", "bad", "none:none", null })
            check(!(offscreen with { ActiveAdapter = invalid }).Windowless, "reject invalid texture adapter");
        foreach (var invalid in new[] {
            offscreen with { Surface = proof }, offscreen with { Surface = textureProof with { Schema = 3 } },
            offscreen with { Surface = textureProof with { LiveGameWindows = 1 } },
            offscreen with { Surface = textureProof with { OutputIsNull = 0 } },
            offscreen with { Draw = render }, offscreen with { Draw = textureDraw with { Presents = 135 } },
            offscreen with { HiddenByPlugin = true } })
            check(!invalid.Windowless, "reject incomplete or inconsistent texture evidence");
        foreach (var bad in new[] {
            proof with { Schema = 2 }, proof with { Requests = 0 }, proof with { Width = 0 }, proof with { Height = 0 },
            proof with { Generation = 0 }, proof with { OutputIsNull = 0 }, proof with { LiveGameWindows = 1 }, proof with { Frame = 0 } })
            check(!(verified with { Surface = bad }).Windowless, "incomplete or windowed report");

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
        check(!Enumerable.Range(0, 19).Any(i => liveSurface.Accept(SurfaceSample(i))) && liveSurface.Accept(SurfaceSample(19)),
            "20 distinct world samples with live presents");
        var frozenSurface = new SurfaceCheck.Sequence();
        check(!Enumerable.Range(0, 45).Any(i => frozenSurface.Accept(SurfaceSample(0) with { Frame = i + 1 })),
            "frozen renderer cannot pass with a live framework");
        var frozenWorld = new SurfaceCheck.Sequence();
        check(!Enumerable.Range(0, 45).Any(i => frozenWorld.Accept(SurfaceSample(i) with { Frame = 1 })),
            "frozen framework cannot pass with a live renderer");

        foreach (var unexpected in new[] {
            SurfaceSample(0) with { TerritoryId = 2 }, SurfaceSample(0) with { Player = null },
            SurfaceSample(0) with { Missing = ["scene"] }, SurfaceSample(0) with { Frame = 1 },
            SurfaceSample(0) with { Graphics = offscreen },
            SurfaceSample(0) with { Graphics = verified with { Surface = proof with { Generation = 2 } } },
            SurfaceSample(0) with { Graphics = verified with { Surface = proof with { Requests = 2 } } } })
        {
            var sequence = new SurfaceCheck.Sequence();
            sequence.Accept(SurfaceSample(0));
            ExpectRefusal(() => sequence.Accept(unexpected), "refuse incomplete or changed windowless scene");
        }
        void ExpectRefusal(Action act, string scenario)
        {
            try { act(); check(false, scenario); }
            catch (InvalidOperationException) { check(true, scenario); }
        }
    }
}
