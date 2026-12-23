using System.Numerics;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
#if TRIAL_CHARACTER_SELECTION
using ECommons.UIHelpers.AddonMasterImplementations;
#endif

namespace XIVHeadless;

// Each step is requested separately for one named player. No caller-supplied
// coordinates, target IDs, callbacks, menu indexes or confirmation text.
internal sealed unsafe class TrialInn(IDalamudPluginInterface pi, IGameGui gui, IDataManager data,
    IObjectTable objects, ITargetManager targets, IPluginLog log)
{
    private const uint Antoinaut = 1000102;
    private static readonly Vector3 Counter = new(27.9f, -8f, 100.4f);
    private long next, until, checkAt;
    private ulong keeper, visitor;
    private bool entered;
    internal bool Walking => until != 0;

    private AtkUnitBase* Visible(string name)
    {
        var unit = gui.GetAddonByName<AtkUnitBase>(name, 1);
        return unit != null && unit->IsReady && unit->IsVisible ? unit : null;
    }

    private bool Finding => pi.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress").InvokeFunc();
    private bool Moving => pi.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning").InvokeFunc();

    private void Stop()
    {
        if (!Walking) return;
        if (Finding) pi.GetIpcSubscriber<object>("vnavmesh.Nav.PathfindCancelAll").InvokeAction();
        if (Moving) pi.GetIpcSubscriber<object>("vnavmesh.Path.Stop").InvokeAction();
        until = 0;
    }

    internal void Observe(bool safe)
    {
        if (!Walking) return;
        long now = Environment.TickCount64;
        try
        {
            if (!safe || now >= until || objects.LocalPlayer?.GameObjectId != visitor) { Stop(); return; }
            if (now < checkAt) return;
            checkAt = now + 150;
            if (!Finding && !Moving) until = 0;
        }
        catch (Exception ex)
        {
            until = 0;
            log.Warning(ex, "Unable to observe the inn route. Check vnavmesh.");
        }
    }

    private static Reply No(string reason) => new(false, reason, null);
    private static Reply Ok(string step) => new(true, null, null, step);

    internal Reply Step(LobbyRequest request)
    {
        try { return Execute(request); }
        catch (Exception ex)
        {
            log.Warning(ex, "Inn step unavailable");
            return No("Inn step unavailable. Check the trial and navigation plugins.");
        }
    }

    private Reply Execute(LobbyRequest request)
    {
        if (request == LobbyRequest.InnStop)
        {
            if (!Walking) return No("No active inn walk.");
            Stop();
            return Ok("Stop requested. Check the current position.");
        }
        var local = objects.LocalPlayer;
        long now = Environment.TickCount64;
        if (Walking || now < next || local == null || local.GameObjectId == 0) return No("Wait for the previous step.");
        var expected = data.GetExcelSheet<ENpcResident>().GetRow(Antoinaut).Singular.ExtractText();
        IGameObject? actor = null;
        foreach (var item in objects)
        {
            if (item.ObjectKind != ObjectKind.EventNpc || item.BaseId != Antoinaut || item.Name.TextValue != expected) continue;
            if (actor != null) return No("Ambiguous innkeeper.");
            actor = item;
        }
        if (actor == null || actor.GameObjectId == 0 || !(Vector3.Distance(actor.Position, Counter) <= 5))
            return No("No matching innkeeper by the Gridania counter.");
        if (Visible("SelectYesno") != null || Visible("SelectOk") != null || Visible("Request") != null ||
            Visible("Shop") != null || Visible("SelectIconString") != null || Visible("Dialogue") != null ||
            Visible("Error") != null || Visible("CutSceneSelectString") != null) return No("Unexpected dialog.");
        var talk = Visible("Talk");
        var menu = (AddonSelectString*)Visible("SelectString");
        float distance = Vector3.Distance(local.Position, actor.Position);
        if (request is LobbyRequest.InnWalk or LobbyRequest.InnInteract)
        {
            if (!actor.IsTargetable || menu != null || talk != null || Moving || Finding) return No("Counter or route busy.");
            keeper = 0;
            visitor = local.GameObjectId;
            if (request == LobbyRequest.InnWalk)
            {
                if (!(distance is > 5 and <= 120)) return No("Expected a short walk from New Gridania.");
                if (!pi.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady").InvokeFunc()) return No("Navigation mesh not ready.");
                if (!pi.GetIpcSubscriber<Vector3, bool, bool>("vnavmesh.SimpleMove.PathfindAndMoveTo")
                        .InvokeFunc(Counter, false)) return No("Walk refused.");
                until = now + 90000;
                checkAt = now + 500;
                return Ok("Requested a ground route to the Gridania inn. Verify arrival before interacting.");
            }
            if (!(distance <= 5) || actor.Address == 0 || TargetSystem.Instance() == null) return No("Out of interaction range.");
            targets.Target = actor;
            if (targets.Target?.GameObjectId != actor.GameObjectId ||
                TargetSystem.Instance()->InteractWithObject((NativeObject*)actor.Address, true) == 0)
                return No("Innkeeper interaction rejected.");
            keeper = actor.GameObjectId;
            entered = false;
            next = now + 800;
            return Ok("Started innkeeper interaction.");
        }

        if (actor.GameObjectId != keeper || visitor != local.GameObjectId || !(distance <= 5) ||
            (targets.Target != null && targets.Target.GameObjectId != keeper) || now - next > 180000)
            return No("No recent matching innkeeper interaction.");
        if (request == LobbyRequest.InnEnter)
        {
            if (entered || menu == null || talk != null || menu->PopupMenu.EntryNames == null ||
                menu->PopupMenu.EntryCount is < 2 or > 12) return No("No isolated check-in menu.");
            string[] labels = new string[menu->PopupMenu.EntryCount];
            for (int i = 0; i < labels.Length; i++) labels[i] = menu->PopupMenu.EntryNames[i].ToString();
            int index = InnChoice.Find(labels);
            if (index < 0) return No("No unique check-in label. Left the menu open.");
            entered = true;
            next = now + 800;
            return menu->AtkUnitBase.FireCallbackInt(index) ? Ok("Requested a room.") : No("Check-in request rejected.");
        }
        if (request != LobbyRequest.InnTalk || talk == null || menu != null)
            return No("No isolated innkeeper line.");
#if TRIAL_CHARACTER_SELECTION
        next = now + 800;
        new AddonMaster.Talk(talk).Click();
        return Ok("Advanced one innkeeper line.");
#else
        return No("Optional in-game dialogue helper is missing.");
#endif
    }
}
