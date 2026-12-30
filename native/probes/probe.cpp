// A standalone D3D11 compatibility probe. Never opens another process.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <dxgi1_2.h>
#include <d3dcompiler.h>
#include <wrl/client.h>
#include <array>
#include <cstdio>
#include <string>
#include <memory>
#include <stdexcept>
#include <cstdint>
#include "frame-gate.hpp"
#include "surface.hpp"

using Microsoft::WRL::ComPtr;
constexpr UINT sizePx = 64;
void check(HRESULT hr, const char* op) {
    if (SUCCEEDED(hr)) return;
    char buf[180];
    sprintf_s(buf,"%s failed HRESULT 0x%08lx",op,static_cast<unsigned long>(hr));
    throw std::runtime_error(buf);
}
struct Window {
    HWND handle = nullptr;
    inline static UINT created = 0;
    static LRESULT CALLBACK WindowProc(HWND h, UINT msg, WPARAM wp, LPARAM lp) {
        if (msg == WM_NCCREATE) ++created;
        return DefWindowProcA(h,msg,wp,lp);
    }
    explicit Window(bool surface) {
        if (!surface) {
            handle = CreateWindowExW(0,L"STATIC",L"Graphics probe",WS_POPUP,
                0,0,sizePx,sizePx,nullptr,nullptr,GetModuleHandleW(nullptr),nullptr);
            return;
        }
        WNDCLASSEXA cls{};
        cls.cbSize = sizeof(cls);
        cls.lpfnWndProc = WindowProc;
        cls.lpszClassName = "FFXIVGAME";
        cls.hInstance = GetModuleHandleW(nullptr);
        if (!RegisterClassExA(&cls)) throw std::runtime_error("Probe class not registered");
        handle = CreateWindowExA(0,cls.lpszClassName,"Standalone compatibility probe",WS_POPUP,
            0,0,1280,720,nullptr,nullptr,cls.hInstance,nullptr);
        const bool real = handle && IsWindow(handle);
        std::printf("  window requests: 1, WM_NCCREATE: %u, IsWindow: %d\n",created,real);
        if (!handle || real || created || handle != xiv::surface::token()) {
            if (real) DestroyWindow(handle);
            throw std::runtime_error("No windowless surface");
        }
        RECT size{};
        if (!GetClientRect(handle,&size) || size.right != 1280 || size.bottom != 720)
            throw std::runtime_error("No virtual client geometry");
    }
    ~Window() { if (handle && IsWindow(handle)) DestroyWindow(handle); }
};
ComPtr<ID3DBlob> shader(const char* profile, const char* source) {
    ComPtr<ID3DBlob> code,err;
    check(D3DCompile(source,strlen(source),nullptr,nullptr,nullptr,"main",profile,
        D3DCOMPILE_OPTIMIZATION_LEVEL1,0,&code,&err),profile);
    return code;
}
bool sync_d3d(ID3D11Device* dev, ID3D11DeviceContext* ctx) {
    ComPtr<ID3D11Query> q;
    D3D11_QUERY_DESC desc{D3D11_QUERY_EVENT,0};
    check(dev->CreateQuery(&desc,&q),"Create event");
    ctx->End(q.Get());
    ctx->Flush();
    BOOL complete = FALSE;
    const auto start = GetTickCount64();
    HRESULT hr = S_FALSE;
    while(hr==S_FALSE && GetTickCount64()-start < 1500) {
        hr = ctx->GetData(q.Get(),&complete,sizeof(complete),0);
        if(hr==S_FALSE) Sleep(1);
    }
    check(hr,"GetData");
    std::printf("  event: HRESULT %08lx, completed %d, %llu ms\n",static_cast<unsigned long>(hr),complete,GetTickCount64()-start);
    return hr==S_OK && complete;
}

#include "test-gate.inl"

int run(bool nullDriver, bool withWindow, bool flip, bool installed, bool requestedAdapter, bool combined, bool game,
        xiv::backend backend, bool surface, bool watch) {
    auto type = installed ? D3D_DRIVER_TYPE_HARDWARE : nullDriver ? D3D_DRIVER_TYPE_NULL : D3D_DRIVER_TYPE_WARP;
    std::printf("%s %s\n",nullDriver ? "NULL" : installed ? "HARDWARE" : "WARP",!withWindow ? "offscreen" : flip ? "flip" : "discard");
    ComPtr<ID3D11Device> dev;
    ComPtr<ID3D11DeviceContext> ctx;
    D3D_FEATURE_LEVEL level;
    auto win = withWindow ? std::make_unique<Window>(surface) : nullptr;
    ComPtr<IDXGISwapChain> swap;
    DXGI_SWAP_CHAIN_DESC sd{};
    sd.BufferDesc.Width = sd.BufferDesc.Height = sizePx;
    sd.BufferDesc.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
    sd.SampleDesc.Count = 1;
    sd.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT | DXGI_USAGE_SHADER_INPUT;
    sd.BufferCount = 2;
    sd.OutputWindow = win ? win->handle : nullptr;
    sd.Windowed = TRUE;
    sd.SwapEffect = flip ? DXGI_SWAP_EFFECT_FLIP_DISCARD : DXGI_SWAP_EFFECT_DISCARD;
    if (game) {
        sd.BufferDesc.Width = 1280;
        sd.BufferDesc.Height = 720;
        sd.BufferDesc.RefreshRate = {240,1};
        sd.BufferDesc.ScanlineOrdering = DXGI_MODE_SCANLINE_ORDER_PROGRESSIVE;
        sd.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
        sd.Flags = DXGI_SWAP_CHAIN_FLAG_ALLOW_MODE_SWITCH;
    }
    ComPtr<IDXGIAdapter1> explicitAdapter;
    ComPtr<IDXGIFactory1> original;
    if (requestedAdapter) {
        check(CreateDXGIFactory1(IID_PPV_ARGS(&original)),"CreateDXGIFactory1");
        check(original->EnumAdapters1(0,&explicitAdapter),"EnumAdapters1");
        type = D3D_DRIVER_TYPE_UNKNOWN;
    }
    constexpr D3D_FEATURE_LEVEL levels[]{D3D_FEATURE_LEVEL_11_1,D3D_FEATURE_LEVEL_11_0};
    if (combined) {
        check(D3D11CreateDeviceAndSwapChain(explicitAdapter.Get(),type,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            levels,2,D3D11_SDK_VERSION,&sd,&swap,&dev,&level,&ctx),"CreateDeviceAndSwapChain");
    } else {
        check(D3D11CreateDevice(explicitAdapter.Get(),type,nullptr,game ? 0x80u : UINT(D3D11_CREATE_DEVICE_BGRA_SUPPORT),
            game ? levels+1 : levels,game ? 1u : 2u,D3D11_SDK_VERSION,&dev,&level,&ctx),"CreateDevice");
    }
    std::printf("  feature level %04x\n",level);
    ComPtr<IDXGIDevice> dx;
    ComPtr<IDXGIAdapter> adapter;
    ComPtr<IDXGIFactory> factory;
    check(dev.As(&dx),"IDXGIDevice");
    check(dx->GetAdapter(&adapter),"GetAdapter");
    DXGI_ADAPTER_DESC info{};
    check(adapter->GetDesc(&info),"GetDesc");
    std::printf("  adapter %04x:%04x %ls\n",info.VendorId,info.DeviceId,info.Description);
    constexpr GUID tag = {0xc40088c1,0xf043,0x41f2,{0xbf,0x99,0xfd,0xe6,0xa3,0x00,0x40,0xcc}};
    UINT value = 0, bytes = sizeof(value);
    const bool marked = SUCCEEDED(dev->GetPrivateData(tag,&bytes,&value)) && bytes == sizeof(value);
    if (marked != (backend != xiv::backend::none) || (marked && value != static_cast<UINT>(backend)))
        throw std::runtime_error("driver tag mismatch");
    if (backend == xiv::backend::warp && (info.VendorId != 0x1414 || info.DeviceId != 0x8c))
        throw std::runtime_error("wrong WARP adapter");
    check(adapter->GetParent(IID_PPV_ARGS(&factory)),"GetParent");
    ComPtr<ID3D11Texture2D> target, staging;
    D3D11_TEXTURE2D_DESC desc{};
    desc.Width = sd.BufferDesc.Width;
    desc.Height = sd.BufferDesc.Height;
    desc.MipLevels = desc.ArraySize = desc.SampleDesc.Count = 1;
    desc.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
    desc.BindFlags = D3D11_BIND_RENDER_TARGET;
    if (withWindow) {
        if (!win->handle) throw std::runtime_error("CreateWindow failed");
        if (!combined) {
            IDXGIFactory* chainFactory = original ? original.Get() : factory.Get();
            check(chainFactory->CreateSwapChain(dev.Get(),&sd,&swap),"CreateSwapChain");
        }
        if (surface) {
            DXGI_SWAP_CHAIN_DESC read{};
            check(swap->GetDesc(&read),"Windowless GetDesc");
            const bool texture = backend == xiv::backend::texture;
            if (read.OutputWindow || !read.Windowed || read.SwapEffect !=
                (texture ? DXGI_SWAP_EFFECT_DISCARD : DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL))
                throw std::runtime_error("Swap chain unexpectedly targets a window");
            if (texture) {
                ComPtr<IDXGISwapChain1> chain;
                check(swap.As(&chain), "texture interface");
                HWND hwnd = xiv::surface::token();
                DXGI_SWAP_CHAIN_DESC1 actual{};
                check(chain->GetDesc1(&actual), "texture description");
                if (SUCCEEDED(chain->GetHwnd(&hwnd)) || hwnd || actual.BufferCount != 1 ||
                    actual.Width != sd.BufferDesc.Width || actual.Height != sd.BufferDesc.Height)
                    throw std::runtime_error("invalid texture surface");
                ComPtr<IDXGIOutput> output;
                check(chain->GetContainingOutput(&output), "display metadata");
                if (SUCCEEDED(chain->SetFullscreenState(TRUE, nullptr)))
                    throw std::runtime_error("texture chain accepted fullscreen");
            }
            std::printf("  %s OutputWindow=NULL\n",texture ? "Texture" : "Composition");
            check(swap->ResizeTarget(&sd.BufferDesc),"ResizeTarget");
        }
        if (game) check(swap->SetFullscreenState(FALSE,nullptr),"Windowed mode");
        check(swap->GetBuffer(0,IID_PPV_ARGS(&target)),"GetBuffer");
    } else {
        check(dev->CreateTexture2D(&desc,nullptr,&target),"CreateTexture");
    }
    ComPtr<ID3D11RenderTargetView> view;
    check(dev->CreateRenderTargetView(target.Get(),nullptr,&view),"CreateView");
    desc.Usage = D3D11_USAGE_STAGING;
    desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    desc.BindFlags = 0;
    check(dev->CreateTexture2D(&desc,nullptr,&staging),"CreateStaging");
    auto vs = shader("vs_5_0",
        "float4 main(uint i: SV_VertexID):SV_Position{return float4(i==1?3:-1,i==2?-3:1,0,1);}");
    auto ps = shader("ps_5_0","float4 main():SV_Target{return float4(0,0,1,1);}");
    ComPtr<ID3D11VertexShader> vertex;
    ComPtr<ID3D11PixelShader> pixel;
    check(dev->CreateVertexShader(vs->GetBufferPointer(),vs->GetBufferSize(),nullptr,&vertex),"VS");
    check(dev->CreatePixelShader(ps->GetBufferPointer(),ps->GetBufferSize(),nullptr,&pixel),"PS");
    ctx->VSSetShader(vertex.Get(),nullptr,0);
    ctx->PSSetShader(pixel.Get(),nullptr,0);
    ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    D3D11_VIEWPORT vp{0,0,float(sizePx),float(sizePx),0,1};
    ctx->RSSetViewports(1,&vp);
    auto check_resize = [&] {
        view.Reset();
        target.Reset();
        ctx->ClearState();
        if (backend == xiv::backend::texture &&
            SUCCEEDED(swap->ResizeBuffers(2,UINT_MAX,128,DXGI_FORMAT_UNKNOWN,0)))
            throw std::runtime_error("invalid resize accepted");
        check(swap->ResizeBuffers(2,128,128,DXGI_FORMAT_UNKNOWN,sd.Flags),"ResizeBuffers");
        if (!surface) return;
        check(swap->GetBuffer(0,IID_PPV_ARGS(&target)), "resized target");
        D3D11_TEXTURE2D_DESC resized{};
        target->GetDesc(&resized);
        if (resized.Width!=128 || resized.Height!=128 || resized.Format!=sd.BufferDesc.Format)
            throw std::runtime_error("back buffer size or format");
        target.Reset();
        for (UINT i=0;i<16;++i) check(swap->Present(0,0),"Resized Present");
        xiv::surface::report r{};
        UINT count = sizeof(r);
        check(dev->GetPrivateData(xiv::surface::id,&count,&r),"Surface report");
        const UINT expected = backend == xiv::backend::texture ? 2 : 1;
        const UINT minimum = xiv::surface::selected()==xiv::surface::policy::legacy ? 120 : 30;
        if (count!=sizeof(r) || r.schema!=expected || r.output_is_null!=1 || r.requests!=1 ||
            r.live_game_windows || r.generation<2 || r.width!=128 || r.height!=128 ||
            r.frame < minimum || Window::created || IsWindow(win->handle))
            throw std::runtime_error("Surface validation failed");
        std::printf("  Surface: schema=%u windows=%u frames=%u size=%ux%u generation=%u\n",
            r.schema,r.live_game_windows,r.frame,r.width,r.height,r.generation);
        std::printf("  WineMetal loaded: %d\n",GetModuleHandleW(L"winemetal.dll") != nullptr);
    };
    if (surface && xiv::surface::selected()!=xiv::surface::policy::legacy) {
        auto tick = [&] {
            ctx->OMSetRenderTargets(1,view.GetAddressOf(),nullptr);
            const float red[]{1,0,0,1};
            ctx->ClearRenderTargetView(view.Get(),red);
            ctx->Draw(3,0);
            ctx->OMSetRenderTargets(0,nullptr,nullptr);
            check(swap->Present(0,0),"preview frame");
            xiv::stats stats{};
            UINT bytes=sizeof(stats);
            check(dev->GetPrivateData(xiv::stats_id,&bytes,&stats),"read counters");
            return stats;
        };
        for (int i=0;i<10;i++) if (tick().forwarded_draws) throw std::runtime_error("initial draws");
        if (watch) {
            if (xiv::surface::selected()!=xiv::surface::policy::switchable)
                throw std::runtime_error("watch requires switchable mode");
            const auto until = GetTickCount64()+15000;
            std::printf("Waiting for session probe PID=%lu\n",GetCurrentProcessId());
            std::fflush(stdout);
            while (GetTickCount64()<until) {
                const auto before = tick();
                if (!before.forwarded_draws) continue;
                for (int i=0;i<20;i++) tick();
                const auto stopped = tick();
                for (int i=0;i<15;i++)
                    if (tick().forwarded_draws != stopped.forwarded_draws)
                        throw std::runtime_error("viewer failed to stop");
                check_resize();
                std::puts("Session probe released preview");
                return 0;
            }
            throw std::runtime_error("session probe did not request a frame");
        }
        static_assert(xiv::surface::frame_interval(100,1100,false,false) == 100);
        static_assert(xiv::surface::frame_interval(100,1101,false,false) == 16);
        static_assert(xiv::surface::frame_interval(100,100,false,false) == 16);
        static_assert(xiv::surface::frame_interval(100,700,true,false) == 16);
        static_assert(xiv::surface::frame_interval(100,700,false,true) == 16);
        UINT64 idle = 0;
        UINT idle_bytes = sizeof(idle);
        check(dev->GetPrivateData(xiv::surface::idle_id,&idle_bytes,&idle),"idle support");
        if (idle_bytes != sizeof(idle) || idle) throw std::runtime_error("unexpected initial pacing");
        auto set_idle = [&](UINT64 until) {
            check(dev->SetPrivateData(xiv::surface::idle_id,sizeof(until),&until),"pace request");
        };
        auto measure = [&] {
            const auto start = GetTickCount64();
            for (int i=0;i<5;i++) tick();
            return GetTickCount64()-start;
        };
        const auto before = measure();
        set_idle(GetTickCount64()+1000);
        const auto paced = measure();
        set_idle(0);
        const auto after = measure();
        std::printf("Five frames: normal %llu ms, idle %llu ms, released %llu ms\n",before,paced,after);
        if (paced < 450 || paced <= before || paced <= after) throw std::runtime_error("idle pacing");
        wchar_t name[80]{};
        swprintf_s(name,L"Local\\XIVHeadless-Preview-%lu",GetCurrentProcessId());
        HANDLE map = OpenFileMappingW(FILE_MAP_ALL_ACCESS,FALSE,name);
        if (xiv::surface::selected()==xiv::surface::policy::fixed) {
            if (map) throw std::runtime_error("unexpected preview");
            check_resize();
            std::puts("Fixed: 0/10 draws, no preview");
            return 0;
        }
        if (!map) throw std::runtime_error("preview map missing");
        auto data=static_cast<LONG *>(MapViewOfFile(map,FILE_MAP_ALL_ACCESS,0,0,0));
        if (!data) throw std::runtime_error("map view");
        SYSTEM_INFO sys{};
        GetSystemInfo(&sys);
        auto check_commit = [&](SIZE_T bytes) {
            MEMORY_BASIC_INFORMATION info{};
            const SIZE_T page = sys.dwPageSize;
            const SIZE_T expected = ((bytes + page - 1) / page) * page;
            if (!VirtualQuery(data,&info,sizeof(info)) || info.State != MEM_COMMIT || info.RegionSize != expected)
                throw std::runtime_error("unexpected preview commit");
            std::printf("Preview committed: %zu bytes\n",info.RegionSize);
        };
        check_commit(64);
        for (int round=0;round<2;round++) {
            auto expected=tick().forwarded_draws;
            set_idle(GetTickCount64()+1000);
            InterlockedExchange64(reinterpret_cast<LONG64 *>(data),GetTickCount64()+2000);
            tick();
            const auto viewing = GetTickCount64();
            for (int i=0;i<20;i++) {
                if (i%5==0) expected++;
                if (tick().forwarded_draws!=expected) throw std::runtime_error("wrong cadence");
            }
            const auto elapsed = GetTickCount64()-viewing;
            std::printf("20 preview frames with idle request: %llu ms\n",elapsed);
            if (elapsed >= 1000) throw std::runtime_error("viewer did not override pacing");
            set_idle(0);
            check_commit(64 + 4 * desc.Width * desc.Height);
            if (data[5]!=round+1) throw std::runtime_error("expected one staging allocation per preview");
            if (data[2]!=8*(round+1) || UINT(data[3])!=desc.Width || UINT(data[4])!=desc.Height ||
                (data[16+8*desc.Width+8]&0xffffff)!=255)
                throw std::runtime_error("preview pixel or sequence");
            InterlockedExchange64(reinterpret_cast<LONG64 *>(data),round ? GetTickCount64()-1 : 0);
            auto last=tick().forwarded_draws;
            for(int i=0;i<10;i++) if(tick().forwarded_draws!=last) throw std::runtime_error("preview still active");
        }
        UnmapViewOfFile(data);
        CloseHandle(map);
        check_resize();
        std::puts("Switchable: 4/20 draws twice, blue pixel, staging reuse, close + expiration passed");
        return 0;
    }
    std::array<UINT32,3> samples{};
    for(int i=0;i<3;++i) {
        ctx->OMSetRenderTargets(1,view.GetAddressOf(),nullptr);
        const float color[]{i==0?1.f:0.f,i==1?1.f:0.f,0,1};
        ctx->ClearRenderTargetView(view.Get(),color);
        if (i==2) ctx->Draw(3,0);
        ctx->OMSetRenderTargets(0,nullptr,nullptr);
        ctx->CopyResource(staging.Get(),target.Get());
        D3D11_MAPPED_SUBRESOURCE mapped{};
        check(ctx->Map(staging.Get(),0,D3D11_MAP_READ,0,&mapped),"Map");
        if (!mapped.pData || mapped.RowPitch < sizePx*4) throw std::runtime_error("invalid Map");
        memcpy(&samples[i],static_cast<BYTE*>(mapped.pData)+8*mapped.RowPitch+8*4,4);
        ctx->Unmap(staging.Get(),0);
        if (swap) {
            HRESULT hr=swap->Present(0,0);
            check(hr,"Present");
            if (!i) std::printf("  Present returned 0x%08lx\n",static_cast<unsigned long>(hr));
        }
    }
    if (game) {
        ComPtr<IDXGIOutput> output;
        HRESULT display = swap->GetContainingOutput(&output);
        std::printf("  Output: %08lx\n", static_cast<unsigned long>(display));
        check(display,"GetContainingOutput");
        if (backend == xiv::backend::hardware || backend == xiv::backend::warp || backend == xiv::backend::texture)
            check_gate(dev.Get(),ctx.Get(),swap.Get(),staging.Get());
        for (auto kind : {D3D11_QUERY_TIMESTAMP_DISJOINT,D3D11_QUERY_TIMESTAMP,D3D11_QUERY_OCCLUSION}) {
            D3D11_QUERY_DESC qd{kind,0};
            ComPtr<ID3D11Query> q;
            check(dev->CreateQuery(&qd,&q),"timing query");
            if(kind!=D3D11_QUERY_TIMESTAMP)ctx->Begin(q.Get());
            ctx->End(q.Get());
            ctx->Flush();
            const auto start = GetTickCount64();
            HRESULT hr = S_FALSE;
            D3D11_QUERY_DATA_TIMESTAMP_DISJOINT data{};
            while(hr==S_FALSE && GetTickCount64()-start<1000) {
                hr=ctx->GetData(q.Get(),&data,q->GetDataSize(),0);
                if(hr==S_FALSE)Sleep(1);
            }
            std::printf("  Query %d: %08lx, nonzero result: %d\n",kind,static_cast<unsigned long>(hr),data.Frequency!=0);
            if (hr != S_OK || (kind != D3D11_QUERY_OCCLUSION && !data.Frequency))
                throw std::runtime_error("bad query result");
        }
        check(dev->GetDeviceRemovedReason(),"GetDeviceRemovedReason");
        for(int i=0;i<120;++i)check(swap->Present(0,0),"Present loop");
    }
    bool ready = sync_d3d(dev.Get(),ctx.Get());
    auto matches = samples == std::array<UINT32,3>{0xff0000ff,0xff00ff00,0xffff0000};
    std::printf("  RGB sequence: %s\n",matches?"yes":"no");
    if (swap) {
        check_resize();
        swap.Reset();
    }
    if (!ready && (installed || !nullDriver)) return 3;
    return matches == nullDriver || (nullDriver && (info.VendorId != 0 || info.DeviceId != 0)) ? 1 : 0;
}
int main(int argc,char** argv) {
    if(argc!=3) { std::puts("probe.exe null|warp|installed|default|switch|software|texture offscreen|discard|flip|adapter|combined|game|surface"); return 64; }
    std::string driver(argv[1]),mode(argv[2]);
    const auto backend = driver=="installed" ? xiv::backend::null_device :
        driver=="switch" ? xiv::backend::hardware : driver=="software" ? xiv::backend::warp :
        driver=="texture" ? xiv::backend::texture : xiv::backend::none;
    bool installed = backend != xiv::backend::none || driver=="default";
    const bool watch = mode=="watch" && driver=="texture";
    const bool surface = watch || (mode=="surface" && (driver=="software" || driver=="texture"));
    bool explicitAdapter = mode=="adapter" || mode=="combined" || mode=="game" || surface;
    if ((!installed && driver!="null" && driver!="warp") ||
        (!(installed && explicitAdapter) && mode!="offscreen" && mode!="discard" && mode!="flip")) return 64;
    try { return run(driver=="null" || driver=="installed",mode!="offscreen",mode=="flip",installed,explicitAdapter,mode=="combined",mode=="game" || surface,backend,surface,watch); }
    catch(const std::exception& e) { std::puts(e.what()); return 2; }
}
