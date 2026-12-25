// Replace the legacy windowed presentation target with a genuine DXGI
// composition chain. Never bind a visual, desktop target or borrowed HWND.
if (xiv::surface::matches(pDesc->OutputWindow)) {
    *ppSwapChain = nullptr;
    if (direct3d_version != reshade::api::device_api::d3d11 || !device_proxy ||
        !reinterpret_cast<D3D11Device *>(device_proxy.get())->_xiv_gate.software ||
        pDesc->SampleDesc.Count != 1 || !(pDesc->BufferUsage & DXGI_USAGE_RENDER_TARGET_OUTPUT))
        return DXGI_ERROR_UNSUPPORTED;
    com_ptr<IDXGIFactory2> factory;
    HRESULT result = pFactory->QueryInterface(&factory);
    if (FAILED(result)) return result;
    DXGI_SWAP_CHAIN_DESC1 sd{};
    sd.Width = pDesc->BufferDesc.Width ? pDesc->BufferDesc.Width : xiv::surface::width.load();
    sd.Height = pDesc->BufferDesc.Height ? pDesc->BufferDesc.Height : xiv::surface::height.load();
    sd.Format = pDesc->BufferDesc.Format;
    sd.SampleDesc.Count = 1;
    sd.BufferUsage = pDesc->BufferUsage;
    sd.BufferCount = pDesc->BufferCount < 2 ? 2 : pDesc->BufferCount;
    sd.Scaling = DXGI_SCALING_STRETCH;
    sd.SwapEffect = DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL;
    sd.AlphaMode = DXGI_ALPHA_MODE_IGNORE;
    com_ptr<IDXGISwapChain1> composed;
    const bool saved = g_in_dxgi_runtime;
    g_in_dxgi_runtime = true;
    result = factory->CreateSwapChainForComposition(pDevice, &sd, nullptr, &composed);
    g_in_dxgi_runtime = saved;
    if (FAILED(result)) {
        reshade::log::message(reshade::log::level::error,"XIVHeadless: composition failed %08x.",static_cast<unsigned>(result));
        return result;
    }
    DXGI_SWAP_CHAIN_DESC actual{};
    if (FAILED(composed->GetDesc(&actual)) || actual.OutputWindow ||
        FAILED(composed->SetPrivateData(xiv::surface::id, sizeof(UINT), &xiv::surface::version)))
        return DXGI_ERROR_UNSUPPORTED;
    xiv::surface::width = actual.BufferDesc.Width;
    xiv::surface::height = actual.BufferDesc.Height;
    reinterpret_cast<D3D11Device *>(device_proxy.get())->_xiv_gate.suppress =
        xiv::surface::selected() != xiv::surface::policy::legacy;
    ++xiv::surface::generation;
    reshade::log::message(reshade::log::level::info,"XIVHeadless: composition chain %ux%u, OutputWindow=NULL, FFXIVGAME windows=%u.",
        actual.BufferDesc.Width, actual.BufferDesc.Height,xiv::surface::window_count());
    *ppSwapChain = composed.release();
    init_swapchain_proxy(pFactory,direct3d_version,device_proxy,*ppSwapChain,sd.BufferUsage,0,actual,false);
    return S_OK;
}
