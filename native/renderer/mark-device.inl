if (selection != xiv::backend::none)
{
    device_proxy->_xiv_null = selection == xiv::backend::null_device;
    const HRESULT tagged = device->SetPrivateData(xiv::backend_id, sizeof(selection), &selection);
    device_proxy->_xiv_gate.enabled = SUCCEEDED(tagged) && !device_proxy->_xiv_null;
    device_proxy->_xiv_gate.software = selection == xiv::backend::warp;
    device_proxy->_xiv_gate.texture = selection == xiv::backend::texture;
    const char *label = device_proxy->_xiv_null ? "NULL" : selection == xiv::backend::warp ? "WARP" :
        selection == xiv::backend::texture ? "offscreen texture" : "switchable";
    reshade::log::message(reshade::log::level::info,
        "XIVHeadless: D3D11 %s device created, tag status %08x.", label, static_cast<unsigned int>(tagged));
}
