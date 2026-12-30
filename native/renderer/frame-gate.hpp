#pragma once
#include <atomic>

// This is a per-device opt-in in the local test renderer. Data is exchanged
// through D3D11 private data, so the plugin can use the public device handle.
namespace xiv {
inline constexpr GUID backend_id = {0xc40088c1,0xf043,0x41f2,{0xbf,0x99,0xfd,0xe6,0xa3,0x00,0x40,0xcc}};
inline constexpr GUID deadline_id = {0x68ad42b8,0x783b,0x4943,{0x8f,0x5a,0x7b,0x72,0xd1,0xd4,0x48,0x31}};
inline constexpr GUID stats_id = {0xd464fbbc,0x5ab0,0x4525,{0xaf,0xa0,0x58,0x90,0x07,0x90,0x50,0xd2}};
enum class backend : UINT { none = 0, null_device = 1, hardware = 2, warp = 3, texture = 4 };
enum class work { draw, dispatch, clear };

struct stats {
    UINT64 frame, until, forwarded_draws, skipped_draws, skipped_dispatches, skipped_clears;
};
static_assert(sizeof(stats) == 48);

struct frame_gate {
    bool enabled = false;
    std::atomic<bool> suppress{false};
    bool software = false;
    bool texture = false;
    std::atomic<UINT64> frame{0}, until{0}, forwarded{0}, draws{0}, dispatches{0}, clears{0};

    bool skip(work kind) noexcept {
        if (!enabled) return false;
        using namespace std;
        const UINT64 limit = until.load(memory_order_relaxed);
        if (!suppress.load(memory_order_relaxed) && (!limit || GetTickCount64() >= limit)) {
            if (kind == work::draw) forwarded.fetch_add(1, memory_order_relaxed);
            return false;
        }
        switch (kind) {
        case work::draw: draws.fetch_add(1, memory_order_relaxed); break;
        case work::dispatch: dispatches.fetch_add(1, memory_order_relaxed); break;
        case work::clear: clears.fetch_add(1, memory_order_relaxed); break;
        }
        return true;
    }

    // Consume at most one request per frame. Never latch a permanent stop.
    bool present(ID3D11Device *dev) noexcept {
        if (!enabled) return false;
        using namespace std;
        UINT64 deadline = 0;
        UINT size = sizeof(deadline);
        const auto now = GetTickCount64();
        if (FAILED(dev->GetPrivateData(deadline_id, &size, &deadline)) || size != sizeof(deadline) ||
            deadline <= now || deadline - now > 3000) deadline = 0;
        until.store(deadline, memory_order_relaxed);
        const stats report{
            frame.fetch_add(1, memory_order_relaxed) + 1, deadline, forwarded.load(memory_order_relaxed),
            draws.load(memory_order_relaxed), dispatches.load(memory_order_relaxed), clears.load(memory_order_relaxed)
        };
        if (FAILED(dev->SetPrivateData(stats_id, sizeof(report), &report))) {
            until.store(0, memory_order_relaxed);
            return false;
        }
        return deadline != 0;
    }
};
}
