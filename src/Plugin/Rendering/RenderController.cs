using System.Numerics;
using System.Reflection;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Device = FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Device;
using Manager = FFXIVClientStructs.FFXIV.Client.Graphics.Render.Manager;

namespace XIVHeadless;

// Owned by the framework thread. Keep all access to native render state here.
internal sealed class RenderController(IClientState client, ICondition condition, IObjectTable objects,
    IGameGui gui, IPluginLog log, TrialDisplay trial)
{
    private static readonly ConditionFlag[] Normal = [ConditionFlag.NormalConditions];
    private readonly PreviewDemand preview = new();
    private readonly RenderLease lease = new();
    private uint lastTerritory;
    private bool blocked;
    private long nextError;

    // Only the SDK build whose typed fields have been checked here may access the renderer.
    internal static readonly bool KnownLayout = typeof(Manager).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion is
        "1.0.0+8de5337fa4288a68ff049247619d52a4c92fbaaa" or
        "1.0.0+1f97c64bc2a89ffae4b64cb3eb19551c1b2a708e";

    public long Remaining => lease.Remaining(Environment.TickCount64);

    private bool CanPause()
    {
        return !blocked && client.IsLoggedIn && objects.LocalPlayer != null &&
            !condition[ConditionFlag.BetweenAreas] && !condition[ConditionFlag.BetweenAreas51] &&
            !condition[ConditionFlag.OccupiedInCutSceneEvent] && !condition[ConditionFlag.WatchingCutscene] &&
            !condition[ConditionFlag.WatchingCutscene78] && !condition[ConditionFlag.InCombat] &&
            !condition[ConditionFlag.OccupiedInEvent] && !condition[ConditionFlag.OccupiedInQuestEvent];
    }

    private Vector4? IdlePose()
    {
        if (!condition[ConditionFlag.NormalConditions] || condition.AnyExcept(Normal) ||
            objects.LocalPlayer is not { IsCasting: false, CurrentHp: > 0 } player) return null;
        return new Vector4(player.Position, player.Rotation);
    }

    public unsafe void Update()
    {
        try
        {
            var now = Environment.TickCount64;
            bool same = lastTerritory == client.TerritoryType;
            lastTerritory = client.TerritoryType;
            Manager* r = KnownLayout ? Manager.Instance() : null;
            bool automatic = lease.Automatic && r != null && trial.Windowless && !trial.Blanking && preview.CanSleep(now);
            var scene = IdleScene.None;
            if (same && !blocked)
            {
                if (CanPause()) scene = IdleScene.World;
                else if (automatic && !client.IsLoggedIn && !condition.Any())
                    scene = Lobby.ReadIdleScene(gui);
            }
            lease.Observe(now, scene, (nint)r, r != null && r->Is3DRenderingDisabled, WriteFlag);
            if (!trial.Enabled) return;
            if (!trial.Observe(now, client.IsLoggedIn, lease.Remaining(now))) Restore();
            if (r != null)
                lease.UpdateIdle(now, automatic && trial.Windowless, (nint)r, r->Is3DRenderingDisabled, WriteFlag);
            var pose = scene == IdleScene.World && lease.Idle ? IdlePose() : null;
            trial.Pace(now, lease.ShouldPace(now, pose));
        }
        catch (Exception ex)
        {
            blocked = true;
            trial.CancelHide();
            Restore();
            if (Environment.TickCount64 < nextError) return;
            nextError = Environment.TickCount64 + 60000;
            log.Error(ex, "3D pause disabled for this session");
        }
    }

    private static unsafe void WriteFlag(bool value)
    {
        Manager* r = KnownLayout ? Manager.Instance() : null;
        if (r == null) throw new InvalidOperationException("No render manager");
        r->Is3DRenderingDisabled = value;
    }

    public unsafe void Restore()
    {
        trial.Pace(Environment.TickCount64, false);
        if (trial.Blanking) trial.End();
        if (!lease.Owns) return;
        Manager* r = KnownLayout ? Manager.Instance() : null;
        lease.Release((nint)r, r != null && r->Is3DRenderingDisabled, WriteFlag);
    }

    public unsafe Graphics Status()
    {
        Manager* r = KnownLayout ? Manager.Instance() : null;
        Device* d = KnownLayout ? Device.Instance() : null;
        return trial.Status(lease, Environment.TickCount64, r == null ? null : r->Is3DRenderingDisabled,
            d == null ? null : $"{d->VendorId:X4}:{d->DeviceId:X4}");
    }

    public unsafe string? SetMode(int command)
    {
        if (command == RenderCommand.Restore) { lease.OverrideIdle(); Restore(); trial.CancelHide(); return null; }
        if (command == RenderCommand.Snapshot) return null;
        if (RenderCommand.HoldOperation(command) != RenderCommand.HoldEnd && !CanPause()) return "3D pause requires idle gameplay";
        Manager* r = KnownLayout ? Manager.Instance() : null;
        var error = trial.Pause(command, lease, Environment.TickCount64, (nint)r, r != null && r->Is3DRenderingDisabled, WriteFlag);
        if (error == null)
        {
            lease.OverrideIdle();
            trial.Pace(Environment.TickCount64, false);
        }
        return error;
    }

    public void Shutdown(IFramework framework)
    {
        preview.Dispose();
        trial.Show();
        if (framework.IsInFrameworkUpdateThread || framework.IsFrameworkUnloading) Restore();
        else if (lease.Owns) _ = framework.RunOnFrameworkThread(Restore);
    }
}
