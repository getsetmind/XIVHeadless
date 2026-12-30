// Small observer for the same Wine prefix. Only the explicit world check
// queries the plugin. The optional viewer never forwards input.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <tlhelp32.h>
#include <cstdio>
#include <cwchar>
#include <cerrno>
#include <string_view>
#include <vector>
#include <algorithm>
#include "surface-status.hpp"
#include "preview-header.hpp"
#include "world-status.hpp"
#include "measure.hpp"

using xiv::surface::progress;
struct view {
    void *data = nullptr;
    view() = default;
    view(const view &) = delete;
    view &operator=(const view &) = delete;
    ~view() { if (data) UnmapViewOfFile(data); }
    bool open(const wchar_t *name, DWORD access, SIZE_T bytes) {
        HANDLE file = OpenFileMappingW(access,FALSE,name);
        if (!file) return false;
        data = MapViewOfFile(file,access,0,0,bytes);
        CloseHandle(file);
        return data != nullptr;
    }
};

static bool read_status(DWORD pid, progress &value) {
    view mapping;
    wchar_t name[80]{};
    xiv::surface::status_name(name,pid);
    if (!mapping.open(name,FILE_MAP_READ,sizeof(progress))) return false;
    auto source = static_cast<const progress *>(mapping.data);
    const volatile LONG *sequence = &source->sequence;
    const LONG before = *sequence;
    if (!before || (before & 1)) return false;
    MemoryBarrier();
    value = *source;
    MemoryBarrier();
    const auto &r = value.surface;
    return *sequence == before && value.pid == pid && GetTickCount64() - value.tick < 5000 &&
        r.schema == xiv::surface::texture_version && r.frame && r.generation && r.requests == 1 &&
        r.width && r.height && r.output_is_null == 1 && !r.live_game_windows;
}

static DWORD select_session(DWORD requested, bool test) {
    const HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS,0);
    if (snapshot == INVALID_HANDLE_VALUE) return 0;
    PROCESSENTRY32W entry{};
    entry.dwSize = sizeof(entry);
    DWORD pid = 0;
    unsigned found = 0;
    if (Process32FirstW(snapshot,&entry)) do {
        if (requested && entry.th32ProcessID != requested) continue;
        if (_wcsicmp(entry.szExeFile,test ? L"XIVHeadless.RenderTest.exe" : L"ffxiv_dx11.exe")) continue;
        progress value{};
        if (!read_status(entry.th32ProcessID,value)) continue;
        pid = entry.th32ProcessID;
        ++found;
        std::printf("%s PID %lu, %ux%u, frame %u, WineMetal=%lu, %s\n",test ? "Probe" : "FFXIV",
            pid,value.surface.width,value.surface.height,value.surface.frame,value.metal,
            value.switchable ? "switchable" : "fixed");
    } while (Process32NextW(snapshot,&entry));
    CloseHandle(snapshot);
    if (!found) std::fputs("No live windowless session of the requested kind. Check the prefix and try after initialization.\n",stderr);
    if (found > 1) std::fputs("Specify one of the Wine PIDs above.\n",stderr);
    return found == 1 ? pid : 0;
}

static bool verify(DWORD pid, bool test, bool world) {
    progress start{};
    if (!read_status(pid,start)) return false;
    if (!test && !start.metal) {
        std::fputs("WineMetal is not loaded. Cannot verify DXMT.\n",stderr);
        return false;
    }
    xiv::world::check state;
    const auto until = GetTickCount64()+6500;
    if (world && !state.observe(pid)) return false;
    auto next_sample = GetTickCount64()+400;
    while (GetTickCount64()<until) {
        Sleep(120);
        progress next{};
        if (!read_status(pid,next)) continue;
        const auto &now = next.surface;
        if (start.metal != next.metal || start.switchable != next.switchable ||
            now.generation != start.surface.generation || now.width != start.surface.width ||
            now.height != start.surface.height || now.frame < start.surface.frame) return false;
        const bool advancing = next.tick > start.tick && now.frame - start.surface.frame >= 15;
        if (world) {
            if (GetTickCount64() < next_sample || (state.samples == 2 && !advancing)) continue;
            if (!state.observe(pid)) return false;
            next_sample = GetTickCount64()+400;
            if (state.samples < 3) continue;
            progress end{};
            if (!read_status(pid,end) || end.surface.generation != now.generation ||
                end.surface.frame < now.frame || end.metal != start.metal ||
                end.switchable != start.switchable || GetTickCount64() >= until) return false;
            std::printf("%s world verified: PID=%lu territory=%lu samples=%u framework=+%lld surface=+%u FFXIVGAME=0\n",
                test ? "Fixture" : "DXMT",pid,state.territory,state.samples,state.last-state.first,
                end.surface.frame-start.surface.frame);
            return true;
        }
        if (advancing) {
            std::printf("%s verified: PID=%lu OutputWindow=NULL FFXIVGAME=0 frames=+%u\n",
                test ? "Probe" : "DXMT game",pid,now.frame-start.surface.frame);
            return true;
        }
    }
    std::fputs("No advancing surface report.\n",stderr);
    return false;
}

struct preview {
    DWORD pid = 0;
    ULONGLONG check_after = 0;
    unsigned missed = 0;
    view pixels;
    HANDLE single = nullptr;
    volatile xiv::preview_header *header = nullptr;
    LONG seen = 0;
    int width = 0, height = 0;
    std::vector<DWORD> image;
    ~preview() {
        stop();
        if (single) CloseHandle(single);
    }
    bool open(DWORD id) {
        pid = id;
        progress status{};
        if (!read_status(pid,status) || !status.switchable) return false;
        wchar_t name[80]{};
        swprintf_s(name,L"Local\\XIVHeadless-Viewer-%lu",pid);
        single = CreateMutexW(nullptr,FALSE,name);
        if (!single || GetLastError() == ERROR_ALREADY_EXISTS) return false;
        xiv::preview_header::name(name,pid);
        if (!pixels.open(name,FILE_MAP_READ | FILE_MAP_WRITE,0)) return false;
        header = static_cast<volatile xiv::preview_header *>(pixels.data);
        seen = header->sequence;
        return true;
    }
    bool connected() {
        // A publication may overlap one read of the sequence counter. Don't
        // close the viewer on that transient miss or open a mapping per frame.
        const auto now = GetTickCount64();
        if (now < check_after) return true;
        check_after = now + 500;
        progress status{};
        if (read_status(pid,status) && status.switchable) missed = 0;
        else ++missed;
        return missed < 3;
    }
    void stop() {
        if (!header) return;
        InterlockedExchange64(&header->deadline,0);
        seen = header->sequence;
    }
    bool advance() {
        InterlockedExchange64(&header->deadline,GetTickCount64()+2000);
        const LONG seq = header->sequence;
        if (!seq || seq == seen || (seq & 1)) return false;
        MemoryBarrier();
        const LONG w = header->width, h = header->height;
        if (w < 1 || static_cast<UINT>(w) > xiv::preview_header::max_width ||
            h < 1 || static_cast<UINT>(h) > xiv::preview_header::max_height) return false;
        MemoryBarrier();
        if (header->sequence != seq) return false;
        const size_t count = static_cast<size_t>(w) * h;
        MEMORY_BASIC_INFORMATION region{};
        if (!VirtualQuery(pixels.data,&region,sizeof(region)) || region.State != MEM_COMMIT ||
            region.RegionSize < sizeof(*header) + count*sizeof(DWORD)) return false;
        if (image.size() != count) image.resize(count);
        memcpy(image.data(),static_cast<BYTE *>(pixels.data)+sizeof(*header),count*sizeof(DWORD));
        MemoryBarrier();
        if (header->sequence != seq) { width = height = 0; return false; }
        width = w;
        height = h;
        seen = seq;
        return true;
    }
    void paint(HWND window) const {
        PAINTSTRUCT ps{};
        HDC dc = BeginPaint(window,&ps);
        RECT rect{};
        GetClientRect(window,&rect);
        FillRect(dc,&rect,static_cast<HBRUSH>(GetStockObject(BLACK_BRUSH)));
        if (width && height) {
            BITMAPINFO info{};
            info.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
            info.bmiHeader.biWidth = width;
            info.bmiHeader.biHeight = -height;
            info.bmiHeader.biPlanes = 1;
            info.bmiHeader.biBitCount = 32;
            const int w = (std::min)(rect.right,rect.bottom*width/height);
            const int h = (std::min)(rect.bottom,rect.right*height/width);
            StretchDIBits(dc,(rect.right-w)/2,(rect.bottom-h)/2,w,h,0,0,width,height,
                image.data(),&info,DIB_RGB_COLORS,SRCCOPY);
        }
        EndPaint(window,&ps);
    }
};

static LRESULT CALLBACK viewer_proc(HWND window, UINT msg, WPARAM w, LPARAM l) {
    if (msg == WM_NCCREATE) SetWindowLongPtrW(window,GWLP_USERDATA,
        reinterpret_cast<LONG_PTR>(reinterpret_cast<CREATESTRUCTW *>(l)->lpCreateParams));
    auto viewer = reinterpret_cast<preview *>(GetWindowLongPtrW(window,GWLP_USERDATA));
    if (viewer) switch(msg) {
        case WM_TIMER: {
            if (!viewer->connected()) { DestroyWindow(window); return 0; }
            if (!IsIconic(window) && viewer->advance()) InvalidateRect(window,nullptr,FALSE);
            return 0;
        }
        case WM_SIZE:
            if (w == SIZE_MINIMIZED) viewer->stop();
            InvalidateRect(window,nullptr,FALSE);
            return 0;
        case WM_PAINT: viewer->paint(window); return 0;
        case WM_DESTROY: viewer->stop(); PostQuitMessage(0); return 0;
    }
    return DefWindowProcW(window,msg,w,l);
}

static int view_session(DWORD pid, bool test) {
    preview viewer;
    if (!viewer.open(pid)) {
        std::fputs("Preview unavailable. Start a switchable session and use one viewer per game.\n",stderr);
        return 1;
    }
    if (test) {
        const auto until = GetTickCount64()+4500;
        while (GetTickCount64()<until) {
            if (!viewer.connected()) return 1;
            if (viewer.advance()) {
                if (viewer.width != 1280 || viewer.height != 720 ||
                    (viewer.image[8*viewer.width+8] & 0xffffff) != 255) {
                    std::fputs("Unexpected probe image or color.\n",stderr);
                    return 1;
                }
                std::printf("Probe preview: %dx%d\n",viewer.width,viewer.height);
                return 0;
            }
            Sleep(40);
        }
        return 1;
    }
    WNDCLASSW cls{};
    cls.hInstance = GetModuleHandleW(nullptr);
    cls.lpszClassName = L"XIVHeadlessPreview";
    cls.lpfnWndProc = viewer_proc;
    cls.hCursor = LoadCursorW(nullptr,MAKEINTRESOURCEW(32512));
    if (!RegisterClassW(&cls)) return 1;
    HWND window = CreateWindowExW(0,cls.lpszClassName,L"XIVHeadless | Preview 1/5",
        WS_OVERLAPPEDWINDOW,CW_USEDEFAULT,CW_USEDEFAULT,960,540,nullptr,nullptr,cls.hInstance,&viewer);
    if (!window || !SetTimer(window,1,40,nullptr)) return 1;
    ShowWindow(window,SW_SHOW);
    MSG msg{};
    while (GetMessageW(&msg,nullptr,0,0)>0) { TranslateMessage(&msg); DispatchMessageW(&msg); }
    return 0;
}

int wmain(int argc, wchar_t **argv) {
    const std::wstring_view op = argc >= 2 ? argv[1] : L"";
    const bool test = op == L"probe" || op == L"probe-world" || op == L"probe-measure";
    const bool world = op == L"world" || op == L"probe-world";
    const bool measure = op == L"measure" || op == L"probe-measure";
    const bool show = op == L"preview" || op == L"probe";
    if (argc > 3 || (!show && !world && !measure && op != L"verify")) {
        std::fputs("Usage: XIVHeadless.Session.exe verify|world|measure|preview [Wine PID]\n",stderr);
        return 64;
    }
    wchar_t *end = nullptr;
    errno = 0;
    const DWORD requested = argc == 3 ? wcstoul(argv[2],&end,10) : 0;
    if (argc == 3 && (errno || !requested || *end || argv[2][0] < L'1' || argv[2][0] > L'9')) return 64;
    const DWORD pid = select_session(requested,test);
    if (!pid || !verify(pid,test,world)) return 1;
    if (measure) return xiv::measure::run(pid,read_status) ? 0 : 1;
    if (show) return view_session(pid,test);
    return 0;
}
