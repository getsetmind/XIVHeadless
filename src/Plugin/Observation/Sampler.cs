using System.Diagnostics;
using System.Numerics;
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
    private readonly AddonReader addons = new(gui, knownLayout);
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

    internal WorldStatus ReadStatus(long frame) => ReadStatus(frame, out _);

    private WorldStatus ReadStatus(long frame, out IPlayerCharacter? player)
    {
        bool loading = IdleConditions.BetweenAreas(conditions);
        bool loggedIn = client.IsLoggedIn;
        player = loggedIn && !loading ? objects.LocalPlayer : null;
        return WorldStatus.Sample(frame, loggedIn, loading, player == null ? null : client.TerritoryType);
    }

    internal World Read(long frame, Graphics graphics)
    {
        if (previous?.Frame == frame && previous.Graphics == graphics) return previous;
        var started = Stopwatch.GetTimestamp();
        var time = DateTimeOffset.UtcNow;
        long now = Environment.TickCount64;
        var status = ReadStatus(frame, out var me);
        var territory = status.Territory;
        List<string> missing = [];
        if (territory != zone)
        {
            zone = territory;
            lastNearby = -1;
            nearby = [];
            area = "";
            mapKey = null;
            context = null;
            visibleAddons = null;
            nextAddons = 0;
        }
        Hero? hero = null;
        Actor? target = null;
        PartyMember[] members = [];
        Navigation? navigation = null;
        Point[]? waypoints = null;
        string[] flags = conditions.AsReadOnlySet().Select(x => x.ToString()).Order().ToArray();
        if (status.Phase == WorldPhase.World && me != null)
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
            var self = me.GameObjectId;
            try { if (targets.Target is { } t) target = Describe(t, position, self); }
            catch { missing.Add("target"); }
            if (lastNearby < 0 || now - lastNearby >= 200)
            {
                try
                {
                    nearby = ReadNearby(position, self);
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
                if (nav.HasFunction && nav.InvokeFunc() is IDictionary<string, object> navStatus)
                    navigation = new(navStatus["mode"].ToString() ?? "?", navStatus["busy"] is true, Convert.ToInt32(navStatus["pending"]));
            }
            catch { missing.Add("navigation"); }
            try
            {
                if (route.HasFunction) waypoints = route.InvokeFunc()?.Take(128).Select(Pos).ToArray();
            }
            catch { missing.Add("waypoints"); }
            if (now >= nextAddons)
            {
                nextAddons = now + 500;
                try { visibleAddons = addons.Visible(); }
                catch { visibleAddons = null; }
            }
            if (visibleAddons == null) missing.Add("addons");
        }
        var dialogs = addons.Dialogs(status.Phase, missing);
        return previous = new(Protocol.Version, Environment.ProcessId, frame, time, status.PhaseName, territory, area,
            hero, target, flags, nearby, members, dialogs, navigation, graphics, missing.ToArray(),
            (long)Stopwatch.GetElapsedTime(started).TotalMicroseconds, lastNearby < 0 ? null : now - lastNearby, mapKey,
            waypoints, context, context == null ? null : now - lastContext, visibleAddons);
    }

    private Actor[] ReadNearby(Vector3 origin, ulong self)
    {
        List<Actor> result = [];
        foreach (var actor in objects)
        {
            if (actor is IPlayerCharacter || actor.ObjectKind is ObjectKind.Companion or ObjectKind.Mount ||
                actor.GameObjectId == self || !actor.IsTargetable) continue;
            var location = actor.Position;
            float distanceSquared = Vector3.DistanceSquared(location, origin);
            if (distanceSquared <= 100 * 100)
                result.Add(Describe(actor, location, MathF.Sqrt(distanceSquared), self));
        }
        return result.OrderBy(x => x.Distance).Take(96).ToArray();
    }

    private static Point Pos(Vector3 p) => new(p.X, p.Y, p.Z);
    private static string Limit(string s, int n) => s.Length > n ? s[..n] : s;
    private static Cast? CurrentCast(IBattleChara b) => b.IsCasting ? new(b.CastActionId, b.CurrentCastTime, b.TotalCastTime) : null;
    private static Actor Describe(IGameObject o, Vector3 origin, ulong self)
    {
        var location = o.Position;
        return Describe(o, location, Vector3.Distance(origin, location), self);
    }

    private static Actor Describe(IGameObject o, Vector3 location, float distance, ulong self)
    {
        var b = o as IBattleChara;
        bool player = o is IPlayerCharacter;
        var npc = o as IBattleNpc;
        var flags = npc?.StatusFlags;
        return new(player ? "player" : o.GameObjectId.ToString("X"), player ? "Player" : Limit(o.Name.TextValue, 96),
            o.ObjectKind.ToString(), Pos(location), o.Rotation, o.IsTargetable, distance,
            b?.CurrentHp, b?.MaxHp, b == null ? null : CurrentCast(b),
            flags?.HasFlag(StatusFlags.Hostile), npc?.Level, flags?.HasFlag(StatusFlags.InCombat),
            npc == null ? null : npc.TargetObjectId == self);
    }
}
