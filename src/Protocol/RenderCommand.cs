namespace XIVHeadless;

internal static class RenderCommand
{
    // Only observation and render controls. No variable-length request body.
    public const int MaxSeconds = 300;
    public const int Snapshot = -1, Restore = 0, BlankBase = 1000, VisibleBlankBase = 2000;
    public static bool IsVisibleBlank(int command) => command is > VisibleBlankBase and <= VisibleBlankBase + MaxSeconds;
    public static bool IsBlank(int command) => command is > BlankBase and <= BlankBase + MaxSeconds || IsVisibleBlank(command);
    public static int BlankDuration(int command) => command - (IsVisibleBlank(command) ? VisibleBlankBase : BlankBase);

    // Lower bits identify the foreground controller so a late renewal or release
    // cannot override a later command. The current-user pipe controls access.
    public const int HoldStart = 1 << 24, HoldExtend = 2 << 24, HoldEnd = 3 << 24;
    public const int OwnerMask = (1 << 24) - 1;
    public const int HoldSeconds = 8;
    public static int HoldOperation(int command)
    {
        var op = command & ~OwnerMask;
        return (command & OwnerMask) != 0 && op is HoldStart or HoldExtend or HoldEnd ? op : 0;
    }

    public static bool IsValid(int command) =>
        command is >= Snapshot and <= MaxSeconds || IsBlank(command) || HoldOperation(command) != 0;

    public static int? Parse(string[] args, bool allowVisible) => args switch
    {
        ["status"] => Snapshot,
        ["off"] => Restore,
        ["pause", var raw] when Duration(raw, out int n) => n,
        ["blank", var raw] when Duration(raw, out int n) => BlankBase + n,
        ["blank", var raw, "--visible"] when allowVisible && Duration(raw, out int n) => VisibleBlankBase + n,
        _ => null
    };

    private static bool Duration(string value, out int seconds) =>
        int.TryParse(value, out seconds) && seconds is > 0 and <= MaxSeconds;
}
