if (_xiv_composition) {
    // Keep the render-lease watchdog and expose actual DXGI facts to the
    // observer, independently of the requested environment or game settings.
    const bool held = device->_xiv_gate.present(device);
    const auto mode = xiv::surface::selected();
    bool viewing = false;
    UINT preview_images = 0;
    if (mode == xiv::surface::policy::switchable) {
        static xiv::preview output;
        viewing = output.advance(_orig, device->_xiv_gate, held, _xiv_readback);
        preview_images = output.published;
    }
    const UINT n = ++xiv::surface::frames;
    if (n <= 3 || n % 15 == 0) {
        DXGI_SWAP_CHAIN_DESC desc{};
        const bool windowless = SUCCEEDED(_orig->GetDesc(&desc)) && !desc.OutputWindow;
        const auto count = xiv::surface::window_count();
        const xiv::surface::report info{ xiv::surface::version(), xiv::surface::requests.load(),
            desc.BufferDesc.Width, desc.BufferDesc.Height, xiv::surface::generation.load(),
            windowless ? 1u : 0u, count, n };
        const auto saved = device->SetPrivateData(xiv::surface::id,sizeof(info),&info);
        if (device->_xiv_gate.texture && SUCCEEDED(saved)) {
            static xiv::surface::publisher status;
            status.publish(info,preview_images,
                device->_xiv_gate.forwarded.load(std::memory_order_relaxed),
                device->_xiv_gate.draws.load(std::memory_order_relaxed));
        }
    }
    // The game thread issues short idle leases. Keep the normal cap when
    // viewing or when the plugin is missing, stale or relinquishes ownership.
    UINT64 until = 0;
    if (mode != xiv::surface::policy::legacy) {
        UINT size = sizeof(until);
        if (n == 1) device->SetPrivateData(xiv::surface::idle_id,size,&until);
        else if (FAILED(device->GetPrivateData(xiv::surface::idle_id,&size,&until)) ||
                 size != sizeof(until)) until = 0;
    }
    const auto now = GetTickCount64();
    const auto due = _xiv_last_frame + xiv::surface::frame_interval(now,until,viewing,held);
    if (now < due && (flags & DXGI_PRESENT_DO_NOT_WAIT) == 0)
        Sleep(static_cast<DWORD>(due - now));
    _xiv_last_frame = GetTickCount64();
    return;
}
