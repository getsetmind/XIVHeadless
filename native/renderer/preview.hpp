#pragma once
#include "d3d11_device.hpp"
#include "preview-header.hpp"
namespace xiv {
// One producer. A reader advertises interest with a short renewable deadline.
// Sequence is odd while publishing. The reader never locks the render thread.
struct preview {
    static constexpr DWORD header_size = sizeof(preview_header);
    static constexpr DWORD capacity = header_size + preview_header::max_width * preview_header::max_height * 4;
    HANDLE file = nullptr;
    BYTE *data = nullptr;
    unsigned phase = 0;
    UINT published = 0;
    DWORD committed = 0;

    // The fixed-size address range preserves the viewer protocol. Only the
    // heartbeat and the largest frame published so far need backing pages.
    bool ensure(DWORD bytes) noexcept {
        if (bytes <= committed) return true;
        if (bytes > capacity || !VirtualAlloc(data,bytes,MEM_COMMIT,PAGE_READWRITE)) return false;
        committed = bytes;
        return true;
    }
    preview() {
        wchar_t name[80]{};
        preview_header::name(name,GetCurrentProcessId());
        file = CreateFileMappingW(INVALID_HANDLE_VALUE,nullptr,PAGE_READWRITE | SEC_RESERVE,0,capacity,name);
        if (!file) return;
        if (GetLastError()!=ERROR_ALREADY_EXISTS)
            data = static_cast<BYTE *>(MapViewOfFile(file,FILE_MAP_ALL_ACCESS,0,0,capacity));
        if (data && !ensure(header_size)) {
            UnmapViewOfFile(data);
            data = nullptr;
        }
    }
    ~preview() { if (data) UnmapViewOfFile(data); if (file) CloseHandle(file); }

    // The swap chain owns one staging texture. Never retain a back buffer or device
    // in the process-wide mapping, even if the game exits with the viewer open.
    static void release(ID3D11Texture2D *&copy) noexcept {
        if (copy) {
            copy->Release();
            copy = nullptr;
        }
    }

    void publish(IDXGISwapChain *chain, ID3D11Texture2D *&copy) {
        com_ptr<ID3D11Texture2D> target;
        if (FAILED(chain->GetBuffer(0,IID_PPV_ARGS(&target)))) return;
        D3D11_TEXTURE2D_DESC desc{};
        target->GetDesc(&desc);
        const bool rgba = desc.Format == DXGI_FORMAT_R8G8B8A8_UNORM || desc.Format == DXGI_FORMAT_R8G8B8A8_UNORM_SRGB;
        if ((!rgba && desc.Format != DXGI_FORMAT_B8G8R8A8_UNORM && desc.Format != DXGI_FORMAT_B8G8R8A8_UNORM_SRGB) ||
            desc.Width > preview_header::max_width || desc.Height > preview_header::max_height || desc.SampleDesc.Count != 1) return;
        if (!ensure(header_size + desc.Width * desc.Height * 4)) return;
        auto header = reinterpret_cast<preview_header *>(data);
        com_ptr<ID3D11Device> dev;
        target->GetDevice(&dev);
        desc.Usage = D3D11_USAGE_STAGING;
        desc.BindFlags = desc.MiscFlags = 0;
        desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        if (copy) {
            D3D11_TEXTURE2D_DESC cached{};
            copy->GetDesc(&cached);
            if (cached.Width != desc.Width || cached.Height != desc.Height || cached.Format != desc.Format)
                release(copy);
        }
        if (!copy) {
            if (FAILED(dev->CreateTexture2D(&desc,nullptr,&copy))) return;
            InterlockedIncrement(&header->allocations);
        }
        com_ptr<ID3D11DeviceContext> ctx;
        dev->GetImmediateContext(&ctx);
        ctx->CopyResource(copy,target.get());
        D3D11_MAPPED_SUBRESOURCE pixels{};
        if (FAILED(ctx->Map(copy,0,D3D11_MAP_READ,0,&pixels))) return;
        InterlockedIncrement(&header->sequence);
        header->width = desc.Width;
        header->height = desc.Height;
        for (UINT y=0;y<desc.Height;++y) {
            auto src = reinterpret_cast<const UINT *>(static_cast<const BYTE *>(pixels.pData)+y*pixels.RowPitch);
            auto dst = reinterpret_cast<UINT *>(data+header_size)+y*desc.Width;
            if (!rgba) memcpy(dst,src,desc.Width*4);
            else for (UINT x=0;x<desc.Width;++x) {
                const UINT p = src[x];
                dst[x] = (p & 0xff00ff00u) | ((p & 255u)<<16) | ((p>>16)&255u);
            }
        }
        InterlockedIncrement(&header->sequence);
        ++published;
        ctx->Unmap(copy,0);
    }
    // True for the entire viewing session, including the four skipped frames.
    bool advance(IDXGISwapChain *chain, frame_gate &gate, bool held, ID3D11Texture2D *&copy) {
        const auto now = GetTickCount64();
        auto header = reinterpret_cast<preview_header *>(data);
        const auto until = header ? static_cast<UINT64>(InterlockedCompareExchange64(&header->deadline,0,0)) : 0;
        if (held || until <= now || until-now > 2500) {
            release(copy);
            phase = 0;
            gate.suppress = true;
            return false;
        }
        if (!gate.suppress) publish(chain, copy);
        gate.suppress = phase != 0;
        phase = (phase+1)%5;
        return true;
    }
};
}
