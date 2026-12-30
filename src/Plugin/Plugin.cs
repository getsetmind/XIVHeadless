using System.Text.Json;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;

namespace XIVHeadless;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/xivheadless";
    private readonly IFramework framework;
    private readonly ICommandManager commands;
    private readonly IChatGui chat;
    private readonly IPluginLog log;
    private readonly ICallGateProvider<object> provider;
    private readonly Sampler sampler;
    private readonly RenderController render;
    private long nextError;
    private readonly CancellationTokenSource stop = new();
    private readonly Task listener;
    private volatile bool disposed;
    private long frame;

    public Plugin(IDalamudPluginInterface pi, IFramework framework, ICommandManager commands, IClientState client,
        ICondition condition, IObjectTable objects, ITargetManager targets, IPartyList party, IGameGui gui,
        IDataManager data, IChatGui chat, IPluginLog log, IGameInventory inventory, IFateTable fates)
    {
        this.framework = framework;
        this.commands = commands;
        this.chat = chat;
        this.log = log;
        var trial = new TrialDisplay(() => pi.UiBuilder.DeviceHandle, () => pi.UiBuilder.WindowHandlePtr);
        render = new(client, condition, objects, gui, log, trial);
        sampler = new(client, condition, objects, targets, party, gui, data, pi,
            new ContextReader(inventory, fates, data), RenderController.KnownLayout);
        provider = pi.GetIpcProvider<object>("XIVHeadless.MCP.Snapshot");
        if (!commands.AddHandler(Command, new CommandInfo(Handle)
        { HelpMessage = "/xivheadless status | pause <1-300> | blank <1-300> | off" }))
            throw new InvalidOperationException("Command already registered");
        try
        {
            provider.RegisterFunc(ReadIpc);
            framework.Update += Update;
            listener = Task.Run(() => Wire.Listen(Environment.ProcessId, HandlePipe,
                ex => log.Warning(ex, "Observer endpoint unavailable"), stop.Token, ReadWorldStatus));
        }
        catch
        {
            framework.Update -= Update;
            commands.RemoveHandler(Command);
            stop.Dispose();
            throw;
        }
    }

    private void Update(IFramework _)
    {
        if (disposed) return;
        frame++;
        render.Update();
    }

    private void Handle(string _, string arguments)
    {
        string[] args = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int? command = args.Length == 0 ? RenderCommand.Snapshot : RenderCommand.Parse(args, allowVisible: false);
        var error = command is int value ? render.SetMode(value)
            : "Use /xivheadless status | pause <1-300> | blank <1-300> | off";
        chat.Print(error ?? $"XIVHeadless {render.Status().State} ({render.Remaining} ms)");
    }

    private object ReadIpc()
    {
        if (disposed || !framework.IsInFrameworkUpdateThread) throw new InvalidOperationException("Requires framework thread");
        return JsonSerializer.SerializeToElement(sampler.Read(frame, render.Status()), Protocol.Json);
    }

    private Task<WorldStatus> ReadWorldStatus(CancellationToken token) =>
        framework.RunOnFrameworkThread(() =>
        {
            token.ThrowIfCancellationRequested();
            return disposed ? default : sampler.ReadStatus(frame);
        });

    private Task<Reply> HandlePipe(int command, CancellationToken token)
    {
        return framework.RunOnFrameworkThread(() =>
        {
            token.ThrowIfCancellationRequested();
            if (disposed) return new Reply(false, "stopped", null);
            try
            {
                var error = render.SetMode(command);
                return new Reply(error == null, error, sampler.Read(frame, render.Status()));
            }
            catch (Exception ex)
            {
                render.Restore();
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
        render.Shutdown(framework);
        provider.UnregisterFunc();
        commands.RemoveHandler(Command);
        _ = listener.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default);
    }
}
