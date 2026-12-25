#pragma once
#include "d3d11_device.hpp"
namespace xiv {
// One producer. A reader advertises interest with a short renewable deadline.
// Sequence is odd while publishing. The reader never locks the render thread.
struct preview {
    static constexpr DWORD capacity = 64 + 3840 * 2160 * 4;
    HANDLE file = nullptr;
    BYTE *data = nullptr;
    unsigned phase = 0;
    preview() {
        wchar_t name[80]{};
        swprintf_s(name,L"Local\\XIVHeadless-Preview-%lu",GetCurrentProcessId());
        file = CreateFileMappingW(INVALID_HANDLE_VALUE,nullptr,PAGE_READWRITE,0,capacity,name);
        if (!file) return;
        if (GetLastError()!=ERROR_ALREADY_EXISTS)
            data = static_cast<BYTE *>(MapViewOfFile(file,FILE_MAP_ALL_ACCESS,0,0,capacity));
    }
    ~preview() { if (data) UnmapViewOfFile(data); if (file) CloseHandle(file); }

    void publish(IDXGISwapChain *chain) {
        com_ptr<ID3D11Texture2D> target, copy;
        if (FAILED(chain->GetBuffer(0,IID_PPV_ARGS(&target)))) return;
        D3D11_TEXTURE2D_DESC desc{};
        target->GetDesc(&desc);
        const bool rgba = desc.Format == DXGI_FORMAT_R8G8B8A8_UNORM || desc.Format == DXGI_FORMAT_R8G8B8A8_UNORM_SRGB;
        if ((!rgba && desc.Format != DXGI_FORMAT_B8G8R8A8_UNORM && desc.Format != DXGI_FORMAT_B8G8R8A8_UNORM_SRGB) ||
            desc.Width > 3840 || desc.Height > 2160 || desc.SampleDesc.Count != 1) return;
        com_ptr<ID3D11Device> dev;
        target->GetDevice(&dev);
        desc.Usage = D3D11_USAGE_STAGING;
        desc.BindFlags = desc.MiscFlags = 0;
        desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        if (FAILED(dev->CreateTexture2D(&desc,nullptr,&copy))) return;
        com_ptr<ID3D11DeviceContext> ctx;
        dev->GetImmediateContext(&ctx);
        ctx->CopyResource(copy.get(),target.get());
        D3D11_MAPPED_SUBRESOURCE pixels{};
        if (FAILED(ctx->Map(copy.get(),0,D3D11_MAP_READ,0,&pixels))) return;
        auto header = reinterpret_cast<LONG *>(data);
        InterlockedIncrement(header+2);
        header[3] = desc.Width;
        header[4] = desc.Height;
        for (UINT y=0;y<desc.Height;++y) {
            auto src = reinterpret_cast<const UINT *>(static_cast<const BYTE *>(pixels.pData)+y*pixels.RowPitch);
            auto dst = reinterpret_cast<UINT *>(data+64)+y*desc.Width;
            if (!rgba) memcpy(dst,src,desc.Width*4);
            else for (UINT x=0;x<desc.Width;++x) {
                const UINT p = src[x];
                dst[x] = (p & 0xff00ff00u) | ((p & 255u)<<16) | ((p>>16)&255u);
            }
        }
        InterlockedIncrement(header+2);
        ctx->Unmap(copy.get(),0);
    }
    void advance(IDXGISwapChain *chain, frame_gate &gate, bool held) {
        const auto now = GetTickCount64();
        const auto until = data ? static_cast<UINT64>(InterlockedCompareExchange64(reinterpret_cast<LONG64 *>(data),0,0)) : 0;
        if (held || until <= now || until-now > 2500) {
            phase = 0;
            gate.suppress = true;
            return;
        }
        if (!gate.suppress) publish(chain);
        gate.suppress = phase != 0;
        phase = (phase+1)%5;
    }
};
}
