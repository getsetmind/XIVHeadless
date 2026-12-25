if (_xiv_composition) {
    xiv::preview::release(_xiv_readback);
    const UINT w = Width ? Width : xiv::surface::width.load();
    const UINT h = Height ? Height : xiv::surface::height.load();
    const UINT buffers = BufferCount == 1 ? 2 : BufferCount;
    const HRESULT result = _orig->ResizeBuffers(buffers, w, h, NewFormat, 0);
    if (SUCCEEDED(result)) {
        xiv::surface::width = w;
        xiv::surface::height = h;
        ++xiv::surface::generation;
    }
    reshade::log::message(reshade::log::level::info,"XIVHeadless: composition resize %ux%u status %08x.",w,h,static_cast<UINT>(result));
    return result;
}
