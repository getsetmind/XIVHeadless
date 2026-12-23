using System.Diagnostics;

namespace XIVHeadless;

// Runs in the foreground after the launcher has authenticated. The plugin
// checks live game state independently before each narrow request.
internal sealed class JoinWorld
{
    private EntryAction last;

    internal void Record(EntryAction completed)
    {
        bool valid = completed switch
        {
            EntryAction.Start => last == EntryAction.None,
            EntryAction.Focus => last is EntryAction.None or EntryAction.Start,
            EntryAction.Choose => last is EntryAction.None or EntryAction.Start or EntryAction.Focus,
            EntryAction.Confirm => last == EntryAction.Choose,
            EntryAction.Arrived => true,
            _ => false
        };
        if (!valid) throw new InvalidOperationException("Unexpected lobby transition.");
        last = completed;
    }

    internal LobbyRequest? Next(World w)
    {
        if (w.Phase == "world") return w.Player != null ? LobbyRequest.Verify : null;
        if (w.Phase is not "title" || w.LobbyScreen is "loading" or "login-wait" or "connecting") return null;
        if (w.Missing.Any(s => s.StartsWith("dialog.", StringComparison.Ordinal)))
            throw new InvalidOperationException("Incomplete lobby snapshot. Nothing requested.");
        // A queued login can temporarily show SelectOk on the character list.
        // Wait for it to disappear on its own. Never dismiss it or resubmit login.
        if (last == EntryAction.Confirm && w.LobbyScreen == "character-select" &&
            w.Dialogs.Any(d => d.Addon == "SelectOk") &&
            w.Dialogs.All(d => d.Addon is "SelectOk" or "_CharaSelectListMenu" or "CharaSelect"))
            return null;
        if (w.Dialogs.Any(d => d.Addon is "SelectOk" or "Dialogue" or "Error" or "TitleDCWorldMap"))
            throw new InvalidOperationException("A game dialog requires manual review.");
        if (w.Dialogs.Any(d => d.Addon == "SelectYesno"))
        {
            if (last == EntryAction.Confirm) return null;
            if (last != EntryAction.Choose || w.LobbyScreen != "character-select")
                throw new InvalidOperationException("Unexpected prompt. Nothing confirmed.");
            return LobbyRequest.Confirm;
        }
        return w.LobbyScreen switch
        {
            "title" when last == EntryAction.None && w.Dialogs.Any(d => d.Addon == "_TitleMenu") => LobbyRequest.Start,
            "character-select" when w.Dialogs.Any(d => d.Addon == "_CharaSelectListMenu") => last switch
            {
                EntryAction.None or EntryAction.Start => LobbyRequest.Select,
                EntryAction.Focus => LobbyRequest.Choose,
                _ => null
            },
            _ => null
        };
    }

    internal static async Task Run(int pid, string character, CancellationToken stop)
    {
        if (!Wire.IsCharacterName(character)) throw new ArgumentException("Invalid character name.");
        var plan = new JoinWorld();
        var clock = Stopwatch.StartNew();
        string? previous = null;
        long lastFrame = -1;
        while (clock.Elapsed < TimeSpan.FromMinutes(12))
        {
            var result = await Wire.Query(pid, Wire.Snapshot, stop);
            if (result is not { Ok: true, World: { } w }) throw new InvalidOperationException(result.Error ?? "No world data.");
            if (w.Frame < lastFrame) throw new InvalidOperationException("The game plugin reloaded. Check current state.");
            var state = (w.LobbyScreen ?? w.Phase) + (w.Dialogs.Any(d => d.Addon == "SelectYesno") ? " (prompt)" :
                w.Dialogs.Any(d => d.Addon == "SelectOk") ? " (notice)" : "");
            if (state != previous)
            {
                Console.WriteLine($"Lobby: {state}");
                previous = state;
            }
            else if (w.Frame > lastFrame && plan.Next(w) is { } request)
            {
                if (!w.Graphics.NullVerified && w.Graphics.Draw == null)
                    throw new InvalidOperationException("Not a verified test device.");
                var step = await Wire.Query(pid, (int)request, stop, character);
                if (!step.Ok) throw new InvalidOperationException(step.Error ?? "Lobby action refused.");
                plan.Record(step.Action);
                Console.WriteLine(step.Step);
                if (step.Action == EntryAction.Arrived) return;
                await Task.Delay(2300, stop);
            }
            lastFrame = w.Frame;
            await Task.Delay(500, stop);
        }
        throw new InvalidOperationException("Lobby wait expired. The game is left running.");
    }
}
