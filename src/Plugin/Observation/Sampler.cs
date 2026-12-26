using System.Diagnostics;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace XIVHeadless;

// Keep native objects entirely on the framework thread. Only the detached DTOs cross the pipe.
internal sealed class Sampler(IClientState client, ICondition conditions, IObjectTable objects,
    ITargetManager targets, IPartyList party, IGameGui gui, IDataManager data, IDalamudPluginInterface pi,
    ContextReader reader, bool knownLayout)
{
    private static readonly string[] DialogNames = ["Talk", "SelectString", "CutSceneSelectString",
        "SelectIconString", "SelectYesno", "Request", "ContentsFinderConfirm", "JournalResult", "Shop",
        "SelectOk", "Dialogue", "Error"];
    private static readonly string[] LobbyNames = ["SelectYesno", "SelectOk", "Dialogue", "Error",
        "NowLoading", "LobbyWKT", "_CharaSelectListMenu", "CharaSelect", "TitleDCWorldMap",
        "TitleConnect", "MovieStaffList", "_TitleMenu", "Title"];
    private readonly ICallGateSubscriber<object> nav = pi.GetIpcSubscriber<object>("NavAdapter.MCP.Status");
    private readonly ICallGateSubscriber<List<Vector3>> route = pi.GetIpcSubscriber<List<Vector3>>("vnavmesh.Path.ListWaypoints");
    private Actor[] nearby = [];
    private AddonInfo[]? visibleAddons;
    private long nextAddons;
    private string? mapKey;
    private Context? context;
    private long lastContext;
    private long lastNearby = -1;
    private uint zone;
    private string area = "";
    private World? previous;

    internal World Read(long frame, Graphics graphics)
    {
        if (previous?.Frame == frame && previous.Graphics == graphics) return previous;
        var started = Stopwatch.GetTimestamp();
        var time = DateTimeOffset.UtcNow;
        long now = Environment.TickCount64;
        bool loading = conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51];
        var me = client.IsLoggedIn && !loading ? objects.LocalPlayer : null;
        string phase = loading ? "loading" : me != null ? "world" : client.IsLoggedIn ? "loading" : "title";
        uint territory = me != null ? client.TerritoryType : 0;
        List<string> missing = [];
        if (territory != zone || me == null)
        {
            zone = territory;
            lastNearby = -1;
            nearby = [];
            area = "";
            mapKey = null;
            context = null;
        }
        Hero? hero = null;
        Actor? target = null;
        PartyMember[] members = [];
        Navigation? navigation = null;
        Point[]? waypoints = null;
        string[] flags = conditions.AsReadOnlySet().Select(x => x.ToString()).Order().ToArray();
        if (me != null)
        {
            if (context == null || now - lastContext >= 1000)
            {
                context = reader.Read(knownLayout);
                lastContext = now;
            }
            missing.AddRange(context.Missing);
            Vector3 position = me.Position;
            if (area.Length == 0)
            {
                try
                {
                    var row = data.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory);
                    area = row?.PlaceName.ValueNullable?.Name.ToString() ?? "";
                    mapKey = row?.Bg.ToString().Replace('/', '_');
                }
                catch { missing.Add("territory"); }
            }
            hero = new(Pos(position), me.Rotation, me.ClassJob.ValueNullable?.Abbreviation.ToString() ?? "?",
                me.Level, me.CurrentHp, me.MaxHp, me.CurrentMp, me.MaxMp, CurrentCast(me),
                me.StatusList.Take(60).Select(x => new Effect(x.StatusId, float.IsFinite(x.RemainingTime) ? x.RemainingTime : 0)).ToArray(), me.Name.TextValue);
            try { if (targets.Target is { } t) target = Describe(t, position, me.GameObjectId); }
            catch { missing.Add("target"); }
            if (lastNearby < 0 || now - lastNearby >= 200)
            {
                try
                {
                    var result = new List<Actor>();
                    foreach (var actor in objects)
                    {
                        if (actor is IPlayerCharacter || actor.ObjectKind is ObjectKind.Companion or ObjectKind.Mount ||
                            actor.GameObjectId == me.GameObjectId || !actor.IsTargetable) continue;
                        if (Vector3.DistanceSquared(actor.Position, position) <= 100 * 100)
                            result.Add(Describe(actor, position, me.GameObjectId));
                    }
                    nearby = result.OrderBy(x => x.Distance).Take(96).ToArray();
                    lastNearby = now;
                }
                catch { missing.Add("nearby"); nearby = []; lastNearby = -1; }
            }
            try
            {
                List<PartyMember> slots = [];
                for (int i = 0; i < party.Length; i++)
                    if (party[i] is { } m)
                        slots.Add(new(i + 1, m.ClassJob.ValueNullable?.Abbreviation.ToString() ?? "?", m.CurrentHP, m.MaxHP));
                members = slots.ToArray();
            }
            catch { missing.Add("party"); }
            try
            {
                if (nav.HasFunction && nav.InvokeFunc() is IDictionary<string, object> status)
                    navigation = new(status["mode"].ToString() ?? "?", status["busy"] is true, Convert.ToInt32(status["pending"]));
            }
            catch { missing.Add("navigation"); }
            try
            {
                if (route.HasFunction) waypoints = route.InvokeFunc()?.Take(128).Select(Pos).ToArray();
            }
            catch { missing.Add("waypoints"); }
        }

        List<Dialog> dialogs = [];
        if (phase != "loading")
            foreach (var name in phase == "title" ? LobbyNames : DialogNames)
            {
                try
                {
                    var addon = gui.GetAddonByName(name, 1);
                    if (addon.IsNull || !addon.IsReady || !addon.IsVisible) continue;
                    var lines = new List<string>();
                    // Never collect the login form, chat logs or character list.
                    if (phase == "world" && name is "Talk" or "SelectYesno" or "SelectString" or "CutSceneSelectString" or "SelectIconString" or "SelectOk")
                    {
                        int count = 0;
                        foreach (var value in addon.AtkValues)
                        {
                            if (++count > 80 || lines.Count == 12) break;
                            try
                            {
                                var s = DialogText.Read(value.GetValue());
                                if (!string.IsNullOrWhiteSpace(s))
                                    lines.Add(Limit(s, 240));
                            }
                            catch (NotImplementedException) { }
                        }
                    }
                    if (knownLayout && phase == "title" && name == "Dialogue" && IsDisconnected())
                        lines.Add("90002");
                    dialogs.Add(new(name, lines.ToArray()));
                }
                catch { missing.Add("dialog." + name); }
            }
        if (phase != "world" || !knownLayout)
        {
            visibleAddons = null;
            nextAddons = 0;
        }
        else if (now >= nextAddons)
        {
            nextAddons = now + 500;
            try { visibleAddons = ReadAddons(); }
            catch { visibleAddons = null; }
        }
        if (phase == "world" && visibleAddons == null) missing.Add("addons");
        return previous = new(Protocol.Version, Environment.ProcessId, frame, time, phase, territory, area,
            hero, target, flags, nearby, members, dialogs.ToArray(), navigation, graphics, missing.ToArray(),
            (long)Stopwatch.GetElapsedTime(started).TotalMicroseconds, lastNearby < 0 ? null : now - lastNearby, mapKey,
            waypoints, context, context == null ? null : now - lastContext, visibleAddons);
    }

    // Only return the known error code. Never forward arbitrary lobby text.
    private unsafe bool IsDisconnected()
    {
        var unit = gui.GetAddonByName<FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase>("Dialogue", 1);
        if (unit == null || !unit->IsVisible || !unit->IsReady) return false;
        foreach (var entry in unit->UldManager.Nodes)
        {
            FFXIVClientStructs.FFXIV.Component.GUI.AtkResNode* node = entry;
            if (node == null || !node->IsVisible()) continue;
            var text = node->GetAsAtkTextNode();
            if (text != null && text->NodeText.ToString().Trim() == "90002") return true;
        }
        return false;
    }

    // The general inventory carries only UI metadata. Text is restricted to DialogNames above.
    private static unsafe AddonInfo[]? ReadAddons()
    {
        var manager = FFXIVClientStructs.FFXIV.Client.UI.RaptureAtkUnitManager.Instance();
        if (manager == null) return null;
        var entries = manager->AllLoadedUnitsList.Entries;
        int count = Math.Min(entries.Length, manager->AllLoadedUnitsList.Count);
        List<AddonInfo> visible = [];
        for (int i = 0; i < count && visible.Count < 160; ++i)
        {
            FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase* ptr = entries[i];
            if (ptr == null) continue;
            var addon = new Dalamud.Game.NativeWrapper.AtkUnitBasePtr((nint)ptr);
            if (!addon.IsReady || !addon.IsVisible || string.IsNullOrWhiteSpace(addon.Name)) continue;
            visible.Add(new(Limit(addon.Name, 64), addon.Id, addon.X, addon.Y,
                (int)addon.ScaledWidth, (int)addon.ScaledHeight, addon.AtkValuesCount));
        }
        return visible.OrderBy(a => a.Name, StringComparer.Ordinal).ThenBy(a => a.Id).ToArray();
    }

    private static Point Pos(Vector3 p) => new(p.X, p.Y, p.Z);
    private static string Limit(string s, int n) => s.Length > n ? s[..n] : s;
    private static Cast? CurrentCast(IBattleChara b) => b.IsCasting ? new(b.CastActionId, b.CurrentCastTime, b.TotalCastTime) : null;
    private static Actor Describe(IGameObject o, Vector3 position, ulong self)
    {
        var b = o as IBattleChara;
        bool player = o is IPlayerCharacter;
        var npc = o as IBattleNpc;
        return new(player ? "player" : o.GameObjectId.ToString("X"), player ? "Player" : Limit(o.Name.TextValue, 96),
            o.ObjectKind.ToString(), Pos(o.Position), o.Rotation, o.IsTargetable, Vector3.Distance(position, o.Position),
            b?.CurrentHp, b?.MaxHp, b == null ? null : CurrentCast(b),
            npc?.StatusFlags.HasFlag(StatusFlags.Hostile), npc?.Level,
            npc?.StatusFlags.HasFlag(StatusFlags.InCombat), npc == null ? null : npc.TargetObjectId == self);
    }
}
