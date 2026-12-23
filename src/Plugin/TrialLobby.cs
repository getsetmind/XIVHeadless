using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using System.Text;
#if TRIAL_CHARACTER_SELECTION
using ECommons.UIHelpers.AddonMasterImplementations;
#endif

namespace XIVHeadless;

// In-game lobby only. Never sends input to Windows or to the launcher.
// A request performs at most one named operation on the framework thread.
internal sealed unsafe class TrialLobby(IGameGui gui, IDataManager data)
{
    private long nextAction;
    private long selectedAt = 0;
    private ulong selectedId;
    private AtkUnitBase* Visible(string name)
    {
        var unit = gui.GetAddonByName<AtkUnitBase>(name, 1);
        return unit != null && unit->IsReady && unit->IsVisible ? unit : null;
    }

    private static bool Enabled(AtkResNode* node)
    {
        if (node == null || (node->NodeFlags & NodeFlags.Enabled) == 0) return false;
        for (int i = 0; node != null && i < 64; i++, node = node->ParentNode)
            if ((node->NodeFlags & NodeFlags.Visible) == 0) return false;
        return node == null;
    }

    private static AtkResNode* Button(AtkUnitBase* unit, string label)
    {
        AtkResNode* found = null;
        foreach (var entry in unit->UldManager.Nodes)
        {
            AtkResNode* node = entry;
            if (!Enabled(node)) continue;
            var cn = node->GetAsAtkComponentNode();
            if (cn == null) continue;
            var component = cn->GetComponent();
            if (component == null || component->GetComponentType() != ComponentType.Button) continue;
            var text = ((AtkComponentButton*)component)->ButtonTextNode;
            if (text == null || SeString.Parse(text->NodeText.StringPtr).TextValue.Trim() != label) continue;
            if (found != null && node != found) return null;
            found = node;
        }
        return found;
    }

    private static bool Activate(AtkResNode* button)
    {
        if (!Enabled(button) || !button->IsEventRegistered(AtkEventType.ButtonClick)) return false;
        var evt = new AtkEventDispatcher.Event { State = new AtkEventState { EventType = AtkEventType.ButtonClick } };
        return button->DispatchEvent(&evt);
    }

    private static Reply Stop(string reason) => new(false, reason, null);
    private static Reply Sent(EntryAction action, string result) => new(true, null, null, result, action);

    private static AtkComponentList* FindList(AtkUnitBase* menu, string name, out int row)
    {
        row = -1;
        AtkComponentList* result = null;
        foreach (var entry in menu->UldManager.Nodes)
        {
            AtkResNode* node = entry;
            if (!Enabled(node)) continue;
            var cn = node->GetAsAtkComponentNode();
            if (cn == null) continue;
            var component = cn->GetComponent();
            if (component == null || component->GetComponentType() != ComponentType.List) continue;
            var list = (AtkComponentList*)component;
            if (list->ListLength is < 1 or > 64) continue;
            for (int i = 0; i < list->ListLength; i++)
            {
                if (list->GetItemLabel(i).ToString() != name) continue;
                if (result != null || list->GetItemDisabledState(i)) return null;
                row = i;
                result = list;
            }
        }
        return result;
    }

    private static CharaSelectCharacterEntry* Match(AgentLobby* agent, string name)
    {
        if (agent == null) return null;
        var entries = agent->LobbyData.CharaSelectEntries;
        if (entries.Count is < 1 or > 64) return null;
        CharaSelectCharacterEntry* match = null;
        foreach (var p in entries)
        {
            var entry = p.Value;
            if (entry == null || entry->ContentId == 0 || entry->NameString != name) continue;
            if (match != null || entry->LoginFlags != CharaSelectCharacterEntryLoginFlags.None) return null;
            match = entry;
        }
        return match;
    }

    private Reply Select(AtkUnitBase* menu, string name, bool requireFocus)
    {
        var agent = AgentLobby.Instance();
        var target = Match(agent, name);
        if (target == null) return Stop("No unique available character with that name.");
        var list = FindList(menu, name, out int row);
        if (list == null) return Stop("No unique available character row.");
        nextAction = Environment.TickCount64 + 1500;
        if (list->SelectedItemIndex != row)
        {
            if (requireFocus) return Stop("Character selection changed. Nothing requested.");
            selectedId = 0;
            list->SelectItem(row, true);
            return Sent(EntryAction.Focus, "Character row selected. Check the new selection.");
        }
#if TRIAL_CHARACTER_SELECTION
        var entries = new AddonMaster._CharaSelectListMenu(menu).Characters;
        if (row >= entries.Length || entries[row].Entry != target || !entries[row].CanLoginNormally)
            return Stop("Character order changed or character unavailable.");
        if (selectedId == target->ContentId && Environment.TickCount64 - selectedAt < 15000)
            return Stop("Character selection already requested.");
        selectedId = target->ContentId;
        selectedAt = Environment.TickCount64;
        entries[row].Login();
        return Sent(EntryAction.Choose, "Character selection requested. Check the resulting prompt.");
#else
        return Stop("The optional ECommons helper is unavailable.");
#endif
    }

    private static string Normalize(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
    private bool IsLoginPrompt(string message, string name)
    {
        var actual = Normalize(message);
        if (!actual.Contains(Normalize(name), StringComparison.Ordinal)) return false;
        // Exact match against local game data. Substitute the one name and
        // ignore formatting. Never accept a generic yes/no or a substring.
        foreach (uint id in new uint[] { 25, 95, 96, 629 })
        {
            var row = data.GetExcelSheet<Lobby>().GetRowOrDefault(id);
            if (row == null) continue;
            var expected = new StringBuilder();
            var inserted = false;
            foreach (var payload in row.Value.Text)
            {
                if (payload.Type == ReadOnlySePayloadType.Text)
                    expected.Append(Encoding.UTF8.GetString(payload.Body.Span));
                else if (!inserted && payload.MacroCode.ToString() is "String" or "StringParam")
                {
                    expected.Append(name);
                    inserted = true;
                }
            }
            if (inserted && Normalize(expected.ToString()) == actual) return true;
        }
        return false;
    }

    private Reply Confirm(AtkUnitBase* menu, AtkUnitBase* unit, string name)
    {
        if (menu == null || selectedId == 0 || Environment.TickCount64 - selectedAt > 90000)
            return Stop("No recent matching character selection.");
        var agent = AgentLobby.Instance();
        var target = Match(agent, name);
        if (target == null || selectedId != target->ContentId) return Stop("Character changed.");
        var dialog = (AddonSelectYesno*)unit;
        var prompt = dialog->PromptText;
        var yes = dialog->YesButton;
        if (prompt == null || yes == null || !yes->IsEnabled || !Enabled((AtkResNode*)yes->OwnerNode))
            return Stop("No enabled confirmation button.");
        var text = SeString.Parse(prompt->NodeText.StringPtr).TextValue;
        if (!IsLoginPrompt(text, name)) return Stop("Unexpected prompt. Manual confirmation required.");
        selectedId = 0;
        nextAction = Environment.TickCount64 + 3000;
        return Activate((AtkResNode*)yes->OwnerNode) ? Sent(EntryAction.Confirm, "Login requested. Waiting for the game.") :
            Stop("Login confirmation not acknowledged.");
    }

    // Only the standard in-world shutdown dialog is eligible for confirmation.
    // No input for application windows, queue cancellations or other prompts.
    internal Reply? BeginShutdown(bool inWorld)
    {
        var ui = UIModule.Instance();
        if (ui == null || ui->ShouldExitGame || Visible("SelectYesno") != null || Visible("SelectOk") != null ||
            Visible("Dialogue") != null || Visible("Error") != null || Visible("NowLoading") != null ||
            Visible("LobbyWKT") != null || Visible("TitleConnect") != null)
            return Stop("Another action or dialog is pending. Nothing requested.");
        if (!inWorld)
        {
            if (Visible("_TitleMenu") == null && Visible("_CharaSelectListMenu") == null)
                return Stop("Wait for the title or character selection menu.");
            ui->ExitGame();
            return new(true, null, null, "Requested exit from the lobby.");
        }
        // Use the native logout flow so the server sees a normal logout.
        // The caller cannot supply commands, arguments or arbitrary text.
        using var request = new FFXIVClientStructs.FFXIV.Client.System.String.Utf8String("/shutdown");
        ui->ProcessChatBoxEntry(&request, 0, false);
        return null;
    }

    internal Reply? ConfirmShutdown()
    {
        if (Visible("SelectOk") != null || Visible("Dialogue") != null || Visible("Error") != null ||
            Visible("NowLoading") != null) return Stop("Unexpected dialog. No confirmation sent.");
        var dialog = (AddonSelectYesno*)Visible("SelectYesno");
        if (dialog == null || dialog->PromptText == null) return null;
        var prompt = SeString.Parse(dialog->PromptText->NodeText.StringPtr).TextValue;
        var ordinary = data.GetExcelSheet<Addon>().GetRowOrDefault(116);
        if (ordinary == null || !TrialShutdown.Matches(prompt, ordinary.Value.Text.ExtractText()))
            return Stop("Not the standard logout and exit prompt. No confirmation sent.");
        var yes = dialog->YesButton;
        if (yes == null || !yes->IsEnabled || !Enabled((AtkResNode*)yes->OwnerNode)) return null;
        return Activate((AtkResNode*)yes->OwnerNode)
            ? new(true, null, null, "Requested normal logout and game exit.")
            : Stop("Shutdown confirmation not acknowledged.");
    }

    internal Reply Step(LobbyRequest request, string name)
    {
        if (!Wire.IsCharacterName(name)) return Stop("Invalid character name.");
        if (Environment.TickCount64 < nextAction) return Stop("Previous lobby action still pending.");
        if (Visible("NowLoading") != null || Visible("LobbyWKT") != null || Visible("TitleConnect") != null)
            return Stop("The game is already connecting, loading or queued.");
        if (Visible("SelectOk") != null || Visible("Dialogue") != null || Visible("Error") != null ||
            Visible("TitleDCWorldMap") != null)
            return Stop("A dialog or a data center selection requires attention.");
        if (Visible("MovieStaffList") != null) return Stop("Opening cinematic is playing.");
        var menu = Visible("_CharaSelectListMenu");
        var prompt = Visible("SelectYesno");
        if (prompt != null)
            return request is LobbyRequest.Single or LobbyRequest.Confirm ? Confirm(menu, prompt, name) : Stop("Prompt changed.");
        if (menu != null)
            return request is LobbyRequest.Single or LobbyRequest.Select or LobbyRequest.Choose
                ? Select(menu, name, request == LobbyRequest.Choose) : Stop("Character menu changed.");
        if (request is not (LobbyRequest.Start or LobbyRequest.Single)) return Stop("Lobby screen changed.");
        var title = Visible("_TitleMenu");
        if (title == null) return Stop("No known title menu.");
        var start = Button(title, "GAME START");
        if (start == null) return Stop("No unique active GAME START button.");
        nextAction = Environment.TickCount64 + 2000;
        return Activate(start) ? Sent(EntryAction.Start, "Game start requested. Check the new lobby state.") : Stop("Game start not acknowledged.");
    }
}
