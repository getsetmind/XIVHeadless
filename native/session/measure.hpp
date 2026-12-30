#pragma once
#include <algorithm>
#include <cstdio>
#include <psapi.h>
#include "surface-status.hpp"

namespace xiv::measure {
using xiv::surface::progress;
// All operating system samples are taken by the explicit CLI request.
struct resources {
    HANDLE process;
    ULONGLONG first_cpu = 0, start = 0;
    double total_mib = 0, high_mib = 0;
    unsigned samples = 0;
    explicit resources(DWORD pid) : process(OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION,FALSE,pid)) {}
    resources(const resources &) = delete;
    resources &operator=(const resources &) = delete;
    ~resources() { if (process) CloseHandle(process); }

    static ULONGLONG ticks(FILETIME t) {
        return (static_cast<ULONGLONG>(t.dwHighDateTime) << 32) | t.dwLowDateTime;
    }
    ULONGLONG cpu() const {
        FILETIME created{}, exited{}, kernel{}, user{};
        if (!process || !GetProcessTimes(process,&created,&exited,&kernel,&user)) return 0;
        return ticks(kernel) + ticks(user);
    }
    void sample() {
        if (!start) {
            start = GetTickCount64();
            first_cpu = cpu();
        }
        PROCESS_MEMORY_COUNTERS memory{};
        memory.cb = sizeof(memory);
        if (process && GetProcessMemoryInfo(process,&memory,sizeof(memory)) && memory.WorkingSetSize) {
            const double mib = static_cast<double>(memory.WorkingSetSize) / 1048576.0;
            total_mib += mib;
            high_mib = (std::max)(high_mib,mib);
            ++samples;
        }
    }
    void print() const {
        const auto last = cpu(), elapsed = GetTickCount64() - start;
        if (first_cpu && last > first_cpu && elapsed)
            std::printf("CPU %.2f%% (one logical core = 100%%)\n",
                static_cast<double>(last-first_cpu) / (100.0*static_cast<double>(elapsed)));
        else std::puts("CPU unavailable");
        if (samples)
            std::printf("Working set mean %.2f MiB, sampled max %.2f MiB (%u samples)\n",
                total_mib/samples, high_mib, samples);
        else std::puts("Working set unavailable");
    }
};

inline bool continuous(const progress &a, const progress &b) {
    return a.counters_version == 1 && b.counters_version == 1 &&
        a.pid == b.pid && a.metal == b.metal && a.switchable == b.switchable &&
        a.surface.generation == b.surface.generation &&
        a.surface.width == b.surface.width && a.surface.height == b.surface.height &&
        b.surface.frame >= a.surface.frame && b.tick >= a.tick &&
        b.forwarded >= a.forwarded && b.skipped >= a.skipped && b.images >= a.images;
}

inline bool run(DWORD pid, bool (*read_status)(DWORD,progress &)) {
    progress previous{}, first{};
    if (!read_status(pid,previous) || previous.counters_version != 1) {
        std::fputs("Update the renderer to measure draw counters.\n",stderr);
        return false;
    }
    resources os(pid);
    std::puts("Measuring for 30 seconds. Keep the same area, size and preview state.");
    std::fflush(stdout);
    const auto deadline = GetTickCount64()+42000;
    ULONGLONG next_os_sample = 0;
    while (GetTickCount64() < deadline) {
        Sleep(200);
        progress current{};
        if (!read_status(pid,current)) {
            if (GetTickCount64()-previous.tick >= 5000) break;
            continue;
        }
        if (!continuous(previous,current)) {
            std::fputs("Surface or counters changed. Measurement discarded.\n",stderr);
            return false;
        }
        if (current.tick != previous.tick) {
            if (!first.tick) first = current;
            previous = current;
        }
        if (!first.tick) continue;
        const auto now = GetTickCount64();
        if (now >= next_os_sample) {
            os.sample();
            next_os_sample = now+1000;
        }
        const auto elapsed = current.tick-first.tick;
        if (elapsed < 30000) continue;
        const double seconds = static_cast<double>(elapsed)/1000.0;
        const UINT frames = current.surface.frame-first.surface.frame;
        const DWORD images = current.images-first.images;
        if (!frames || images > frames || (!current.switchable && images)) break;
        std::printf("Measured %s %.3f s: %u updates (%.2f/s), %lu previews (%.2f/s)\n",
            current.switchable ? "switchable" : "fixed",seconds,frames,frames/seconds,images,images/seconds);
        std::printf("Draw calls: forwarded=%llu skipped=%llu\n",
            current.forwarded-first.forwarded,current.skipped-first.skipped);
        os.print();
        return true;
    }
    std::fputs("No continuous surface updates. Measurement discarded.\n",stderr);
    return false;
}
}
