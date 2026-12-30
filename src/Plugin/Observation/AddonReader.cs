using Dalamud.Game.NativeWrapper;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace XIVHeadless;

internal sealed class AddonReader(IGameGui gui, bool knownLayout)
{
    private static readonly string[] DialogNames = ["Talk", "SelectString", "CutSceneSelectString",
        "SelectIconString", "SelectYesno", "Request", "ContentsFinderConfirm", "JournalResult", "Shop",
        "SelectOk", "Dialogue", "Error"];

    internal Dialog[] Dialogs(WorldPhase phase, List<string> missing)
    {
        if (phase == WorldPhase.Loading) return [];
        List<Dialog> dialogs = [];
        foreach (var name in phase == WorldPhase.Title ? Lobby.Names : DialogNames)
        {
            try
            {
                var addon = gui.GetAddonByName(name, 1);
                if (addon.IsNull || !addon.IsReady || !addon.IsVisible) continue;
                // Never read the login form, character list or chat text.
                string[] lines = phase switch
                {
                    WorldPhase.Title when knownLayout && name == "Dialogue" && Lobby.IsDisconnected(addon) => ["90002"],
                    WorldPhase.World when DialogText.Allowed(name) => ReadLines(addon),
                    _ => []
                };
                dialogs.Add(new(name, lines));
            }
            catch { missing.Add("dialog." + name); }
        }
        return dialogs.ToArray();
    }

    private static string[] ReadLines(AtkUnitBasePtr addon)
    {
        List<string> lines = [];
        int count = 0;
        foreach (var value in addon.AtkValues)
        {
            if (++count > 80 || lines.Count == 12) break;
            try
            {
                var text = DialogText.Read(value.GetValue());
                if (!string.IsNullOrWhiteSpace(text)) lines.Add(text.Length > 240 ? text[..240] : text);
            }
            catch (NotImplementedException) { }
        }
        return lines.ToArray();
    }

    // The general inventory carries only UI metadata.
    internal unsafe AddonInfo[]? Visible()
    {
        var manager = knownLayout ? RaptureAtkUnitManager.Instance() : null;
        if (manager == null) return null;
        var entries = manager->AllLoadedUnitsList.Entries;
        int count = Math.Min(entries.Length, manager->AllLoadedUnitsList.Count);
        List<AddonInfo> visible = [];
        for (int i = 0; i < count && visible.Count < 160; ++i)
        {
            AtkUnitBase* ptr = entries[i];
            if (ptr == null) continue;
            var addon = new AtkUnitBasePtr((nint)ptr);
            if (!addon.IsReady || !addon.IsVisible) continue;
            var name = addon.Name;
            if (string.IsNullOrWhiteSpace(name)) continue;
            visible.Add(new(name.Length > 64 ? name[..64] : name, addon.Id, addon.X, addon.Y,
                (int)addon.ScaledWidth, (int)addon.ScaledHeight, addon.AtkValuesCount));
        }
        return visible.OrderBy(a => a.Name, StringComparer.Ordinal).ThenBy(a => a.Id).ToArray();
    }
}
