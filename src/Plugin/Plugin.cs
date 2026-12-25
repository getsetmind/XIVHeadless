using System.Reflection;
using System.Text.Json;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using Device = FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Device;
using Manager = FFXIVClientStructs.FFXIV.Client.Graphics.Render.Manager;

namespace XIVHeadless;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/xivheadless";
    private readonly IFramework framework;
    private readonly ICommandManager commands;
    private readonly IClientState client;
    private readonly ICondition condition;
    private readonly IObjectTable objects;
    private readonly IChatGui chat;
    private readonly IPluginLog log;
    private readonly ICallGateProvider<object> provider;
    private readonly Sampler sampler;
    private readonly TrialDisplay trial;
    private readonly PreviewDemand preview = new();
    private readonly RenderLease lease = new();
    private readonly CancellationTokenSource stop = new();
    private readonly Task listener;
    private volatile bool disposed;
    private long frame;
    private uint lastTerritory;
    private bool blocked;
    private long nextError;

    // Only the SDK build whose typed fields have been checked here may access the renderer.
    private static readonly bool KnownLayout = typeof(Manager).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion is
        "1.0.0+8de5337fa4288a68ff049247619d52a4c92fbaaa" or
        "1.0.0+1f97c64bc2a89ffae4b64cb3eb19551c1b2a708e";

    public Plugin(IDalamudPluginInterface pi, IFramework framework, ICommandManager commands, IClientState client,
        ICondition condition, IObjectTable objects, ITargetManager targets, IPartyList party, IGameGui gui,
        IDataManager data, IChatGui chat, IPluginLog log, IGameInventory inventory, IFateTable fates)
    {
        this.framework = framework;
        this.commands = commands;
        this.client = client;
        this.condition = condition;
        this.objects = objects;
        this.chat = chat;
        this.log = log;
        trial = new TrialDisplay(() => pi.UiBuilder.DeviceHandle, () => pi.UiBuilder.WindowHandlePtr);
        sampler = new(client, condition, objects, targets, party, gui, data, pi,
            new ContextReader(inventory, fates, data), KnownLayout);
        provider = pi.GetIpcProvider<object>("XIVHeadless.MCP.Snapshot");
        if (!commands.AddHandler(Command, new CommandInfo(Handle)
        { HelpMessage = "/xivheadless status | pause <1-300> | blank <1-300> | off" }))
            throw new InvalidOperationException("Command already registered");
        try
        {
            provider.RegisterFunc(ReadIpc);
            framework.Update += Update;
            listener = Task.Run(() => Wire.Listen(Environment.ProcessId, HandlePipe,
                ex => log.Warning(ex, "Observer endpoint unavailable"), stop.Token));
        }
        catch
        {
            framework.Update -= Update;
            commands.RemoveHandler(Command);
            stop.Dispose();
            throw;
        }
    }

    private bool CanPause()
    {
        return !blocked && client.IsLoggedIn && objects.LocalPlayer != null &&
            !condition[ConditionFlag.BetweenAreas] && !condition[ConditionFlag.BetweenAreas51] &&
            !condition[ConditionFlag.OccupiedInCutSceneEvent] && !condition[ConditionFlag.WatchingCutscene] &&
            !condition[ConditionFlag.WatchingCutscene78] && !condition[ConditionFlag.InCombat] &&
            !condition[ConditionFlag.OccupiedInEvent] && !condition[ConditionFlag.OccupiedInQuestEvent];
    }

    private unsafe void Update(IFramework _)
    {
        if (disposed) return;
        frame++;
        try
        {
            var now = Environment.TickCount64;
            bool same = lastTerritory == client.TerritoryType;
            lastTerritory = client.TerritoryType;
            Manager* r = KnownLayout ? Manager.Instance() : null;
            lease.Observe(now, same && CanPause(), (nint)r, r != null && r->Is3DRenderingDisabled, WriteFlag);
            if (trial.Enabled && !trial.Observe(now, client.IsLoggedIn, lease.Remaining(now))) Restore();
            if (r != null && trial.Enabled)
                lease.UpdateIdle(now, same && !trial.Blanking && trial.Windowless && preview.CanSleep(now),
                    (nint)r, r->Is3DRenderingDisabled, WriteFlag);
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

    private unsafe void Restore()
    {
        if (trial.Blanking) trial.End();
        if (!lease.Owns) return;
        Manager* r = KnownLayout ? Manager.Instance() : null;
        lease.Release((nint)r, r != null && r->Is3DRenderingDisabled, WriteFlag);
    }

    private unsafe Graphics GraphicsStatus()
    {
        Manager* r = KnownLayout ? Manager.Instance() : null;
        Device* d = KnownLayout ? Device.Instance() : null;
        return trial.Status(lease, Environment.TickCount64, r == null ? null : r->Is3DRenderingDisabled,
            d == null ? null : $"{d->VendorId:X4}:{d->DeviceId:X4}");
    }

    private unsafe string? SetMode(int command)
    {
        if (command == Wire.Restore) { lease.OverrideIdle(); Restore(); trial.CancelHide(); return null; }
        if (command == Wire.Snapshot) return null;
        if (Wire.HoldOperation(command) != Wire.HoldEnd && !CanPause()) return "3D pause requires idle gameplay";
        Manager* r = KnownLayout ? Manager.Instance() : null;
        var error = trial.Pause(command, lease, Environment.TickCount64, (nint)r, r != null && r->Is3DRenderingDisabled, WriteFlag);
        if (error == null) lease.OverrideIdle();
        return error;
    }

    private void Handle(string _, string arguments)
    {
        string[] args = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string? error = args switch
        {
            ["pause", var raw] when int.TryParse(raw, out int n) && n is > 0 and <= RenderLease.MaxSeconds => SetMode(n),
            ["blank", var raw] when int.TryParse(raw, out int n) && n is > 0 and <= RenderLease.MaxSeconds => SetMode(Wire.BlankBase + n),
            ["off"] => SetMode(Wire.Restore),
            [] or ["status"] => null,
            _ => "Use /xivheadless status | pause <1-300> | blank <1-300> | off"
        };
        chat.Print(error ?? $"XIVHeadless {GraphicsStatus().State} ({lease.Remaining(Environment.TickCount64)} ms)");
    }

    private object ReadIpc()
    {
        if (disposed || !framework.IsInFrameworkUpdateThread) throw new InvalidOperationException("Requires framework thread");
        return JsonSerializer.SerializeToElement(sampler.Read(frame, GraphicsStatus()), Protocol.Json);
    }

    private Task<Reply> HandlePipe(int command, CancellationToken token)
    {
        return framework.RunOnFrameworkThread(() =>
        {
            token.ThrowIfCancellationRequested();
            if (disposed) return new Reply(false, "stopped", null);
            try
            {
                var error = SetMode(command);
                return new Reply(error == null, error, sampler.Read(frame, GraphicsStatus()));
            }
            catch (Exception ex)
            {
                Restore();
                if (Environment.TickCount64 >= nextError)
                {
                    nextError = Environment.TickCount64 + 60000;
                    log.Error(ex, "Snapshot failed");
                }
                return new Reply(false, "snapshot failed", null);
            }
        });
    }

    public void Dispose()
    {
        disposed = true;
        framework.Update -= Update;
        stop.Cancel();
        preview.Dispose();
        trial.Show();
        if (framework.IsInFrameworkUpdateThread || framework.IsFrameworkUnloading) Restore();
        else if (lease.Owns) _ = framework.RunOnFrameworkThread(Restore);
        provider.UnregisterFunc();
        commands.RemoveHandler(Command);
        _ = listener.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default);
    }
}
