using TerraFX.Interop.Windows;
using Win32 = TerraFX.Interop.Windows.Windows;

namespace XIVHeadless;

// The opt-in trial may hide its own game window after positive confirmation.
// Never enumerate windows, interact with inputs or access another application's UI.
internal sealed class TrialDisplay(Func<nint> getDevice, Func<nint> getWindow)
{
    private readonly Backend mode = Environment.GetEnvironmentVariable("XIVHEADLESS_DRIVER") switch
    {
        "null" => Backend.Null,
        "switch" => Backend.Switch,
        "warp" => Backend.Warp,
        _ => Backend.Default
    };
    private bool hide = Environment.GetEnvironmentVariable("XIVHEADLESS_HIDE") == "1";
    private HWND ours;
    private long next, renew, lastPresentAt, started;
    private bool pacing;
    private long nextPace;
    private ulong initialSkips;
    private ulong? drainFrame;
    private int holder;
    private bool keepVisible;
    private DeviceInfo device;
    internal bool Requested => mode == Backend.Null;
    internal bool Enabled => mode != Backend.Default;
    internal bool Verified => Requested && device.Verified;
    internal bool Windowless => mode == Backend.Warp && device.Mode == mode &&
        device.Adapter == "1414:008C" && device.Surface is { Valid: true } surface &&
        device.Report is { } report && report.Frame >= surface.Frame && report.Frame - surface.Frame < 15;
    internal bool CanBlank => mode == device.Mode && device.Switchable;
    internal unsafe bool Hidden
    {
        get
        {
            uint pid;
            return ours != HWND.NULL && Win32.GetWindowThreadProcessId(ours, &pid) != 0 &&
                pid == Environment.ProcessId && !Win32.IsWindowVisible(ours);
        }
    }
    internal bool Blanking { get; private set; }
    internal string? Adapter => device.Adapter;
    internal DrawStats? Stats => device.Report is { } report && device.Mode == mode
        ? new DrawStats(mode == Backend.Warp ? "warp" : "hardware", report.Active, report.Frame, report.ForwardedDraws,
            report.SkippedDraws, report.SkippedDispatches, report.SkippedClears) : null;

    internal Graphics Status(RenderLease lease, long now, bool? disabled3D, string? adapter)
    {
        var stats = Stats;
        string state = Verified ? "null" : Blanking ? stats?.Active == true ? "blank" : "pending" : lease.State;
        return new Graphics(state, disabled3D, lease.Owns, lease.Remaining(now), adapter,
            Requested, Adapter, Hidden, Verified, stats, device.Surface);
    }

    internal string? Pause(int command, RenderLease lease, long now, nint manager, bool disabled, Action<bool> write)
    {
        if (Requested) return "Cannot switch a NULL device";
        int op = RenderCommand.HoldOperation(command);
        int owner = command & RenderCommand.OwnerMask;
        if (op == RenderCommand.HoldStart && (lease.Owns || Blanking || disabled)) return "Rendering is already paused";
        if (op is RenderCommand.HoldExtend or RenderCommand.HoldEnd)
        {
            if (holder != owner || !lease.Owns || !Blanking) return "Hold is no longer active";
            if (op == RenderCommand.HoldEnd)
            {
                End();
                lease.Release(manager, disabled, write);
                return null;
            }
            if (lease.Remaining(now) <= 0 || !disabled || Stats is not { Active: true })
                return "Hold expired or renderer unavailable";
        }
        bool blank = op != 0 || RenderCommand.IsBlank(command);
        if (blank && !CanBlank) return "No compatible renderer on this session. Start a Switch or Warp trial.";
        int seconds = op != 0 ? RenderCommand.HoldSeconds : blank ? RenderCommand.BlankDuration(command) : command;
        var error = lease.Pause(now, seconds, manager, disabled, write);
        if (error != null) return error;
        // WARP can take longer to finish one full scene than the native
        // draw gate's watchdog. Drain queued frames with 3D disabled first.
        if (blank && mode == Backend.Warp && !disabled && !Blanking && device.Report is { } prior)
        {
            drainFrame = prior.Frame;
            started = now;
            next = now;
            Blanking = true;
        }
        else if (blank && drainFrame == null && !Begin(now, lease.Remaining(now)))
        {
            End();
            lease.Release(manager, true, write);
            return "Renderer is no longer ready.";
        }
        holder = op == 0 ? 0 : owner;
        keepVisible = RenderCommand.IsVisibleBlank(command);
        if (keepVisible) Show();
        if (!blank && Blanking) End();
        return null;
    }

    internal bool Begin(long now, long remaining)
    {
        if (mode is not (Backend.Switch or Backend.Warp) || remaining <= 0) return false;
        var ptr = getDevice();
        var current = ActiveDevice.Read(ptr);
        if (current.Mode != mode || !current.Switchable || current.Report is not { } stats ||
            !ActiveDevice.Request(ptr, mode, Math.Min(remaining, 2000))) return false;
        if (!Blanking)
        {
            initialSkips = stats.SkippedDraws;
            started = now;
        }
        device = current;
        Blanking = true;
        lastPresentAt = now;
        renew = now + 400;
        next = now;
        return true;
    }

    internal bool Observe(long now, bool inWorld, long remaining)
    {
        if (!Enabled) return true;
        if (Blanking && (!inWorld || remaining <= 0)) End();
        if (!inWorld) Show();
        if (now < next) return true;
        next = now + (Blanking ? 100 : Requested ? 1000 : 200);
        nint ptr;
        try { ptr = getDevice(); }
        catch (InvalidOperationException) when (!Blanking) { device = default; return true; }
        var current = ActiveDevice.Read(ptr);
        if (Blanking && drainFrame is ulong baseline)
        {
            if (current.Mode != mode || current.Report is not { } report || report.Frame < baseline || now - started >= 6000)
            {
                End();
                return false;
            }
            device = current;
            next = now + 50;
            if (report.Frame - baseline < 3) return true;
            drainFrame = null;
            initialSkips = report.SkippedDraws;
            started = now;
            if (Begin(now, remaining)) return true;
            End();
            return false;
        }
        if (current.Report?.Frame != device.Report?.Frame) lastPresentAt = now;
        device = current;
        if (Blanking)
        {
            if (current.Mode != mode || !current.Switchable || now - lastPresentAt > 1500 ||
                (now >= renew && !ActiveDevice.Request(ptr, mode, Math.Min(remaining, 2000))))
            {
                End();
                return false;
            }
            if (now >= renew) renew = now + 400;
        }
        var active = Blanking && current.Report is { Active: true } s && s.SkippedDraws > initialSkips;
        if (Blanking && !active && now - started > 1500)
        {
            End();
            return false;
        }
        if (hide && !keepVisible && inWorld && (Verified || active)) Hide();
        else Show();
        return true;
    }

    internal void Pace(long now, bool idle)
    {
        idle = idle && Windowless && !Blanking;
        if (idle ? now < nextPace : !pacing) return;
        try
        {
            bool accepted = ActiveDevice.PaceIdle(getDevice(), idle);
            pacing = idle && accepted;
            nextPace = idle ? now + (accepted ? 400 : 3000) : 0;
        }
        catch (InvalidOperationException)
        {
            // Device lost. The last request expires even if the plugin unloads.
            pacing = false;
            nextPace = 0;
        }
    }

    internal void End()
    {
        Show();
        if (!Blanking) return;
        drainFrame = null;
        holder = 0;
        keepVisible = false;
        Blanking = false;
        next = 0;
        try { ActiveDevice.Request(getDevice(), mode, 0); }
        catch (InvalidOperationException) { /* The graphics device is being released. */ }
    }

    internal void CancelHide()
    {
        if (Requested) hide = false;
        End();
    }

    private unsafe void Hide()
    {
        if (ours != HWND.NULL) return;
        var window = (HWND)getWindow();
        uint pid;
        if (window != HWND.NULL && Win32.GetWindowThreadProcessId(window, &pid) != 0 &&
            pid == Environment.ProcessId && Win32.IsWindowVisible(window) &&
            Win32.ShowWindowAsync(window, SW.SW_HIDE)) ours = window;
    }

    internal unsafe void Show()
    {
        uint pid;
        if (ours != HWND.NULL && Win32.GetWindowThreadProcessId(ours, &pid) != 0 && pid == Environment.ProcessId)
            Win32.ShowWindowAsync(ours, SW.SW_SHOWNOACTIVATE);
        ours = HWND.NULL;
    }
}
