#pragma once
#include <cstddef>
#include <cwchar>

namespace xiv {
// The mapped pixels immediately follow this header. FrameReader.cs and
// the standalone probe check the same layout without linking the renderer.
struct preview_header {
    LONG64 deadline;
    LONG sequence, width, height, allocations;
    BYTE reserved[40];

    static constexpr UINT max_width = 3840, max_height = 2160;

    static void name(wchar_t (&buffer)[80], DWORD pid) noexcept {
        swprintf_s(buffer,L"Local\\XIVHeadless-Preview-%lu",pid);
    }
};

static_assert(sizeof(preview_header) == 64 && offsetof(preview_header, deadline) == 0 &&
    offsetof(preview_header, sequence) == 8 && offsetof(preview_header, width) == 12 &&
    offsetof(preview_header, height) == 16 && offsetof(preview_header, allocations) == 20);
}
