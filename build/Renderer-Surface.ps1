# Opt-in changes for the isolated x64 composition renderer.
function Add-SurfaceChanges([string]$File, [hashtable]$Changes) {
    $newline = [Environment]::NewLine
    $indent = $newline + [char]9
    switch ($File) {
        'exports.def' {
            $key = 'RegisterClassExW = HookRegisterClassExW PRIVATE'
            $Changes[$key] = @($key, 'CreateWindowExA = XIVSurfaceCreateA PRIVATE',
                'CreateWindowExW = XIVSurfaceCreateW PRIVATE', 'GetClientRect = XIVSurfaceClientRect PRIVATE',
                'GetWindowRect = XIVSurfaceWindowRect PRIVATE') -join $indent
        }
        'user32.cpp' {
            $Changes['#include <Windows.h>'] = '#include <Windows.h>' + $newline + '#include "d3d11/surface.hpp"' + $newline + '#include "d3d11/surface-frontend.inl"'
            foreach ($suffix in 'A','W') {
                $key = "return reshade::hooks::call(HookRegisterClassEx$suffix)(&wndclass);"
                $Changes[$key] = @(
                    "const ATOM registered = reshade::hooks::call(HookRegisterClassEx$suffix)(&wndclass);",
                    'if (registered && xiv::surface::enabled() && wndclass.hInstance == GetModuleHandleW(nullptr) && xiv::surface::app_class(wndclass.lpszClassName))',
                    '    xiv::surface::atom = registered;',
                    'return registered;') -join $indent
            }
        }
        'dxgi.cpp' {
            $Changes['#include "dxgi_swapchain.hpp"'] = '#include "dxgi_swapchain.hpp"' + $newline + '#include "d3d11/surface.hpp"' + $newline + '#include "d3d11/texture-chain.hpp"'
            $key = 'DXGI_SWAP_CHAIN_DESC desc = *pDesc;'
            $Changes[$key] = '#include "d3d11/surface-create.inl"' + $indent + $key
        }
        'dxgi_factory.cpp' {
            $Changes['#include "dxgi_factory.hpp"'] = '#include "dxgi_factory.hpp"' + $newline + '#include "d3d11/surface.hpp"'
            # The legacy CreateSwapChain path already unwraps the D3D11 device and builds
            # its own proxy. The factory object also needs the runtime re-entry guard
            # used by the upstream free function, or Present and Draw get counted twice.
            $key = 'return IDXGIFactory2_CreateSwapChainForComposition_Impl(this, pDevice, pDesc, pRestrictToOutput, ppSwapChain,'
            $Changes[$key] = 'extern thread_local bool g_in_dxgi_runtime;' + $indent +
                'if (g_in_dxgi_runtime && xiv::surface::enabled() && xiv::surface::requests.load())' + $indent +
                '    return static_cast<IDXGIFactory2 *>(_orig)->CreateSwapChainForComposition(pDevice, pDesc, pRestrictToOutput, ppSwapChain);' + $indent + $key
            $key = 'return _orig->MakeWindowAssociation(WindowHandle, Flags);'
            $Changes[$key] = 'if (xiv::surface::matches(WindowHandle)) return S_OK;' + $indent + $key
        }
        'dxgi_swapchain.hpp' {
            $key = 'bool _is_initialized = false;'
            $Changes[$key] = $key + $indent + 'bool _xiv_composition = false;' + $indent + 'ULONGLONG _xiv_last_frame = 0;' + $indent + 'struct ID3D11Texture2D *_xiv_readback = nullptr;'
        }
        'dxgi_swapchain.cpp' {
            $Changes['#include "dxgi_swapchain.hpp"'] = '#include "dxgi_swapchain.hpp"' + $newline + '#include "d3d11/surface-publisher.hpp"' + $newline + '#include "d3d11/preview.hpp"'
            $key = '// Also skip when the same frame is presented multiple times'
            $Changes[$key] = $Changes[$key].Replace('if (device->_xiv_null', '#include "d3d11/surface-present.inl"' + $indent + 'if (device->_xiv_null')
            $bodies = @{
                'void DXGISwapChain::on_init(bool resize)' = @'
if (!resize && xiv::surface::enabled()) {
        UINT tag = 0, bytes = sizeof(tag);
        _xiv_composition = SUCCEEDED(_orig->GetPrivateData(xiv::surface::id, &bytes, &tag)) &&
            bytes == sizeof(tag) && tag == xiv::surface::version();
    }
    if (_xiv_composition) { _is_initialized = true; return; }
'@
                'void DXGISwapChain::on_reset(bool resize)' = 'if (_xiv_composition) { xiv::preview::release(_xiv_readback); _is_initialized = false; return; }'
                'void DXGISwapChain::on_finish_present(HRESULT hr, UINT flags)' = 'if (_xiv_composition) return;'
                'HRESULT STDMETHODCALLTYPE DXGISwapChain::ResizeBuffers(UINT BufferCount, UINT Width, UINT Height, DXGI_FORMAT NewFormat, UINT SwapChainFlags)' = '#include "d3d11/surface-resize.inl"'
                'HRESULT STDMETHODCALLTYPE DXGISwapChain::SetFullscreenState(BOOL Fullscreen, IDXGIOutput *pTarget)' = 'if (_xiv_composition) return Fullscreen ? DXGI_ERROR_NOT_CURRENTLY_AVAILABLE : S_OK;'
                'HRESULT STDMETHODCALLTYPE DXGISwapChain::GetFullscreenState(BOOL *pFullscreen, IDXGIOutput **ppTarget)' = 'if (_xiv_composition) { if (pFullscreen) *pFullscreen = FALSE; if (ppTarget) *ppTarget = nullptr; return S_OK; }'
                'HRESULT STDMETHODCALLTYPE DXGISwapChain::ResizeTarget(const DXGI_MODE_DESC *pNewTargetParameters)' = @'
if (_xiv_composition) {
        if (!pNewTargetParameters) return E_INVALIDARG;
        if (pNewTargetParameters->Width && pNewTargetParameters->Height) {
            xiv::surface::width = pNewTargetParameters->Width;
            xiv::surface::height = pNewTargetParameters->Height;
        }
        return S_OK;
    }
'@
            }
            foreach ($entry in $bodies.GetEnumerator()) {
                $key = $entry.Key + $newline + '{'
                $Changes[$key] = $key + $indent + $entry.Value
            }
        }
    }
}
