namespace XIVHeadless;

// Scripted local snapshots only. There is no game, login form or launcher.
internal static class JoinWorldTests
{
    public static async Task Verify(World title, Action<bool, string> check)
    {
        foreach (string scenario in new[] { "success", "dialog", "changed", "unverified", "reload" })
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            int pid = Environment.ProcessId;
            int index = 0;
            List<LobbyRequest> requests = [];
            var device = new DrawStats("hardware", false, 1, 1, 0, 0, 0);
            var input = title with
            {
                Pid = pid,
                Graphics = title.Graphics with { Draw = scenario == "unverified" ? null : device }
            };
            var menu = input with { Dialogs = [new("_TitleMenu", [])] };
            var list = input with { Dialogs = [new("_CharaSelectListMenu", [])] };
            var prompt = input with { Dialogs = [new("SelectYesno", []), new("_CharaSelectListMenu", [])] };
            var notice = list with { Dialogs = [new("SelectOk", []), new("_CharaSelectListMenu", []), new("CharaSelect", [])] };
            var queued = input with { Dialogs = [new("LobbyWKT", [])] };
            var world = input with
            {
                Phase = "world",
                Dialogs = [],
                Player = new(new(0, 0, 0), 0, "PLD", 50, 1, 1, 0, 0, null, [])
            };
            World[] steps = scenario switch
            {
                "dialog" => [prompt, prompt],
                "changed" => [list, list],
                "reload" or "unverified" => [menu, menu],
                _ => [input, input, menu, menu, list, list, list, prompt, prompt, notice, notice, queued, queued,
                    input with { Phase = "loading", Dialogs = [] }, world, world]
            };
            var server = Wire.Listen(pid, (command, _) =>
            {
                if (command != Wire.Snapshot || index >= steps.Length)
                    return Task.FromResult(new Reply(false, "Unexpected poll.", null));
                var sample = steps[index++] with { Frame = scenario == "reload" && index == 2 ? 0 : index };
                return Task.FromResult(new Reply(true, null, sample));
            }, ex => throw ex, timeout.Token, (stage, name, _) =>
            {
                requests.Add(stage);
                if (name != "Valid Example" || scenario == "changed")
                    return Task.FromResult(new Reply(false, "Character menu changed.", null));
                var action = stage switch
                {
                    LobbyRequest.Start => EntryAction.Start,
                    LobbyRequest.Select => EntryAction.Focus,
                    LobbyRequest.Choose => EntryAction.Choose,
                    LobbyRequest.Confirm => EntryAction.Confirm,
                    LobbyRequest.Verify => EntryAction.Arrived,
                    _ => EntryAction.None
                };
                return Task.FromResult(new Reply(true, null, null, action.ToString(), action));
            });
            string? refusal = null;
            try { await JoinWorld.Run(pid, "Valid Example", timeout.Token); }
            catch (InvalidOperationException ex) { refusal = ex.Message; }
            finally
            {
                timeout.Cancel();
                await server.WaitAsync(TimeSpan.FromSeconds(2));
            }
            check(scenario switch
            {
                "dialog" => refusal == "Unexpected prompt. Nothing confirmed." && requests.Count == 0,
                "changed" => refusal == "Character menu changed." && requests.SequenceEqual([LobbyRequest.Select]),
                "reload" => refusal?.Contains("reloaded") == true && requests.Count == 0,
                "unverified" => refusal?.Contains("verified test device") == true && requests.Count == 0,
                _ => refusal == null && index == steps.Length && requests.SequenceEqual([
                    LobbyRequest.Start, LobbyRequest.Select, LobbyRequest.Choose, LobbyRequest.Confirm, LobbyRequest.Verify])
            }, "join over pipe " + scenario);
        }
    }
}
