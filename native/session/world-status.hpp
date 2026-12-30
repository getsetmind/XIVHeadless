#pragma once
#include <windows.h>
#include <cstdio>

// One fixed-size query on the existing per-process XIVHeadless pipe. Keep
// this separate from both game controls and the full JSON observer reply.
namespace xiv::world {
inline constexpr DWORD command = 0x31444c57; // WLD1
struct sample {
    DWORD tag, pid;
    LONGLONG frame;
    DWORD territory, phase;
};
static_assert(sizeof(sample) == 24);

class channel {
    HANDLE pipe = INVALID_HANDLE_VALUE;
    HANDLE event = nullptr;
    ULONGLONG deadline = 0;
    bool transfer(bool writing, void *data, DWORD size) {
        auto bytes = static_cast<BYTE *>(data);
        while (size) {
            const auto now = GetTickCount64();
            if (now >= deadline) return false;
            OVERLAPPED request{};
            request.hEvent = event;
            ResetEvent(event);
            DWORD count = 0;
            const BOOL done = writing ?
                WriteFile(pipe,bytes,size,&count,&request) :
                ReadFile(pipe,bytes,size,&count,&request);
            if (!done) {
                if (GetLastError() != ERROR_IO_PENDING) return false;
                if (WaitForSingleObject(event,static_cast<DWORD>(deadline-now)) != WAIT_OBJECT_0) {
                    CancelIoEx(pipe,&request);
                    GetOverlappedResult(pipe,&request,&count,TRUE);
                    return false;
                }
                if (!GetOverlappedResult(pipe,&request,&count,FALSE)) return false;
            }
            if (!count || count > size) return false;
            bytes += count;
            size -= count;
        }
        return true;
    }
public:
    channel() = default;
    channel(const channel &) = delete;
    channel &operator=(const channel &) = delete;
    ~channel() {
        if (event) CloseHandle(event);
        if (pipe != INVALID_HANDLE_VALUE) CloseHandle(pipe);
    }
    bool query(DWORD pid, sample &value) {
        wchar_t name[80]{};
        swprintf_s(name,L"\\\\.\\pipe\\XIVHeadless.v1.%lu",pid);
        deadline = GetTickCount64()+2500;
        do {
            pipe = CreateFileW(name,GENERIC_READ|GENERIC_WRITE,0,nullptr,OPEN_EXISTING,
                FILE_FLAG_OVERLAPPED|SECURITY_SQOS_PRESENT|SECURITY_IDENTIFICATION,nullptr);
            if (pipe != INVALID_HANDLE_VALUE) break;
            if (GetLastError() != ERROR_PIPE_BUSY || !WaitNamedPipeW(name,300)) return false;
        } while (GetTickCount64()<deadline);
        if (pipe == INVALID_HANDLE_VALUE) return false;
        event = CreateEventW(nullptr,TRUE,FALSE,nullptr);
        DWORD op = command, length = 0;
        return event && transfer(true,&op,sizeof(op)) && transfer(false,&length,sizeof(length)) &&
            length == sizeof(value) && transfer(false,&value,sizeof(value)) &&
            value.tag == command && value.pid == pid && value.frame > 0;
    }
};

struct check {
    LONGLONG first = 0, last = 0;
    DWORD territory = 0;
    unsigned samples = 0;

    bool observe(DWORD pid) {
        sample value{};
        if (!channel().query(pid,value)) {
            std::fputs("No valid reply. Enable the matching XIVHeadless plugin in Dalamud.\n",stderr);
            return false;
        }
        if (value.phase != 2 || !value.territory) {
            std::fputs(value.phase == 0 ? "Title or login screen. Enter the world first.\n" :
                "World not ready. Wait for area loading and the local player.\n",stderr);
            return false;
        }
        if (value.frame <= last || (samples && territory != value.territory)) {
            std::fputs("World changed or framework stopped advancing. Retry after loading.\n",stderr);
            return false;
        }
        if (!samples) first = value.frame;
        last = value.frame;
        territory = value.territory;
        ++samples;
        return true;
    }
};
}
