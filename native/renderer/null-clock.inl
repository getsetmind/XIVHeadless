// Preserve a repeatable timestamp at End(). The NULL command stream is CPU-only.
if (pAsync && static_cast<D3D11Device *>(_device)->_xiv_null)
{
    com_ptr<ID3D11Query> query;
    if (SUCCEEDED(pAsync->QueryInterface(IID_PPV_ARGS(&query))))
    {
        D3D11_QUERY_DESC desc{};
        query->GetDesc(&desc);
        if (desc.Query == D3D11_QUERY_TIMESTAMP) {
            constexpr GUID stamp = {0xac1181c5,0xe080,0x49d1,{0x83,0x52,0x89,0x37,0x7b,0x6b,0x57,0x5d}};
            LARGE_INTEGER value{};
            QueryPerformanceCounter(&value);
            query->SetPrivateData(stamp, sizeof(value), &value);
        }
    }
}
