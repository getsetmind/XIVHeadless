#pragma once
#include <d3d11.h>
#include <dxgi1_2.h>
#include <wrl/client.h>
#include <atomic>
#include <new>

namespace xiv {
// DXMT has no CreateSwapChainForComposition. Keep one D3D11 render target
// with discard semantics. No native swap chain, output surface or window is
// created. ReShade's outer swap chain still drives pacing, stats and preview.
class texture_chain final : public IDXGISwapChain1 {
    template<class T> using ptr = Microsoft::WRL::ComPtr<T>;
    std::atomic<ULONG> refs{1};
    ptr<IDXGIFactory> factory;
    ptr<ID3D11Device> device;
    ptr<ID3D11DeviceContext> context;
    ptr<ID3D11Texture2D> target;
    // Device-child private data survives a resize and is local to this chain.
    ptr<ID3D11Buffer> metadata;
    DXGI_SWAP_CHAIN_DESC1 desc{};
    DXGI_RGBA background{};
    UINT presents = 0;

    texture_chain(IDXGIFactory *parent, const DXGI_SWAP_CHAIN_DESC1 &requested)
        : factory(parent), desc(requested) {
        desc.BufferCount = 1;
        desc.SwapEffect = DXGI_SWAP_EFFECT_DISCARD;
        desc.Flags = 0;
    }

    HRESULT initialize(IUnknown *source) {
        HRESULT hr = source->QueryInterface(IID_PPV_ARGS(device.GetAddressOf()));
        if (FAILED(hr)) return hr;
        device->GetImmediateContext(context.GetAddressOf());
        if (!context) return E_FAIL;
        D3D11_BUFFER_DESC store{};
        store.ByteWidth = 16;
        store.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
        hr = device->CreateBuffer(&store, nullptr, metadata.GetAddressOf());
        if (FAILED(hr)) return hr;
        return ResizeBuffers(1, desc.Width, desc.Height, desc.Format, 0);
    }

public:
    static HRESULT create(IDXGIFactory *parent, IUnknown *source,
            const DXGI_SWAP_CHAIN_DESC1 &requested, IDXGISwapChain1 **result) {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (!parent || !source || !requested.Width || !requested.Height ||
            requested.SampleDesc.Count != 1 || requested.SampleDesc.Quality || requested.Stereo ||
            !(requested.BufferUsage & DXGI_USAGE_RENDER_TARGET_OUTPUT)) return DXGI_ERROR_UNSUPPORTED;
        auto chain = new(std::nothrow) texture_chain(parent, requested);
        if (!chain) return E_OUTOFMEMORY;
        const HRESULT hr = chain->initialize(source);
        if (FAILED(hr)) chain->Release();
        else *result = chain;
        return hr;
    }

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void **out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        if (iid != __uuidof(IUnknown) && iid != __uuidof(IDXGIObject) &&
            iid != __uuidof(IDXGIDeviceSubObject) && iid != __uuidof(IDXGISwapChain) &&
            iid != __uuidof(IDXGISwapChain1)) return E_NOINTERFACE;
        *out = static_cast<IDXGISwapChain1 *>(this);
        AddRef();
        return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return ++refs; }
    ULONG STDMETHODCALLTYPE Release() override {
        const ULONG left = --refs;
        if (!left) delete this;
        return left;
    }
    HRESULT STDMETHODCALLTYPE SetPrivateData(REFGUID key, UINT bytes, const void *data) override {
        return metadata->SetPrivateData(key, bytes, data);
    }
    HRESULT STDMETHODCALLTYPE SetPrivateDataInterface(REFGUID key, const IUnknown *value) override {
        return metadata->SetPrivateDataInterface(key, value);
    }
    HRESULT STDMETHODCALLTYPE GetPrivateData(REFGUID key, UINT *bytes, void *data) override {
        return metadata->GetPrivateData(key, bytes, data);
    }
    HRESULT STDMETHODCALLTYPE GetParent(REFIID iid, void **out) override { return factory->QueryInterface(iid, out); }
    HRESULT STDMETHODCALLTYPE GetDevice(REFIID iid, void **out) override { return device->QueryInterface(iid, out); }

    HRESULT STDMETHODCALLTYPE Present(UINT interval, UINT flags) override {
        if (interval > 4) return DXGI_ERROR_INVALID_CALL;
        if (!(flags & DXGI_PRESENT_TEST)) {
            // A native Present would normally submit queued work to the driver.
            context->Flush();
            ++presents;
        }
        return device->GetDeviceRemovedReason();
    }
    HRESULT STDMETHODCALLTYPE Present1(UINT interval, UINT flags, const DXGI_PRESENT_PARAMETERS *) override {
        return Present(interval, flags);
    }
    HRESULT STDMETHODCALLTYPE GetBuffer(UINT index, REFIID iid, void **out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        if (index != 0 || !target) return DXGI_ERROR_INVALID_CALL;
        return target->QueryInterface(iid, out);
    }
    HRESULT STDMETHODCALLTYPE ResizeBuffers(UINT, UINT width, UINT height, DXGI_FORMAT format, UINT) override {
        D3D11_TEXTURE2D_DESC tex{};
        tex.Width = width ? width : desc.Width;
        tex.Height = height ? height : desc.Height;
        tex.MipLevels = tex.ArraySize = tex.SampleDesc.Count = 1;
        tex.Format = format == DXGI_FORMAT_UNKNOWN ? desc.Format : format;
        tex.BindFlags = D3D11_BIND_RENDER_TARGET;
        if (desc.BufferUsage & DXGI_USAGE_SHADER_INPUT) tex.BindFlags |= D3D11_BIND_SHADER_RESOURCE;
        if (desc.BufferUsage & DXGI_USAGE_UNORDERED_ACCESS) tex.BindFlags |= D3D11_BIND_UNORDERED_ACCESS;
        if (!tex.Width || !tex.Height || tex.Width > D3D11_REQ_TEXTURE2D_U_OR_V_DIMENSION ||
            tex.Height > D3D11_REQ_TEXTURE2D_U_OR_V_DIMENSION) return DXGI_ERROR_INVALID_CALL;
        ptr<ID3D11Texture2D> replacement;
        const HRESULT hr = device->CreateTexture2D(&tex, nullptr, replacement.GetAddressOf());
        if (FAILED(hr)) return hr;
        target.Swap(replacement);
        desc.Width = tex.Width;
        desc.Height = tex.Height;
        desc.Format = tex.Format;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetDesc(DXGI_SWAP_CHAIN_DESC *out) override {
        if (!out) return E_POINTER;
        *out = {};
        out->BufferDesc.Width = desc.Width;
        out->BufferDesc.Height = desc.Height;
        out->BufferDesc.Format = desc.Format;
        out->BufferDesc.RefreshRate.Denominator = 1;
        out->SampleDesc = desc.SampleDesc;
        out->BufferUsage = desc.BufferUsage;
        out->BufferCount = desc.BufferCount;
        out->Windowed = TRUE;
        out->SwapEffect = desc.SwapEffect;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetDesc1(DXGI_SWAP_CHAIN_DESC1 *out) override {
        if (!out) return E_POINTER;
        *out = desc;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetHwnd(HWND *out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        return DXGI_ERROR_INVALID_CALL;
    }
    HRESULT STDMETHODCALLTYPE GetCoreWindow(REFIID, void **out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        return DXGI_ERROR_INVALID_CALL;
    }
    HRESULT STDMETHODCALLTYPE GetContainingOutput(IDXGIOutput **out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        // Query display information for clients that need mode enumeration.
        // This never associates an output with the render target.
        ptr<IDXGIDevice> dxgi;
        ptr<IDXGIAdapter> adapter;
        HRESULT hr = device.As(&dxgi);
        if (SUCCEEDED(hr)) hr = dxgi->GetAdapter(adapter.GetAddressOf());
        return FAILED(hr) ? hr : adapter->EnumOutputs(0, out);
    }
    HRESULT STDMETHODCALLTYPE SetFullscreenState(BOOL full, IDXGIOutput *) override {
        return full ? DXGI_ERROR_NOT_CURRENTLY_AVAILABLE : S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetFullscreenState(BOOL *full, IDXGIOutput **out) override {
        if (full) *full = FALSE;
        if (out) *out = nullptr;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetFullscreenDesc(DXGI_SWAP_CHAIN_FULLSCREEN_DESC *out) override {
        if (!out) return E_POINTER;
        *out = {};
        out->Windowed = TRUE;
        out->RefreshRate.Denominator = 1;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE ResizeTarget(const DXGI_MODE_DESC *mode) override { return mode ? S_OK : E_INVALIDARG; }
    HRESULT STDMETHODCALLTYPE GetFrameStatistics(DXGI_FRAME_STATISTICS *) override { return DXGI_ERROR_FRAME_STATISTICS_DISJOINT; }
    HRESULT STDMETHODCALLTYPE GetLastPresentCount(UINT *out) override {
        if (!out) return E_POINTER;
        *out = presents;
        return S_OK;
    }
    BOOL STDMETHODCALLTYPE IsTemporaryMonoSupported() override { return FALSE; }
    HRESULT STDMETHODCALLTYPE GetRestrictToOutput(IDXGIOutput **out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE SetBackgroundColor(const DXGI_RGBA *value) override {
        if (!value) return E_POINTER;
        background = *value;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetBackgroundColor(DXGI_RGBA *out) override {
        if (!out) return E_POINTER;
        *out = background;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE SetRotation(DXGI_MODE_ROTATION value) override {
        return value == DXGI_MODE_ROTATION_IDENTITY ? S_OK : DXGI_ERROR_UNSUPPORTED;
    }
    HRESULT STDMETHODCALLTYPE GetRotation(DXGI_MODE_ROTATION *out) override {
        if (!out) return E_POINTER;
        *out = DXGI_MODE_ROTATION_IDENTITY;
        return S_OK;
    }
};
}
