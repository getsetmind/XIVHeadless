using System.Runtime.InteropServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using Win32 = TerraFX.Interop.Windows.Windows;
using XIVHeadless;

unsafe
{
    var expected = Environment.GetEnvironmentVariable("XIVHEADLESS_DRIVER") switch
    {
        "null" => Backend.Null,
        "switch" => Backend.Switch,
        "warp" => Backend.Warp,
        "texture" => Backend.Texture,
        _ => Backend.Default
    };
    if (ActiveDevice.Read(0).Verified || ActiveDevice.Request(0, expected, 1))
        throw new Exception("Null pointer was considered a device");
    var iid = typeof(IDXGIFactory1).GUID;
    Marshal.ThrowExceptionForHR(CreateDXGIFactory1(in iid, out nint factory));
    HWND window = default;
    try
    {
        var surface = Environment.GetEnvironmentVariable("XIVHEADLESS_SURFACE");
        bool windowless = surface is "texture" or "composition";
        if (windowless)
        {
            if ((surface, expected) is not (("composition", Backend.Warp) or ("texture", Backend.Texture)))
                throw new Exception("Backend and surface mismatch");
            fixed (char* name = "FFXIVGAME")
            {
                WNDCLASSEXW cls = default;
                cls.cbSize = (uint)sizeof(WNDCLASSEXW);
                cls.lpszClassName = name;
                cls.hInstance = (HINSTANCE)Win32.GetModuleHandleW(null);
                cls.lpfnWndProc = &TestWindowProc;
                if (Win32.RegisterClassExW(&cls) == 0) throw new Exception("Fixture class unavailable");
                window = Win32.CreateWindowExW(0, name, null, WS.WS_POPUP, 0, 0, 64, 64, default, default, cls.hInstance, null);
            }
            if (Win32.IsWindow(window)) throw new Exception("Fixture created a real game window");
        }
        else
        {
            fixed (char* name = "STATIC")
                window = Win32.CreateWindowExW(0, name, null, WS.WS_POPUP, 0, 0, 64, 64, default, default, default, null);
        }
        if (window == HWND.NULL) throw new Exception("No test window");
        DXGI_SWAP_CHAIN_DESC desc = default;
        desc.OutputWindow = window;
        desc.Windowed = true;
        desc.BufferDesc.Width = desc.BufferDesc.Height = 64;
        desc.BufferDesc.Format = DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM;
        desc.SampleDesc.Count = 1;
        desc.BufferUsage = 32;
        desc.BufferCount = 2;
        Marshal.ThrowExceptionForHR(D3D11CreateDeviceAndSwapChain(0, 1, 0, 32, 0, 0, 7, &desc,
            out nint swap, out nint d, out uint level, out nint c));
        try
        {
            var chain = (IDXGISwapChain*)swap;
            Marshal.ThrowExceptionForHR(chain->Present(0, 0));
            var active = ActiveDevice.Read(d);
            if (windowless != active.Windowless || expected != active.Mode)
                throw new Exception("Surface evidence did not match the requested test");
            if (windowless)
            {
                if (active.Surface?.Schema != (expected == Backend.Texture ? 2u : 1u))
                    throw new Exception("Wrong surface schema");
                if (active.Report is not { Frame: 1 } || active.Surface is not { Frame: 1 })
                    throw new Exception("A single Present must advance both counters exactly once");
                DXGI_SWAP_CHAIN_DESC actual = default;
                Marshal.ThrowExceptionForHR(chain->GetDesc(&actual));
                if (actual.OutputWindow != HWND.NULL) throw new Exception("Unexpected DXGI output window");
                Console.WriteLine($"Managed {surface} surface verified, no game HWND");
                if (args is ["--session"])
                {
                    Fixture.Exercise(d, (ID3D11DeviceContext*)c, chain);
                    return;
                }
                if (Environment.GetEnvironmentVariable("XIVHEADLESS_DISPLAY") == "switchable")
                {
                    ViewerCheck.Run(d, chain);
                    return;
                }
            }
            if (active.Adapter == null || active.Mode != expected || active.Verified != (expected == Backend.Null))
                throw new Exception("Active device mismatch");
            if (ActiveDevice.Request(d, expected, 3001) || ActiveDevice.Request(d, expected, -1))
                throw new Exception("Accepted invalid duration");
            if (expected is Backend.Switch or Backend.Warp or Backend.Texture)
            {
                if (!active.Switchable || active.Report is not { Active: false } initial ||
                    !ActiveDevice.Request(d, expected, 2000))
                    throw new Exception("Failed to set lease");
                Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                if (ActiveDevice.Read(d).Report is not { Active: true } during || during.Frame != initial.Frame + 1)
                    throw new Exception("Failed to observe lease");
                // The renderer must ignore this call. The native probe exercises real shaders and readbacks.
                ((ID3D11DeviceContext*)c)->Draw(0, 0);
                if (!ActiveDevice.Request(d, expected, 0)) throw new Exception("Failed to release");
                Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                if (ActiveDevice.Read(d).Report is not { Active: false } after ||
                    after.SkippedDraws != initial.SkippedDraws + 1 || after.ForwardedDraws != initial.ForwardedDraws)
                    throw new Exception("Counter or restoration mismatch");
                // Drive the exact managed state machine used by the plugin.
                var ptr = d;
                var display = new TrialDisplay(() => ptr, () => 0);
                long now = Environment.TickCount64;
                if (!display.Observe(now, true, 0) || !display.CanBlank || !display.Begin(now, 10000))
                    throw new Exception("Controller not ready");
                for (int i = 1; i <= 8; i++)
                {
                    Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                    ((ID3D11DeviceContext*)c)->Draw(0, 0);
                    Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                    if (!display.Observe(now + i * 250, true, 10000 - i * 250) ||
                        display.Stats is not { Active: true } status || status.SkippedDraws != after.SkippedDraws + (ulong)i)
                        throw new Exception("Controller failed to observe skipped work");
                }
                display.Observe(now + 2100, false, 0);
                Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                if (display.Blanking || ActiveDevice.Read(d).Report is not { Active: false })
                    throw new Exception("Controller did not restore on logout");
                if (!display.Begin(now + 2200, 5000)) throw new Exception("Cannot resume");
                ptr = 0;
                if (display.Observe(now + 2400, true, 4800) || display.Blanking || display.Hidden)
                    throw new Exception("Lost device should cancel");
                if (!ActiveDevice.Request(d, expected, 0)) throw new Exception("Reset after lost device failed");
                Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                ptr = d;
                if (!display.Begin(now + 2600, 5000) || display.Observe(now + 4600, true, 3000) || display.Blanking)
                    throw new Exception("Stale presentation should cancel");
                Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                var lease = new RenderLease();
                bool disabled = false;
                void Write(bool value) => disabled = value;
                lease.Observe(now, IdleScene.World, 1, false, Write);
                display.Observe(now + 5000, true, 0);
                string? Request(int cmd) => display.Pause(cmd, lease, now + 5000, 1, disabled, Write);
                if (Request(RenderCommand.HoldStart | 21) != null || !disabled || Request(RenderCommand.HoldStart | 22) == null)
                    throw new Exception("Failed to obtain an exclusive hold");
                if (Request(RenderCommand.HoldEnd | 22) == null || !disabled) throw new Exception("Another holder released");
                if (Request(RenderCommand.BlankBase + 9) != null || Request(RenderCommand.HoldEnd | 21) == null ||
                    Request(RenderCommand.HoldExtend | 21) == null || !disabled)
                    throw new Exception("A stale request displaced a manual lease");
                display.End();
                lease.Release(1, disabled, Write);
                if (Request(RenderCommand.HoldExtend | 21) == null || disabled)
                    throw new Exception("Hold was resurrected");
                Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                if (expected == Backend.Warp)
                {
                    long when = now + 6000;
                    display.Observe(when, true, 0);
                    if (display.Pause(RenderCommand.BlankBase + 20, lease, when, 1, false, Write) != null ||
                        display.Status(lease, when, disabled, null).State != "pending")
                        throw new Exception("WARP must drain queued frames before suppressing draws");
                    for (int i = 1; i <= 3; i++)
                    {
                        Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                        if (!display.Observe(when + i * 1000, true, 20000 - i * 1000))
                            throw new Exception("WARP gave up while draining");
                        if (i < 3 && display.Stats is { Active: true })
                            throw new Exception("Early WARP suppression");
                    }
                    ((ID3D11DeviceContext*)c)->Draw(0, 0);
                    Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                    if (!display.Observe(when + 3200, true, 16800) || display.Stats is not { Active: true })
                        throw new Exception("WARP did not activate after draining");
                    display.End();
                    lease.Release(1, disabled, Write);
                    Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                    display.Observe(when + 4000, true, 0);
                    if (display.Pause(RenderCommand.BlankBase + 20, lease, when + 4000, 1, false, Write) != null ||
                        display.Observe(when + 10001, true, 13999) || display.Blanking)
                        throw new Exception("WARP drain without progress was not cancelled");
                    lease.Release(1, disabled, Write);
                    Console.WriteLine("WARP slow start, activation and stall cancellation passed");
                }
                if (args is ["--exercise"]) Fixture.Exercise(d, (ID3D11DeviceContext*)c, chain);
            }
            else if (ActiveDevice.Request(d, Backend.Switch, 1) || active.Switchable)
                throw new Exception("Non-switchable device accepted a request");
            Console.WriteLine($"Managed DXGI: {active.Adapter} level={level:X} mode={expected} verified={active.Verified} switchable={active.Switchable}");
        }
        finally { Marshal.Release(swap); Marshal.Release(c); Marshal.Release(d); }
    }
    finally
    {
        if (window != HWND.NULL && Win32.IsWindow(window)) Win32.DestroyWindow(window);
        Marshal.Release(factory);
    }
}

[UnmanagedCallersOnly]
static LRESULT TestWindowProc(HWND hwnd, uint msg, WPARAM w, LPARAM l) => Win32.DefWindowProcW(hwnd, msg, w, l);

[DllImport("dxgi.dll")]
static extern int CreateDXGIFactory1(in Guid guid, out nint factory);
[DllImport("d3d11.dll")]
static extern unsafe int D3D11CreateDeviceAndSwapChain(nint adapter, int type, nint software, uint flags, nint levels,
    uint count, uint sdk, DXGI_SWAP_CHAIN_DESC* desc, out nint swap, out nint device, out uint level, out nint context);
