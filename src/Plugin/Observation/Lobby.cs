using Dalamud.Game.NativeWrapper;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace XIVHeadless;

internal static class Lobby
{
    internal static readonly string[] Names = ["SelectYesno", "SelectOk", "Dialogue", "Error",
        "NowLoading", "LobbyWKT", "_CharaSelectListMenu", "CharaSelect", "TitleDCWorldMap",
        "TitleConnect", "MovieStaffList", "_TitleMenu", "Title"];

    // A backdrop alone can remain visible during login. Other lobby overlays
    // (including confirmations and character selection) always take priority.
    internal static IdleScene ReadIdleScene(IGameGui gui)
    {
        var scene = IdleScene.None;
        foreach (var name in Names)
        {
            var addon = gui.GetAddonByName(name, 1);
            if (addon.IsNull || !addon.IsVisible) continue;
            if (!addon.IsReady) return IdleScene.None;
            switch (name)
            {
                case "Title": break;
                case "_TitleMenu":
                    if (scene == IdleScene.None) scene = IdleScene.Title;
                    break;
                case "Dialogue" when IsDisconnected(addon):
                    scene = IdleScene.Disconnected;
                    break;
                default: return IdleScene.None;
            }
        }
        return scene;
    }

    // Only return the known error code. Never forward arbitrary lobby text.
    internal static unsafe bool IsDisconnected(AtkUnitBasePtr dialogue)
    {
        // Both callers have already checked the same visible, ready Dialogue.
        var unit = (AtkUnitBase*)dialogue.Address;
        foreach (var entry in unit->UldManager.Nodes)
        {
            AtkResNode* node = entry;
            if (node == null || !node->IsVisible()) continue;
            var text = node->GetAsAtkTextNode();
            if (text != null && text->NodeText.ToString().Trim() == "90002") return true;
        }
        return false;
    }
}
