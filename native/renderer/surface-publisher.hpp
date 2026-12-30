#pragma once
#include "surface.hpp"

namespace xiv::surface {
class publisher {
    HANDLE file = nullptr;
    progress *shared = nullptr;
public:
    publisher() noexcept {
        wchar_t name[80]{};
        status_name(name,GetCurrentProcessId());
        file = CreateFileMappingW(INVALID_HANDLE_VALUE,nullptr,PAGE_READWRITE,0,sizeof(progress),name);
        if (file && GetLastError() != ERROR_ALREADY_EXISTS)
            shared = static_cast<progress *>(MapViewOfFile(file,FILE_MAP_WRITE,0,0,sizeof(progress)));
    }
    publisher(const publisher &) = delete;
    publisher &operator=(const publisher &) = delete;
    ~publisher() {
        if (shared) UnmapViewOfFile(shared);
        if (file) CloseHandle(file);
    }
    void publish(const report &sample, UINT images, UINT64 forwarded, UINT64 skipped) noexcept {
        if (!shared) return;
        InterlockedIncrement(&shared->sequence);
        shared->pid = GetCurrentProcessId();
        shared->tick = GetTickCount64();
        shared->surface = sample;
        shared->metal = GetModuleHandleW(L"winemetal.dll") != nullptr;
        shared->switchable = selected() == policy::switchable;
        shared->counters_version = 1;
        shared->images = images;
        shared->forwarded = forwarded;
        shared->skipped = skipped;
        InterlockedIncrement(&shared->sequence);
    }
};
}
