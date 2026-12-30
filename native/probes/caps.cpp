// Compare publicly exposed D3D11 and DXGI capabilities on this machine.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <d3d11.h>
#include <dxgi1_4.h>
#include <wrl/client.h>
#include <cstdio>
#include <array>

using Microsoft::WRL::ComPtr;
int main() {
    int failed = 0;
    for (auto type : { D3D_DRIVER_TYPE_HARDWARE, D3D_DRIVER_TYPE_WARP, D3D_DRIVER_TYPE_NULL }) {
        ComPtr<ID3D11Device> dev;
        D3D_FEATURE_LEVEL requested[] = { D3D_FEATURE_LEVEL_11_0 };
        auto hr = D3D11CreateDevice(nullptr,type,nullptr,0x80,requested,1,D3D11_SDK_VERSION,&dev,nullptr,nullptr);
        std::printf("type=%u create=%08lx\n",type,hr);
        if (FAILED(hr)) { ++failed; continue; }
        ComPtr<IDXGIDevice1> dx;
        ComPtr<IDXGIAdapter> adapter;
        if (FAILED(dev.As(&dx)) || FAILED(dx->GetAdapter(&adapter))) { ++failed; continue; }
        DXGI_ADAPTER_DESC desc{};
        adapter->GetDesc(&desc);
        ComPtr<IDXGIOutput> output;
        std::printf("  PCI %04x:%04x, dedicated=%lluMiB shared=%lluMiB, output=%08lx latency=%08lx\n",
          desc.VendorId, desc.DeviceId,desc.DedicatedVideoMemory>>20,desc.SharedSystemMemory>>20,
          adapter->EnumOutputs(0,&output),dx->SetMaximumFrameLatency(1));
        ComPtr<IDXGIAdapter3> mem;
        if (SUCCEEDED(adapter.As(&mem))) {
            DXGI_QUERY_VIDEO_MEMORY_INFO local{},shared{};
            auto a=mem->QueryVideoMemoryInfo(0,DXGI_MEMORY_SEGMENT_GROUP_LOCAL,&local);
            auto b=mem->QueryVideoMemoryInfo(0,DXGI_MEMORY_SEGMENT_GROUP_NON_LOCAL,&shared);
            std::printf("  local=%08lx/%lluMiB nonlocal=%08lx/%lluMiB\n",a,local.Budget>>20,b,shared.Budget>>20);
        }
        for(auto fmt : { DXGI_FORMAT_R8G8B8A8_UNORM,DXGI_FORMAT_R16G16B16A16_FLOAT,DXGI_FORMAT_D24_UNORM_S8_UINT,
                         DXGI_FORMAT_BC7_UNORM,DXGI_FORMAT_R32_FLOAT }) {
            UINT flags{},quality{};
            auto a=dev->CheckFormatSupport(fmt,&flags);
            auto b=dev->CheckMultisampleQualityLevels(fmt,4,&quality);
            std::printf("  format=%u support=%08lx/%08x sample4=%08lx/%u\n",fmt,a,flags,b,quality);
        }
        D3D11_FEATURE_DATA_THREADING data{};
        hr=dev->CheckFeatureSupport(D3D11_FEATURE_THREADING,&data,sizeof(data));
        std::printf("  threading=%08lx concurrent=%d commandLists=%d\n",hr,data.DriverConcurrentCreates,data.DriverCommandLists);
        D3D11_TEXTURE2D_DESC tex{};
        tex.Width=tex.Height=64;
        tex.Format=DXGI_FORMAT_R8G8B8A8_UNORM;
        tex.MipLevels=tex.ArraySize=tex.SampleDesc.Count=1;
        tex.BindFlags=D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_RENDER_TARGET;
        tex.MiscFlags=D3D11_RESOURCE_MISC_SHARED;
        ComPtr<ID3D11Texture2D> resource;
        hr=dev->CreateTexture2D(&tex,nullptr,&resource);
        std::printf("  sharedTexture=%08lx\n",hr);
    }
    return failed;
}
