// Standalone Direct3D 11 test. No window class or Windows UI is created here.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <dxgi1_2.h>
#include <wrl/client.h>
#include <cstdio>
using Microsoft::WRL::ComPtr;

static bool result(const char* label, HRESULT hr) {
    std::printf("%s %08lX\n", label, static_cast<unsigned long>(hr));
    return SUCCEEDED(hr);
}

int main() {
    ComPtr<ID3D11Device> dev;
    ComPtr<ID3D11DeviceContext> ctx;
    D3D_FEATURE_LEVEL level = D3D_FEATURE_LEVEL_11_0;
    if (!result("WARP", D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr, 0,
        &level, 1, D3D11_SDK_VERSION, &dev, nullptr, &ctx))) return 1;
    ComPtr<IDXGIDevice> dx;
    ComPtr<IDXGIAdapter> adapter;
    ComPtr<IDXGIFactory2> factory;
    if (!result("dxgi",dev.As(&dx)) || !result("adapter",dx->GetAdapter(&adapter)) ||
        !result("factory",adapter->GetParent(IID_PPV_ARGS(&factory)))) return 2;
    DXGI_SWAP_CHAIN_DESC1 sd{};
    sd.Width = 1280;
    sd.Height = 720;
    sd.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
    sd.SampleDesc.Count = 1;
    sd.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
    sd.BufferCount = 2;
    sd.Scaling = DXGI_SCALING_STRETCH;
    sd.SwapEffect = DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL;
    sd.AlphaMode = DXGI_ALPHA_MODE_IGNORE;
    ComPtr<IDXGISwapChain1> swap;
    if (!result("CreateSwapChainForComposition",factory->CreateSwapChainForComposition(dev.Get(),&sd,nullptr,&swap))) return 3;
    DXGI_SWAP_CHAIN_DESC desc{};
    if (!result("GetDesc",swap->GetDesc(&desc)) || desc.OutputWindow != nullptr) return 4;
    std::puts("DXGI OutputWindow is null");
    result("SetFullscreenState(FALSE)",swap->SetFullscreenState(FALSE, nullptr));
    for (int pass=0;pass<2;++pass) {
        if (pass && !result("ResizeBuffers",swap->ResizeBuffers(2,640,360,DXGI_FORMAT_UNKNOWN,0))) return 5;
        ComPtr<ID3D11Texture2D> texture;
        ComPtr<ID3D11RenderTargetView> rtv;
        if (!result("GetBuffer",swap->GetBuffer(0,IID_PPV_ARGS(&texture))) ||
            !result("CreateRTV",dev->CreateRenderTargetView(texture.Get(),nullptr,&rtv))) return 6;
        const float color[]={0.5f,0.25f,1.f,1.f};
        for (int i=0;i<120;++i) {
            ctx->ClearRenderTargetView(rtv.Get(),color);
            HRESULT hr = swap->Present(0,0);
            if (!i || FAILED(hr)) result("Present",hr);
            if (FAILED(hr)) return 7;
        }
        if (!result("Device status",dev->GetDeviceRemovedReason())) return 8;
    }
    std::puts("240 composition presents, no HWND");
    return 0;
}
