#pragma once
#include <cwchar>

namespace xiv::surface {
inline constexpr unsigned composition_version = 1, texture_version = 2;
struct report {
    unsigned schema, requests, width, height, generation, output_is_null, live_game_windows, frame;
};
static_assert(sizeof(report) == 32);

// An optional, read-only progress channel for a Wine host without the .NET
// observer. Keep it separate from the preview. No image, command or game data.
struct progress {
    LONG sequence;
    DWORD pid;
    ULONGLONG tick;
    report surface;
    DWORD metal, switchable;
    DWORD counters_version, images;
    UINT64 forwarded, skipped;
};
static_assert(sizeof(progress) == 80);

inline void status_name(wchar_t (&name)[80], DWORD pid) noexcept {
    swprintf_s(name,L"Local\\XIVHeadless-Surface-%lu",pid);
}

}
