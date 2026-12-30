using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

namespace XIVHeadless;

// Separate test executable only. Frame counters, D3D11 work, IPC and the
// controller are real. The idle avatar is a deterministic test fixture.
internal static unsafe class Fixture
{
    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)]
    private static extern int D3DCompile(string code, nuint length, nint sourceName, nint defines,
        nint include, string entry, string profile, uint flags, uint flags2, ID3DBlob** blob, void* errors);

    private static ID3DBlob* Compile(string code, string profile)
    {
        ID3DBlob* blob = null;
        Marshal.ThrowExceptionForHR(D3DCompile(code, (nuint)code.Length, 0, 0, 0, "main", profile, 0, 0, &blob, null));
        return blob;
    }

    internal static void Exercise(nint ptr, ID3D11DeviceContext* context, IDXGISwapChain* chain)
    {
        var dev = (ID3D11Device*)ptr;
        ID3D11Texture2D* target = null;
        ID3D11RenderTargetView* view = null;
        ID3D11VertexShader* vs = null;
        ID3D11PixelShader* ps = null;
        ID3DBlob* vsCode = null;
        ID3DBlob* psCode = null;
        try
        {
            Guid id = typeof(ID3D11Texture2D).GUID;
            Marshal.ThrowExceptionForHR(chain->GetBuffer(0, &id, (void**)&target));
            Marshal.ThrowExceptionForHR(dev->CreateRenderTargetView((ID3D11Resource*)target, null, &view));
            vsCode = Compile("float4 main(uint i:SV_VertexID):SV_Position{return float4(i==1?3:-1,i==2?-3:1,0,1);}", "vs_5_0");
            psCode = Compile("float4 main():SV_Target{return float4(0,0,1,1);}", "ps_5_0");
            Marshal.ThrowExceptionForHR(dev->CreateVertexShader(vsCode->GetBufferPointer(), vsCode->GetBufferSize(), null, &vs));
            Marshal.ThrowExceptionForHR(dev->CreatePixelShader(psCode->GetBufferPointer(), psCode->GetBufferSize(), null, &ps));
            context->VSSetShader(vs, null, 0);
            context->PSSetShader(ps, null, 0);
            D3D11_VIEWPORT viewport = new() { Width = 64, Height = 64, MaxDepth = 1 };
            context->RSSetViewports(1, &viewport);
            context->IASetPrimitiveTopology((D3D_PRIMITIVE_TOPOLOGY)4);
            Pump(ptr, context, chain, view);
        }
        finally
        {
            context->ClearState();
            if (psCode != null) psCode->Release();
            if (vsCode != null) vsCode->Release();
            if (ps != null) ps->Release();
            if (vs != null) vs->Release();
            if (view != null) view->Release();
            if (target != null) target->Release();
        }
    }

    private static void Pump(nint ptr, ID3D11DeviceContext* context, IDXGISwapChain* chain, ID3D11RenderTargetView* view)
    {
        var display = new TrialDisplay(() => ptr, () => 0);
        var lease = new RenderLease();
        var avatar = new Hero(new Point(0, 0, 0), 0, "TEST", 1, 1, 1, 1, 1, null, []);
        var queue = new ConcurrentQueue<(int Command, TaskCompletionSource<Reply> Reply, CancellationToken Token)>();
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        long frame = 0;
        bool paused = false;
        void Write(bool value) => paused = value;
        int samples = 0;
        Task<WorldStatus> Status(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string scenario = $"world-test-{Environment.ProcessId}.txt";
            string mode = File.Exists(scenario) ? File.ReadAllText(scenario).Trim() : "world";
            long current = mode == "stale" ? 1 : Volatile.Read(ref frame);
            uint area = mode == "travel" ? (uint)++samples : 1u;
            return Task.FromResult(WorldStatus.Sample(current, mode != "title", mode == "loading",
                mode == "missing" ? null : area));
        }
        var listener = Wire.Listen(Environment.ProcessId, (cmd, token) =>
        {
            var reply = new TaskCompletionSource<Reply>(TaskCreationOptions.RunContinuationsAsynchronously);
            queue.Enqueue((cmd, reply, token));
            return reply.Task;
        }, ex => Console.Error.WriteLine(ex.Message), stop.Token, Status);
        var clock = Stopwatch.StartNew();
        float* color = stackalloc float[4] { 1, 0, 0, 1 };
        try
        {
            Console.WriteLine("D3D11 fixture only. No game process or account.");
            while (!stop.IsCancellationRequested && !File.Exists($"stop-{Environment.ProcessId}.txt"))
            {
                var now = Environment.TickCount64;
                ++frame;
                lease.Observe(now, IdleScene.World, 1, paused, Write);
                if (!display.Observe(now, true, lease.Remaining(now))) lease.Release(1, paused, Write);
                while (queue.TryDequeue(out var item))
                {
                    if (item.Token.IsCancellationRequested) { item.Reply.TrySetCanceled(); continue; }
                    string? error = null;
                    if (item.Command == RenderCommand.Restore)
                    {
                        display.End();
                        lease.Release(1, paused, Write);
                    }
                    else if (item.Command != RenderCommand.Snapshot)
                        error = display.Pause(item.Command, lease, now, 1, paused, Write);
                    var state = display.Status(lease, now, paused, display.Adapter);
                    var w = new World(Protocol.Version, Environment.ProcessId, frame, DateTimeOffset.UtcNow,
                        "world", 1, "D3D11 fixture", avatar, null, ["NormalConditions"], [], [], [], null, state, [], 0, 0);
                    item.Reply.TrySetResult(new Reply(error == null, error, w));
                }

                context->OMSetRenderTargets(1, &view, null);
                context->ClearRenderTargetView(view, color);
                if (!paused) context->Draw(3, 0);
                context->Draw(3, 0);
                context->OMSetRenderTargets(0, null, null);
                Marshal.ThrowExceptionForHR(chain->Present(0, 0));
                if (clock.ElapsedMilliseconds >= 3400 && display.CanBlank && !File.Exists($"ready-{Environment.ProcessId}.txt"))
                    File.WriteAllText($"ready-{Environment.ProcessId}.txt", "fixture");
                Thread.Sleep(30);
            }
        }
        finally
        {
            stop.Cancel();
            display.End();
            lease.Release(1, paused, Write);
            listener.GetAwaiter().GetResult();
        }
    }
}
