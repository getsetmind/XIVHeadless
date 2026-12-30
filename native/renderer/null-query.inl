// Included in ReShade's existing D3D11DeviceContext::GetData, only for our NULL device.
// Native NULL signals success but leaves query payloads empty. Preserve failures
// and status-only calls. Timestamps are CPU timings, never measurements of a GPU.
const HRESULT status = _orig->GetData(pAsync, pData, DataSize, GetDataFlags);
if (status == S_OK && pData && pAsync &&
    static_cast<D3D11Device *>(_device)->_xiv_null)
{
    com_ptr<ID3D11Query> query;
    if (SUCCEEDED(pAsync->QueryInterface(IID_PPV_ARGS(&query))))
    {
        D3D11_QUERY_DESC desc = {};
        query->GetDesc(&desc);
        if (desc.Query == D3D11_QUERY_EVENT && DataSize == sizeof(BOOL))
            *static_cast<BOOL *>(pData) = TRUE;
        if (desc.Query == D3D11_QUERY_TIMESTAMP && DataSize == sizeof(UINT64)) {
            constexpr GUID stamp = {0xac1181c5,0xe080,0x49d1,{0x83,0x52,0x89,0x37,0x7b,0x6b,0x57,0x5d}};
            UINT size = sizeof(UINT64);
            query->GetPrivateData(stamp, &size, pData);
        }
        if (desc.Query == D3D11_QUERY_TIMESTAMP_DISJOINT && DataSize == sizeof(D3D11_QUERY_DATA_TIMESTAMP_DISJOINT)) {
            LARGE_INTEGER hz{};
            QueryPerformanceFrequency(&hz);
            auto *const info = static_cast<D3D11_QUERY_DATA_TIMESTAMP_DISJOINT *>(pData);
            info->Frequency = static_cast<UINT64>(hz.QuadPart);
            info->Disjoint = FALSE;
        }
    }
}
return status;
