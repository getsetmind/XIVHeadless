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
    private readonly TrialLobby lobby;
    private readonly TrialInn inn;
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
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        .EndsWith("8de5337fa4288a68ff049247619d52a4c92fbaaa", StringComparison.Ordinal) == true;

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
        lobby = new TrialLobby(gui, data);
        inn = new TrialInn(pi, gui, data, objects, targets, log);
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
                ex => log.Warning(ex, "Observer endpoint unavailable"), stop.Token, HandleLobby));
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
        if (inn.Walking) inn.Observe(client.IsLoggedIn && client.TerritoryType == 132 && CanPause());
        try
        {
            var now = Environment.TickCount64;
            bool same = lastTerritory == client.TerritoryType;
            lastTerritory = client.TerritoryType;
            Manager* r = KnownLayout ? Manager.Instance() : null;
            lease.Observe(now, same && CanPause(), (nint)r, r != null && r->Is3DRenderingDisabled, WriteFlag);
            if (trial.Enabled && !trial.Observe(now, client.IsLoggedIn, lease.Remaining(now))) Restore();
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
        if (command == Wire.Restore) { Restore(); trial.CancelHide(); return null; }
        if (command == Wire.Snapshot) return null;
        if (Wire.HoldOperation(command) != Wire.HoldEnd && !CanPause()) return "3D pause requires idle gameplay";
        Manager* r = KnownLayout ? Manager.Instance() : null;
        return trial.Pause(command, lease, Environment.TickCount64, (nint)r, r != null && r->Is3DRenderingDisabled, WriteFlag);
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

    private Task<Reply> HandleLobby(LobbyRequest request, string name, CancellationToken token)
    {
        if (request == LobbyRequest.ExitWarp) return ExitTrial(token, name);
        return framework.RunOnFrameworkThread(() =>
        {
            token.ThrowIfCancellationRequested();
            if (disposed || blocked || !KnownLayout || !trial.Enabled || !(trial.CanBlank || trial.Verified))
                return new Reply(false, "Verified test device required.", null);
            if (Environment.GetEnvironmentVariable("XIVHEADLESS_SURFACE") == "composition" && !GraphicsStatus().Windowless)
                return new Reply(false, "No live windowless surface. No lobby action taken.", null);
            if (Wire.IsInn((int)request))
            {
                if (!client.IsLoggedIn || client.TerritoryType != 132 || objects.LocalPlayer?.Name.TextValue != name ||
                    !GraphicsStatus().Windowless || condition[ConditionFlag.InCombat] ||
                    condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51])
                    return new(false, "Expected the named character in windowless New Gridania.", null);
                if (request is LobbyRequest.InnWalk or LobbyRequest.InnInteract &&
                    (!CanPause() || !condition[ConditionFlag.NormalConditions] ||
                     condition.AnyExcept(ConditionFlag.NormalConditions)))
                    return new(false, "Wait for idle gameplay before moving or interacting.", null);
                return inn.Step(request);
            }
            if (client.IsLoggedIn && objects.LocalPlayer is { } player)
            {
                if (player.Name.TextValue == name)
                    return new Reply(true, null, null, "Requested character is in the world.", EntryAction.Arrived);
                return new Reply(false, "A different character is already in the world. Nothing changed.", null);
            }
            if (request == LobbyRequest.Verify || client.IsLoggedIn || objects.LocalPlayer != null || lease.Owns)
                return new Reply(false, "Game is changing state.", null);
#if TRIAL_CHARACTER_SELECTION
            return lobby.Step(request, name);
#else
            return new Reply(false, "The optional ECommons trial helper is not installed.", null);
#endif
        });
    }

    private int exitPending;
    private bool IsExitTarget(string? ordinaryPlayer)
    {
        if (disposed || blocked || !KnownLayout || !trial.Enabled) return false;
        var graphics = GraphicsStatus();
        if (ordinaryPlayer == null)
            return graphics.Windowless && Environment.GetEnvironmentVariable("XIVHEADLESS_SURFACE") == "composition";
        var original = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "XIVHeadless", "Trial", "Client", "game", "ffxiv_dx11.exe");
        return string.Equals(Environment.ProcessPath, original, StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable("XIVHEADLESS_SURFACE")) &&
            graphics is { Draw.Backend: "warp", ActiveAdapter: "1414:008C", Surface: null } &&
            client.IsLoggedIn && objects.LocalPlayer?.Name.TextValue == ordinaryPlayer;
    }

    private async Task<Reply> ExitTrial(CancellationToken token, string? ordinaryPlayer = null)
    {
        if (Interlocked.Exchange(ref exitPending, 1) != 0)
            return new(false, "A shutdown request is already pending.", null);
        try
        {
            ulong player = 0;
            uint area = 0;
            var until = Environment.TickCount64 + 5000;
            while (Environment.TickCount64 < until)
            {
                var result = await framework.RunOnFrameworkThread<Reply?>(() =>
                {
                    token.ThrowIfCancellationRequested();
                    if (Environment.TickCount64 >= until || !IsExitTarget(ordinaryPlayer))
                        return new(false, "Trial, player or timing check failed. No action taken.", null);
                    if (player != 0)
                    {
                        if (!CanPause() || objects.LocalPlayer?.GameObjectId != player || client.TerritoryType != area)
                            return new(false, "Game state changed. No confirmation sent.", null);
                        return lobby.ConfirmShutdown();
                    }
                    if (client.IsLoggedIn)
                    {
                        if (!CanPause() || !condition[ConditionFlag.NormalConditions] ||
                            condition.AnyExcept(ConditionFlag.NormalConditions) || objects.LocalPlayer is not { } current ||
                            current.GameObjectId == 0)
                            return new(false, "Wait for idle gameplay before exiting.", null);
                        player = current.GameObjectId;
                        area = client.TerritoryType;
                    }
                    else if (objects.LocalPlayer != null)
                        return new(false, "Game is changing state.", null);
                    return lobby.BeginShutdown(client.IsLoggedIn);
                });
                if (result != null) return result;
                await Task.Delay(200, token);
            }
            return new(false, "No matching logout prompt. Nothing confirmed.", null);
        }
        finally { Interlocked.Exchange(ref exitPending, 0); }
    }

    private Task<Reply> HandlePipe(int command, CancellationToken token)
    {
        if (command == Wire.ExitWindowless) return ExitTrial(token);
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
        if (framework.IsInFrameworkUpdateThread) inn.Observe(false);
        stop.Cancel();
        trial.Show();
        if (framework.IsInFrameworkUpdateThread || framework.IsFrameworkUnloading) Restore();
        else if (lease.Owns) _ = framework.RunOnFrameworkThread(Restore);
        provider.UnregisterFunc();
        commands.RemoveHandler(Command);
        _ = listener.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default);
    }
}
