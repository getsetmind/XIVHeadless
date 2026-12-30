// WARP and NULL have no physical output. For window placement only, report the desktop
// output containing this swap chain's HWND. The D3D device is unchanged.
const HRESULT hr = _orig->GetContainingOutput(ppOutput);
if (SUCCEEDED(hr) || !ppOutput || _direct3d_version != reshade::api::device_api::d3d11)
    return hr;
const auto *const device = static_cast<D3D11Device *>(static_cast<ID3D11Device *>(_direct3d_device));
if (!device->_xiv_null && !device->_xiv_gate.software) return hr;
DXGI_SWAP_CHAIN_DESC desc{};
if (FAILED(_orig->GetDesc(&desc)) || !desc.Windowed) return hr;
const HMONITOR monitor = desc.OutputWindow
    ? MonitorFromWindow(desc.OutputWindow, MONITOR_DEFAULTTONEAREST)
    : MonitorFromPoint(POINT{}, MONITOR_DEFAULTTOPRIMARY);
if (!monitor) return hr;
for (UINT n = 0; n < 32; ++n)
{
    com_ptr<IDXGIAdapter> adapter;
    if (FAILED(_parent->EnumAdapters(n, &adapter))) break;
    for (UINT i = 0; i < 32; ++i)
    {
        com_ptr<IDXGIOutput> output;
        if (FAILED(adapter->EnumOutputs(i, &output))) break;
        DXGI_OUTPUT_DESC display{};
        if (SUCCEEDED(output->GetDesc(&display)) && display.Monitor == monitor)
        {
            *ppOutput = output.release();
            static std::atomic_flag seen = ATOMIC_FLAG_INIT;
            if (!seen.test_and_set()) {

                reshade::log::message(reshade::log::level::info, "XIVHeadless: desktop output selected for window placement.");
            }
            return S_OK;
        }
    }
}
return hr;
