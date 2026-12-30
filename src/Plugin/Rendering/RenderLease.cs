using System.Numerics;

namespace XIVHeadless;

internal enum IdleScene { None, World, Title, Disconnected }

// All decisions run on the game thread, against a monotonic clock.
// Never undo a flag that was already set by the game or another plugin.
internal sealed class RenderLease
{
    public const int GraceMs = 3000;
    public bool Owns => owner != 0;
    public string State { get; private set; } = "normal";
    private IdleScene scene;
    private long expiry;
    private long? stableSince;
    private nint owner;
    private long? idleSince;
    private Vector4? lastPose;
    private long stationarySince;
    private bool manualOverride;

    // Only manage a pause that this policy acquired. Explicit controls win
    // until the plugin is reloaded, including an explicit request to resume.
    public bool Automatic => !manualOverride;
    public bool Idle => Automatic && Owns && State == "idle3d";
    public void OverrideIdle() => manualOverride = true;

    public void UpdateIdle(long now, bool requested, nint identity, bool disabled, Action<bool> write)
    {
        if (manualOverride || !requested || stableSince == null)
        {
            idleSince = null;
            if (Owns && State == "idle3d") Release(identity, disabled, write);
            return;
        }
        if (Owns && State != "idle3d") return;
        idleSince ??= now;
        if (now - idleSince.Value < GraceMs || Remaining(now) > 2000) return;
        if (Acquire(now, 4, identity, disabled, write) == null) State = "idle3d";
    }

    // An idle 3D lease can stay active during movement. Slow the frame loop
    // only after a second, independent grace period at a fixed position/yaw.
    public bool ShouldPace(long now, Vector4? pose)
    {
        if (!Idle || scene != IdleScene.World)
        {
            lastPose = null;
            return Idle && scene is IdleScene.Title or IdleScene.Disconnected;
        }
        if (pose == null || pose != lastPose)
        {
            lastPose = pose;
            stationarySince = now;
            return false;
        }
        return now - stationarySince >= GraceMs;
    }

    public long Remaining(long now) => Owns ? Math.Max(0, expiry - now) : 0;

    public void Observe(long now, IdleScene current, nint identity, bool disabled, Action<bool> write)
    {
        if (identity == 0) current = IdleScene.None;
        bool changed = scene != current;
        scene = current;
        if (changed || scene == IdleScene.None)
        {
            idleSince = null;
            lastPose = null;
            stableSince = scene == IdleScene.None ? null : now;
        }
        if (!Owns)
        {
            State = identity == 0 ? "unavailable" : disabled ? "external" : "normal";
            return;
        }
        if (owner != identity || !disabled)
        {
            // Different render manager, or ownership has already been revoked.
            owner = 0;
            // A missing manager can be temporary. An active one that revoked
            // our flag takes precedence until the plugin is reloaded.
            if (identity != 0) manualOverride = true;
            State = "released";
            return;
        }
        if (changed || scene == IdleScene.None || now >= expiry) Release(identity, disabled, write);
    }

    public string? Pause(long now, int seconds, nint identity, bool disabled, Action<bool> write)
        => scene == IdleScene.World ? Acquire(now, seconds, identity, disabled, write)
            : "3D pause requires idle gameplay";

    private string? Acquire(long now, int seconds, nint identity, bool disabled, Action<bool> write)
    {
        if (seconds is < 1 or > RenderCommand.MaxSeconds) return "duration out of range";
        if (identity == 0) return "renderer unavailable or unsupported";
        if (stableSince is not long since || now - since < GraceMs) return "wait for stable, idle gameplay";
        if (disabled && !Owns) return "3D is already disabled by another owner";
        if (!Owns) write(true);
        owner = identity;
        expiry = now + seconds * 1000L;
        State = "paused3d";
        return null;
    }

    public void Release(nint identity, bool disabled, Action<bool> write)
    {
        if (Owns && identity == owner && disabled) write(false);
        lastPose = null;
        State = identity == 0 ? "unavailable" : disabled && identity != owner ? "external" : "normal";
        owner = 0;
    }
}
