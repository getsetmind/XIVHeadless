using System.Text.Json;
using System.Text.Json.Serialization;

namespace XIVHeadless;

internal static class Protocol
{
    public const int Version = 1;
    public const int MaxBytes = 256 * 1024;
    public static string PipeName(int pid) => $"XIVHeadless.v{Version}.{pid}";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        MaxDepth = 24
    };
}

internal sealed record Point(float X, float Y, float Z);
internal sealed record Cast(uint ActionId, float Elapsed, float Total);
internal sealed record Effect(uint Id, float Remaining);
internal sealed record Actor(string Id, string Name, string Kind, Point Position, float Rotation,
    bool Targetable, float Distance, uint? Hp = null, uint? MaxHp = null, Cast? Cast = null,
    bool? Hostile = null, int? Level = null, bool? InCombat = null, bool? TargetingMe = null);
internal sealed record AddonInfo(string Name, int Id, int X, int Y, int Width, int Height, int Values);
internal sealed record Hero(Point Position, float Rotation, string Job, int Level, uint Hp, uint MaxHp,
    uint Mp, uint MaxMp, Cast? Cast, Effect[] Effects, string? Name = null);
internal sealed record PartyMember(int Slot, string Job, uint Hp, uint MaxHp);
internal sealed record Dialog(string Addon, string[] Text);
internal sealed record Navigation(string Mode, bool Busy, int Pending);
internal sealed record QuestInfo(uint Id, string Name, byte Step);
internal sealed record FieldEvent(uint Id, string Name, Point Position, int Progress, long Seconds);
internal sealed record Context(int? FreeSlots, int? BagCapacity, QuestInfo[] Quests, FieldEvent[] Fates, string[] Missing);
internal sealed record DrawStats(string Backend, bool Active, ulong Presents, ulong ForwardedDraws,
    ulong SkippedDraws, ulong SkippedDispatches, ulong SkippedClears);
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
internal readonly record struct SurfaceReport(uint Schema, uint Requests, uint Width, uint Height,
    uint Generation, uint OutputIsNull, uint LiveGameWindows, uint Frame)
{
    public bool Valid => Schema is 1 or 2 && Requests > 0 && Width > 0 && Height > 0 && Generation > 0 &&
        OutputIsNull == 1 && LiveGameWindows == 0 && Frame > 0;

    internal bool Matches(string? backend, string? adapter, ulong presents)
    {
        if (!Valid || presents < Frame || presents - Frame >= 15) return false;
        return (Schema, backend) switch
        {
            (1, "warp") => adapter == "1414:008C",
            (2, "texture") => HardwareAdapter(adapter),
            _ => false
        };
    }

    internal static bool HardwareAdapter(string? adapter) =>
        adapter is { Length: 9 } && adapter[4] == ':' && adapter != "1414:008C" &&
        ushort.TryParse(adapter.AsSpan(0, 4), System.Globalization.NumberStyles.AllowHexSpecifier, null, out var vendor) &&
        vendor != 0 && ushort.TryParse(adapter.AsSpan(5), System.Globalization.NumberStyles.AllowHexSpecifier, null, out _);
}
internal sealed record Graphics(string State, bool? Disabled3D, bool OwnsFlag, long RemainingMs, string? Adapter,
    bool NullRequested = false, string? ActiveAdapter = null, bool HiddenByPlugin = false, bool NullVerified = false,
    DrawStats? Draw = null, SurfaceReport? Surface = null)
{
    public bool Windowless => !HiddenByPlugin && Draw is { } draw &&
        Surface is { } surface && surface.Matches(draw.Backend, ActiveAdapter, draw.Presents);
}
internal sealed record World(int Version, int Pid, long Frame, DateTimeOffset Time, string Phase,
    uint TerritoryId, string Territory, Hero? Player, Actor? Target, string[] Conditions,
    Actor[] Nearby, PartyMember[] Party, Dialog[] Dialogs, Navigation? Navigation,
    Graphics Graphics, string[] Missing, long SampleMicroseconds, long? NearbyAgeMs, string? MapKey = null,
    Point[]? Waypoints = null, Context? Context = null, long? ContextAgeMs = null, AddonInfo[]? Addons = null)
{
    public string? LobbyScreen
    {
        get
        {
            if (Phase != "title") return null;
            // Expose only the phase of the lobby. No character names or form values.
            foreach (var d in Dialogs)
            {
                string? screen = d.Addon switch
                {
                    "NowLoading" => "loading",
                    "LobbyWKT" => "login-wait",
                    "_CharaSelectListMenu" or "CharaSelect" => "character-select",
                    "TitleDCWorldMap" => "data-center-select",
                    "TitleConnect" => "connecting",
                    "MovieStaffList" => "title-movie",
                    "_TitleMenu" or "Title" => "title",
                    _ => null
                };
                if (screen != null) return screen;
            }
            return "unknown";
        }
    }
}
internal sealed record Reply(bool Ok, string? Error, World? World);
