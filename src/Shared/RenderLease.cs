namespace XIVHeadless;

// All decisions run on the game thread, against a monotonic clock.
// Never undo a flag that was already set by the game or another plugin.
internal sealed class RenderLease
{
    public const int MaxSeconds = 300;
    public const int GraceMs = 3000;
    public bool Owns { get; private set; }
    public string State { get; private set; } = "normal";
    private long expiry;
    private long? stableSince;
    private nint owner;
    private long? idleSince;
    private bool manualOverride;

    // Only manage a pause that this policy acquired. Explicit controls win
    // until the plugin is reloaded, including an explicit request to resume.
    public void OverrideIdle() => manualOverride = true;

    public void UpdateIdle(long now, bool requested, nint identity, bool disabled, Action<bool> write)
    {
        if (State == "released") manualOverride = true;
        if (manualOverride || !requested || stableSince == null || identity == 0)
        {
            idleSince = null;
            if (Owns && State == "idle3d") Release(identity, disabled, write);
            return;
        }
        if (Owns && State != "idle3d") return;
        idleSince ??= now;
        if (now - idleSince.Value < GraceMs || Remaining(now) > 2000) return;
        if (Pause(now, 4, identity, disabled, write) == null) State = "idle3d";
    }
    public long Remaining(long now) => Owns ? Math.Max(0, expiry - now) : 0;

    public void Observe(long now, bool safe, nint identity, bool disabled, Action<bool> write)
    {
        if (!safe || identity == 0) stableSince = null;
        else stableSince ??= now;
        if (!Owns)
        {
            State = identity == 0 ? "unavailable" : disabled ? "external" : "normal";
            return;
        }
        if (owner != identity || !disabled)
        {
            // Different render manager, or ownership has already been revoked.
            Owns = false;
            State = "released";
            return;
        }
        if (!safe || now >= expiry) Release(identity, disabled, write);
    }

    public string? Pause(long now, int seconds, nint identity, bool disabled, Action<bool> write)
    {
        if (seconds is < 1 or > MaxSeconds) return "duration out of range";
        if (identity == 0) return "renderer unavailable or unsupported";
        if (stableSince is not long since || now - since < GraceMs) return "wait for stable, idle gameplay";
        if (disabled && !Owns) return "3D is already disabled by another owner";
        if (!Owns) write(true);
        owner = identity;
        Owns = true;
        expiry = now + seconds * 1000L;
        State = "paused3d";
        return null;
    }

    public void Release(nint identity, bool disabled, Action<bool> write)
    {
        if (Owns && identity == owner && disabled) write(false);
        Owns = false;
        State = identity == 0 ? "unavailable" : disabled && identity != owner ? "external" : "normal";
        owner = 0;
    }
}
