using System.IO.MemoryMappedFiles;

namespace XIVHeadless;

// Only inspect the viewer heartbeat. A missing or inaccessible mapping means
// we cannot safely pause 3D in a switchable session.
internal sealed class PreviewDemand : IDisposable
{
    private readonly string? mode = (Environment.GetEnvironmentVariable("XIVHEADLESS_SURFACE"),
        Environment.GetEnvironmentVariable("XIVHEADLESS_DRIVER")) switch
    {
        ("composition", "warp") or ("texture", "texture") => Environment.GetEnvironmentVariable("XIVHEADLESS_DISPLAY"),
        _ => null
    };
    private MemoryMappedViewAccessor? view;
    private long retryAfter;

    internal bool CanSleep(long now)
    {
        if (mode == "fixed") return true;
        if (mode != "switchable" || now < retryAfter) return false;
        try
        {
            if (view == null)
            {
                using var map = MemoryMappedFile.OpenExisting(
                    $@"Local\XIVHeadless-Preview-{Environment.ProcessId}", MemoryMappedFileRights.Read);
                view = map.CreateViewAccessor(0, sizeof(long), MemoryMappedFileAccess.Read);
            }
            return !PreviewClock.Active(view.ReadInt64(0));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Dispose();
            retryAfter = now + 3000;
            return false;
        }
    }

    public void Dispose()
    {
        view?.Dispose();
        view = null;
    }
}
