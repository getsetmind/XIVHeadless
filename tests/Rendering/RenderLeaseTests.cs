using System.Numerics;

namespace XIVHeadless;

internal static class RenderLeaseTests
{
    internal static void Verify(Action<bool, string> check)
    {
        ManualPause(check);
        IdlePause(check);
        SceneChanges(check);
    }

    private static void ManualPause(Action<bool, string> check)
    {
        var lease = new RenderLease();
        bool value = false;
        int writes = 0;
        void Write(bool v) { value = v; writes++; }
        void Tick(long t, bool ready = true, int id = 1) => lease.Observe(t, ready ? IdleScene.World : IdleScene.None, id, value, Write);
        string? Pause(long t, int seconds = 10) => lease.Pause(t, seconds, 1, value, Write);

        Tick(0);
        check(Pause(2999) != null && !value, "startup grace");
        Tick(3000);
        check(Pause(3000, 301) != null && Pause(3000, 0) != null && writes == 0, "duration limits");
        check(Pause(3000) == null && value && lease.Owns, "pause");
        Tick(12999);
        check(value && lease.Remaining(12999) == 1, "still paused");
        Tick(13000);
        check(!value && !lease.Owns && writes == 2, "auto restore");

        value = true;
        Tick(13001);
        check(Pause(13002) != null && writes == 2, "external owner");
        lease.Release(1, true, Write);
        check(value && writes == 2, "external flag preserved");
        value = false;
        Tick(14000);
        check(Pause(14000) == null, "resumed");
        Tick(14001, false);
        check(!value && writes == 4, "loading restores");
        Tick(16000);
        check(Pause(18000) != null, "grace after transition");
        check(Pause(19000) == null && Pause(24000) == null && writes == 5, "renew");
        Tick(25000, true, 2);
        check(value && !lease.Owns && writes == 5, "manager replaced");

        value = false;
        Tick(26000, false, 0);
        check(lease.State == "unavailable", "no manager");
        Tick(27000);
        check(Pause(30000) == null, "ready again");
        value = false;
        Tick(30100);
        check(!lease.Owns && writes == 6, "external release respected");
        Tick(30200);
        check(Pause(30200) == null, "pause before dispose");
        lease.Release(1, value, Write);
        check(!value && !lease.Owns, "unload restores");
    }

    private static void IdlePause(Action<bool, string> check)
    {
        bool value = false;
        int writes = 0;
        void Write(bool v) { value = v; writes++; }
        var idle = new RenderLease();
        void IdleTick(long now, bool requested = true, bool safe = true)
        {
            idle.Observe(now, safe ? IdleScene.World : IdleScene.None, 1, value, Write);
            idle.UpdateIdle(now, requested, 1, value, Write);
        }

        IdleTick(0);
        IdleTick(2999);
        check(!value, "idle grace period");
        IdleTick(3000);
        check(value && idle.Owns && idle.State == "idle3d", "verified idle windowless pause");
        IdleTick(5100);
        check(value && idle.Remaining(5100) == 4000, "idle renewal");
        IdleTick(5200, false);
        check(!value && !idle.Owns, "preview wakes rendering immediately");
        IdleTick(5300);
        IdleTick(8200);
        check(!value, "preview close grace period");
        IdleTick(8300);
        check(value, "pause after viewer closes");
        IdleTick(8400, safe: false);
        check(!value && !idle.Owns, "unsafe state clears idle pause");

        IdleTick(9000);
        IdleTick(12000);
        idle.OverrideIdle();
        IdleTick(12001);
        IdleTick(19000);
        check(!value && !idle.Owns, "manual override stays in effect");

        idle = new RenderLease();
        value = true;
        IdleTick(0);
        IdleTick(3000);
        IdleTick(3200, false);
        check(value && !idle.Owns, "preview leaves external 3D flag alone");
        value = false;
        IdleTick(4000);
        IdleTick(7100);
        value = false;
        IdleTick(7200);
        IdleTick(11000);
        check(!value && !idle.Owns, "do not fight an external release");

        idle = new RenderLease();
        IdleTick(0);
        IdleTick(3000);
        int priorWrites = writes;
        idle.Observe(3100, IdleScene.None, 0, false, Write);
        check(!idle.Owns && idle.Automatic && writes == priorWrites, "temporary manager loss does not write to the old owner");
        value = false;
        IdleTick(3500);
        check(!value && !idle.Owns, "manager recovery waits for a new stable scene");
        IdleTick(6500);
        check(value && idle.Idle, "idle pause resumes on the recovered manager");
        idle.Observe(6600, IdleScene.World, 2, true, Write);
        check(!idle.Automatic && !idle.Owns && value && writes == priorWrites + 1, "another active manager keeps its flag");
    }

    private static void SceneChanges(Action<bool, string> check)
    {
        bool value = false;
        void Write(bool v) => value = v;
        var lobby = new RenderLease();
        void LobbyTick(long now, IdleScene scene, bool viewer = false)
        {
            lobby.Observe(now, scene, 1, value, Write);
            lobby.UpdateIdle(now, !viewer, 1, value, Write);
        }

        LobbyTick(0, IdleScene.Disconnected);
        LobbyTick(2999, IdleScene.Disconnected);
        check(!value, "disconnect needs grace");
        LobbyTick(3000, IdleScene.Disconnected);
        check(value && lobby.Owns && lobby.State == "idle3d", "disconnect auto pause");
        check(lobby.ShouldPace(3000, null), "disconnected scene permits idle pacing");
        check(lobby.Pause(3100, 5, 1, true, Write) != null, "no manual pause on disconnect");

        LobbyTick(3200, IdleScene.Title);
        check(!value && !lobby.Owns, "idle scene transition releases old pause");
        LobbyTick(6100, IdleScene.Title);
        check(!value, "new scene has independent grace");
        LobbyTick(6200, IdleScene.Title);
        check(value && lobby.Owns, "stable title auto pause");
        LobbyTick(6300, IdleScene.Title, viewer: true);
        check(!value && !lobby.Owns, "preview wakes title");
        check(!lobby.ShouldPace(6300, null), "no pacing while viewing");
        LobbyTick(6500, IdleScene.Title);
        LobbyTick(9600, IdleScene.Title);
        LobbyTick(9700, IdleScene.None);
        check(!value && !lobby.Owns, "connection or character select leaves auto pause");

        LobbyTick(9800, IdleScene.Title);
        LobbyTick(13000, IdleScene.Title);
        LobbyTick(13100, IdleScene.World);
        check(!value && lobby.Pause(13100, 5, 1, value, Write) != null, "no grace carried into world");
        LobbyTick(16200, IdleScene.World);
        check(value && lobby.Owns, "idle world still eligible");

        var pose = new Vector4(1, 2, 3, 0);
        check(!lobby.ShouldPace(16200, pose), "stationary grace begins");
        LobbyTick(19100, IdleScene.World);
        check(!lobby.ShouldPace(19100, pose), "wait for stable position");
        LobbyTick(19200, IdleScene.World);
        check(lobby.ShouldPace(19200, pose), "stationary world permits pacing");
        check(!lobby.ShouldPace(19300, pose + Vector4.UnitX), "moving resets pacing");
        check(!lobby.ShouldPace(19400, pose + Vector4.UnitW), "turning resets pacing");
        check(!lobby.ShouldPace(19500, null), "non-normal condition resets pacing");
        LobbyTick(19600, IdleScene.None);
        check(!lobby.ShouldPace(19600, null), "no pacing during scene transitions");
    }
}
