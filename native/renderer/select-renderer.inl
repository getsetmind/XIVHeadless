// Only our dedicated process subtree opts in. Unrelated processes and normal
// launches retain ReShade's unmodified device selection.
static const xiv::backend requested = [] {
    wchar_t path[MAX_PATH]{};
    const DWORD n = GetModuleFileNameW(nullptr, path, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) return xiv::backend::none;
    const wchar_t *name = wcsrchr(path, L'\\');
    if (name == nullptr || (_wcsicmp(name + 1, L"ffxiv_dx11.exe") &&
        _wcsicmp(name + 1, L"XIVHeadless.RenderTest.exe"))) return xiv::backend::none;
    wchar_t value[16]{};
    if (GetEnvironmentVariableW(L"XIVHEADLESS_DRIVER", value, 16) >= 16) return xiv::backend::none;
    if (!wcscmp(value, L"null")) return xiv::backend::null_device;
    if (!wcscmp(value, L"switch")) return xiv::backend::hardware;
    if (!wcscmp(value, L"warp")) return xiv::backend::warp;
    if (!wcscmp(value, L"texture") &&
        GetEnvironmentVariableW(L"XIVHEADLESS_SURFACE", value, 16) == 7 &&
        !wcscmp(value, L"texture")) return xiv::backend::texture;
    return xiv::backend::none;
}();
const auto selection = ((DriverType == D3D_DRIVER_TYPE_HARDWARE || DriverType == D3D_DRIVER_TYPE_UNKNOWN)
    && Software == nullptr) ? requested : xiv::backend::none;
if (selection == xiv::backend::null_device || selection == xiv::backend::warp)
{
    pAdapter = nullptr;
    DriverType = selection == xiv::backend::warp ? D3D_DRIVER_TYPE_WARP : D3D_DRIVER_TYPE_NULL;
    reshade::log::message(reshade::log::level::info, "XIVHeadless: requesting D3D11 %s device.",
        selection == xiv::backend::warp ? "WARP" : "NULL");
}
