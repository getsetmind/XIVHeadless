if (_xiv_composition) {
    // Keep the render-lease watchdog and expose actual DXGI facts to the
    // observer, independently of the requested environment or game settings.
    const bool held = device->_xiv_gate.present(device);
    if (xiv::surface::selected() == xiv::surface::policy::switchable) {
        static xiv::preview output;
        output.advance(_orig, device->_xiv_gate, held, _xiv_readback);
    }
    const UINT n = ++xiv::surface::frames;
    if (n <= 3 || n % 15 == 0) {
        DXGI_SWAP_CHAIN_DESC desc{};
        const bool windowless = SUCCEEDED(_orig->GetDesc(&desc)) && !desc.OutputWindow;
        const auto count = xiv::surface::window_count();
        const xiv::surface::report info{ xiv::surface::version, xiv::surface::requests.load(),
            desc.BufferDesc.Width, desc.BufferDesc.Height, xiv::surface::generation.load(),
            windowless ? 1u : 0u, count, n };
        device->SetPrivateData(xiv::surface::id,sizeof(info),&info);
    }
    // A composition surface without a display has no reliable vsync pacing.
    // Cap it at approx. 60 Hz to avoid spinning through frames when idle.
    const auto now = GetTickCount64();
    if (now < _xiv_next_frame && (flags & DXGI_PRESENT_DO_NOT_WAIT) == 0)
        Sleep(static_cast<DWORD>(_xiv_next_frame - now));
    _xiv_next_frame = GetTickCount64() + 16;
    return;
}
