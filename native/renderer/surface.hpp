// The optional windowless renderer is confined to the local trial and its
// compatibility probe. Only switchable mode publishes preview frames.
#pragma once
#include <atomic>
#include <cwchar>
#include "surface-status.hpp"

namespace xiv::surface {
inline constexpr GUID id = {0x1cc2de82,0x11af,0x4c9d,{0x8a,0x6e,0x39,0x44,0xc5,0x02,0x0f,0xf4}};
inline constexpr GUID idle_id = {0x085ee6f0,0x4389,0x4e1c,{0xb9,0xc2,0xd0,0x0b,0xb6,0x9d,0xf5,0x58}};
inline constexpr DWORD frame_interval(UINT64 now, UINT64 until, bool viewing, bool held) noexcept {
    return !viewing && !held && until > now && until - now <= 1000 ? 100 : 16;
}
enum class policy { legacy, fixed, switchable };
inline policy selected() noexcept {
    static const policy mode = [] {
        wchar_t value[32]{};
        const DWORD len = GetEnvironmentVariableW(L"XIVHEADLESS_DISPLAY",value,32);
        if (!len) return policy::legacy;
        return len == 10 && !wcscmp(value,L"switchable") ? policy::switchable : policy::fixed;
    }();
    return mode;
}
inline unsigned version() noexcept {
    static const unsigned schema = []() -> unsigned {
        wchar_t name[MAX_PATH]{}, opt[24]{}, driver[24]{};
        if (GetEnvironmentVariableW(L"XIVHEADLESS_SURFACE",opt,24) >= 24 ||
            GetEnvironmentVariableW(L"XIVHEADLESS_DRIVER",driver,24) >= 24) return 0;
        const DWORD len = GetModuleFileNameW(nullptr,name,MAX_PATH);
        if (!len || len >= MAX_PATH) return 0;
        const auto base = wcsrchr(name,L'\\');
        if (!base || (_wcsicmp(base+1,L"XIVHeadless.RenderTest.exe") &&
                      _wcsicmp(base+1,L"ffxiv_dx11.exe"))) return 0;
        if (!wcscmp(opt,L"composition") && !wcscmp(driver,L"warp")) return composition_version;
        if (!wcscmp(opt,L"texture") && !wcscmp(driver,L"texture")) return texture_version;
        return 0;
    }();
    return schema;
}
inline bool enabled() noexcept { return version() != 0; }

// Internal rendering token, never a USER object or borrowed HWND.
// Passing this to IsWindow must always return FALSE.
inline HWND token() noexcept { return reinterpret_cast<HWND>(static_cast<UINT_PTR>(0x7fff0000u)); }
inline std::atomic<UINT> requests{0}, width{1280}, height{720}, generation{0}, frames{0};
inline std::atomic<ATOM> atom{0};
inline std::atomic<DWORD> owner{0};
inline bool matches(HWND h) noexcept { return h==token() && owner.load()!=0; }
inline bool geometry(HWND h, RECT *out) noexcept {
    if (!matches(h) || !out) return false;
    *out = {0,0,static_cast<LONG>(width.load()),static_cast<LONG>(height.load())};
    return true;
}
inline HWND acquire(int w, int h) noexcept {
    if (IsWindow(token())) return nullptr;
    if (w > 0 && w < 16384 && h > 0 && h < 16384) {
        width = static_cast<UINT>(w);
        height = static_cast<UINT>(h);
    }
    owner = GetCurrentThreadId();
    ++requests;
    return token();
}
inline bool app_class(const char *name) noexcept {
    return name && !IS_INTRESOURCE(name) && !lstrcmpA(name,"FFXIVGAME");
}
inline bool app_class(const wchar_t *name) noexcept {
    return name && !IS_INTRESOURCE(name) && !lstrcmpW(name,L"FFXIVGAME");
}
template<typename T> inline bool requested(const T *name, HINSTANCE instance, HWND parent) noexcept {
    return enabled() && !parent && instance==GetModuleHandleW(nullptr) && atom.load() &&
           (app_class(name) || (IS_INTRESOURCE(name) && reinterpret_cast<UINT_PTR>(name)==atom.load()));
}
inline BOOL CALLBACK count_game_window(HWND hwnd, LPARAM data) {
    wchar_t name[32]{};
    if (GetClassNameW(hwnd,name,32) && app_class(name)) ++*reinterpret_cast<UINT *>(data);
    return TRUE;
}
inline UINT window_count() noexcept {
    // Only the thread which owns this process's game surface is queried.
    const DWORD tid = owner.load();
    if (!tid) return UINT_MAX;
    UINT count = 0;
    EnumThreadWindows(tid,count_game_window,reinterpret_cast<LPARAM>(&count));
    return count;
}
}
