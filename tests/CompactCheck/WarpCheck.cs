using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Lumina.Data.Files;
using TerraFX.Interop.DirectX;

// A CPU-only Direct3D device. No game process, HWND, swap chain or draw calls.
internal sealed unsafe class WarpCheck : IDisposable
{
    [DllImport("d3d11.dll", ExactSpelling = true)]
    static extern int D3D11CreateDevice(nint adapter, D3D_DRIVER_TYPE driver, nint software, uint flags,
        nint featureLevels, uint count, uint version, ID3D11Device** device, D3D_FEATURE_LEVEL* level, nint context);

    private ID3D11Device* device;
    private readonly Dictionary<TexFile.TextureFormat, int> formats = [];
    private readonly List<nint> held = [];
    private int released;
    private long levels;
    private long bytes;

    public WarpCheck()
    {
        ID3D11Device* result;
        D3D_FEATURE_LEVEL level;
        Marshal.ThrowExceptionForHR(D3D11CreateDevice(0, D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP, 0, 0,
            0, 0, 7, &result, &level, 0));
        device = result;
        Console.WriteLine($"WARP feature level {level}");
    }

    public void Upload(TexFile.TexHeader header, byte[] data, bool retain = false)
    {
        var (format, pixels, size) = Layout(header.Format);
        var desc = new D3D11_TEXTURE2D_DESC
        {
            Width = header.Width,
            Height = header.Height,
            MipLevels = (uint)header.MipCount,
            ArraySize = 1,
            Format = format,
            Usage = D3D11_USAGE.D3D11_USAGE_IMMUTABLE,
            BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE
        };
        desc.SampleDesc.Count = 1;

        if (desc.MipLevels is < 3 or > 13 || data.Length < 80)
            throw new InvalidDataException("Invalid texture header.");
        D3D11_SUBRESOURCE_DATA* init = stackalloc D3D11_SUBRESOURCE_DATA[(int)desc.MipLevels];
        ID3D11Texture2D* texture = null;
        fixed (byte* ptr = data)
        {
            for (int i = 0; i < desc.MipLevels; ++i)
            {
                int width = Math.Max(1, header.Width >> i), height = Math.Max(1, header.Height >> i);
                int pitch = ((width + pixels - 1) / pixels) * size;
                int length = checked(pitch * ((height + pixels - 1) / pixels));
                int offset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(28 + 4 * i));
                int end = i + 1 == desc.MipLevels ? data.Length :
                    BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(32 + 4 * i));
                if (offset < 80 || offset > data.Length || end < offset || end > data.Length || end - offset < length)
                    throw new InvalidDataException($"Incomplete {format}, {width}x{height} mip, need {length}, have {end - offset}.");
                init[i] = new D3D11_SUBRESOURCE_DATA
                {
                    pSysMem = ptr + offset, SysMemPitch = (uint)pitch, SysMemSlicePitch = (uint)length
                };
                bytes += length;
            }
            Marshal.ThrowExceptionForHR(device->CreateTexture2D(&desc, init, &texture));
        }
        try
        {
            ID3D11ShaderResourceView* view;
            Marshal.ThrowExceptionForHR(device->CreateShaderResourceView((ID3D11Resource*)texture, null, &view));
            if (retain) held.Add((nint)view);
            else view->Release();
            formats[header.Format] = formats.GetValueOrDefault(header.Format) + 1;
            levels += header.MipCount;
        }
        finally { texture->Release(); }

        // WARP can defer destroying unbound resources until its command
        // queue is flushed. The full check never draws or presents a frame.
        if (!retain && ++released % 1024 == 0)
        {
            ID3D11DeviceContext* context;
            device->GetImmediateContext(&context);
            context->Flush();
            context->Release();
        }
    }

    public static void Measure(List<(TexFile.TexHeader Header, byte[] Data)> sample,
        (TexFile.TexHeader Header, byte[] Data) warmup)
    {
        if (sample.Count == 0) throw new InvalidDataException("No textures to measure.");
        // Decode first. Compare the cost of simultaneously retained views
        // after warming up D3D and the managed upload path in a fresh process.
        using var warp = new WarpCheck();
        warp.held.EnsureCapacity(sample.Count);
        warp.Upload(warmup.Header, warmup.Data);
        using var process = Process.GetCurrentProcess();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        process.Refresh();
        long before = process.PrivateMemorySize64;
        foreach (var (header, data) in sample) warp.Upload(header, data, retain: true);
        process.Refresh();
        long after = process.PrivateMemorySize64;
        long decoded = sample.Sum(x => (long)x.Data.Length);
        Console.WriteLine($"Held {warp.held.Count} views, {decoded} decoded bytes, {after - before} additional private bytes.");
        GC.KeepAlive(sample);
    }

    public void Report()
    {
        Console.WriteLine($"Created {formats.Values.Sum()} textures and shader resource views, {levels} levels, {bytes} bytes.");
        foreach (var (format, count) in formats.OrderBy(f => f.Key))
            Console.WriteLine($"{format}: {count}");
    }

    // BC surfaces are arrays of 4x4 blocks. L8 is uploaded as a single
    // channel to check its stored pixels without expanding to four channels.
    static (DXGI_FORMAT Format, int Pixels, int Size) Layout(TexFile.TextureFormat format) => format switch
    {
        (TexFile.TextureFormat)0x1130 => (DXGI_FORMAT.DXGI_FORMAT_R8_UNORM, 1, 1),
        (TexFile.TextureFormat)0x1450 => (DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM, 1, 4),
        (TexFile.TextureFormat)0x3420 => (DXGI_FORMAT.DXGI_FORMAT_BC1_UNORM, 4, 8),
        (TexFile.TextureFormat)0x3430 => (DXGI_FORMAT.DXGI_FORMAT_BC2_UNORM, 4, 16),
        (TexFile.TextureFormat)0x3431 => (DXGI_FORMAT.DXGI_FORMAT_BC3_UNORM, 4, 16),
        (TexFile.TextureFormat)0x6120 => (DXGI_FORMAT.DXGI_FORMAT_BC4_UNORM, 4, 8),
        (TexFile.TextureFormat)0x6230 => (DXGI_FORMAT.DXGI_FORMAT_BC5_UNORM, 4, 16),
        (TexFile.TextureFormat)0x6432 => (DXGI_FORMAT.DXGI_FORMAT_BC7_UNORM, 4, 16),
        _ => throw new InvalidDataException($"No upload mapping for texture format {format:X}.")
    };

    public void Dispose()
    {
        if (device == null) return;
        foreach (var view in held) ((ID3D11ShaderResourceView*)view)->Release();
        held.Clear();
        device->Release();
        device = null;
    }
}
