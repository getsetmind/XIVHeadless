using System.Runtime.InteropServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using Win32 = TerraFX.Interop.Windows.Windows;

namespace XIVHeadless;

internal enum Backend : uint { Default, Null, Switch, Warp, Texture }

[StructLayout(LayoutKind.Sequential)]
internal struct FrameReport
{
    public ulong Frame, Until, ForwardedDraws, SkippedDraws, SkippedDispatches, SkippedClears;
    internal bool Active => Until > Win32.GetTickCount64();
}

internal readonly record struct DeviceInfo(string? Adapter, Backend Mode, FrameReport? Report, SurfaceReport? Surface = null)
{
    internal bool Verified => Mode == Backend.Null && Adapter == "0000:0000";
    internal bool Switchable => Mode is Backend.Switch or Backend.Warp or Backend.Texture && Report.HasValue;
    internal string Label => Mode switch { Backend.Warp => "warp", Backend.Texture => "texture", _ => "hardware" };
    internal bool Windowless => Surface is { } surface && Report is { } report &&
        surface.Matches(Label, Adapter, report.Frame);
}

internal static unsafe class ActiveDevice
{
    private static readonly Guid BackendId = new("c40088c1-f043-41f2-bf99-fde6a30040cc");
    private static readonly Guid DeadlineId = new("68ad42b8-783b-4943-8f5a-7b72d1d44831");
    private static readonly Guid IdleId = new("085ee6f0-4389-4e1c-b9c2-d00bb69df558");
    private static readonly Guid StatsId = new("d464fbbc-5ab0-4525-afa0-5890079050d2");
    private static readonly Guid SurfaceId = new("1cc2de82-11af-4c9d-8a6e-3944c5020ff4");

    private static T? ReadField<T>(ID3D11Device* d, Guid id) where T : unmanaged
    {
        T data = default;
        uint size = (uint)sizeof(T);
        return d->GetPrivateData(&id, &size, &data).SUCCEEDED && size == sizeof(T) ? data : null;
    }

    private static string? ReadAdapter(IUnknown* device)
    {
        var iid = typeof(IDXGIDevice).GUID;
        IDXGIDevice* dx = null;
        if (device->QueryInterface(&iid, (void**)&dx).FAILED || dx == null) return null;
        try
        {
            IDXGIAdapter* adapter = null;
            if (dx->GetAdapter(&adapter).FAILED || adapter == null) return null;
            try
            {
                DXGI_ADAPTER_DESC desc;
                if (adapter->GetDesc(&desc).FAILED) return null;
                return $"{desc.VendorId:X4}:{desc.DeviceId:X4}";
            }
            finally { adapter->Release(); }
        }
        finally { dx->Release(); }
    }

    private static ID3D11Device* Acquire(nint pointer)
    {
        var device = (IUnknown*)pointer;
        var id = typeof(ID3D11Device).GUID;
        ID3D11Device* d3d = null;
        return device != null && device->QueryInterface(&id, (void**)&d3d).SUCCEEDED ? d3d : null;
    }

    internal static DeviceInfo Read(nint ptr)
    {
        ID3D11Device* d = Acquire(ptr);
        if (d == null) return default;
        try
        {
            string? adapter = ReadAdapter((IUnknown*)d);
            var mode = ReadField<Backend>(d, BackendId) ?? Backend.Default;
            if (adapter == null || mode == Backend.Warp && adapter != "1414:008C" ||
                mode is Backend.Switch or Backend.Texture && !SurfaceReport.HardwareAdapter(adapter))
                mode = Backend.Default;
            var report = mode is Backend.Switch or Backend.Warp or Backend.Texture ? ReadField<FrameReport>(d, StatsId) : null;
            var surface = mode is Backend.Warp or Backend.Texture ? ReadField<SurfaceReport>(d, SurfaceId) : null;
            return new(adapter, mode, report, surface);
        }
        finally { d->Release(); }
    }

    // Older renderers do not advertise this deadline. Leave them alone.
    internal static bool PaceIdle(nint ptr, bool idle)
    {
        ID3D11Device* d = Acquire(ptr);
        if (d == null) return false;
        try
        {
            if (ReadField<Backend>(d, BackendId) is not (Backend.Warp or Backend.Texture) ||
                ReadField<ulong>(d, IdleId) == null) return false;
            var key = IdleId;
            ulong until = idle ? Win32.GetTickCount64() + 1000 : 0;
            return d->SetPrivateData(&key, sizeof(ulong), &until).SUCCEEDED;
        }
        finally { d->Release(); }
    }

    // Both sides use the Win32 tick clock. The native renderer enforces the
    // same upper limit even if the managed side stops updating or is unloaded.
    internal static bool Request(nint ptr, Backend mode, long durationMs)
    {
        if (mode is not (Backend.Switch or Backend.Warp or Backend.Texture) || durationMs is < 0 or > 3000) return false;
        ID3D11Device* d = Acquire(ptr);
        if (d == null) return false;
        try
        {
            if (ReadField<Backend>(d, BackendId) != mode || ReadField<FrameReport>(d, StatsId) == null) return false;
            var key = DeadlineId;
            ulong until = durationMs == 0 ? 0 : Win32.GetTickCount64() + (ulong)durationMs;
            return d->SetPrivateData(&key, sizeof(ulong), &until).SUCCEEDED;
        }
        finally { d->Release(); }
    }
}
