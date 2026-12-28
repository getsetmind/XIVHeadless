using System.Runtime.InteropServices;

namespace XIVHeadless;

// Also compiled by PowerShell probes. Environment.TickCount64 can use a
// different clock after sleep. Deadlines cross processes and must agree
// with the renderer's GetTickCount64, including its bound on future values.
public static class PreviewClock
{
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern long GetTickCount64();

    public static long Deadline() => GetTickCount64() + 2000;
    public static bool Active(long until) => Active(until, GetTickCount64());
    internal static bool Active(long until, long now) => until > now && until - now <= 2500;
}
