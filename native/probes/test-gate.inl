// Real device integration test. A staging read checks whether the draw made
// it to the target, independently of the renderer's own counters.
void check_gate(ID3D11Device *dev, ID3D11DeviceContext *ctx, IDXGISwapChain *swap,
                ID3D11Texture2D *staging) {
    D3D11_TEXTURE2D_DESC d{};
    staging->GetDesc(&d);
    d.Usage = D3D11_USAGE_DEFAULT;
    d.BindFlags = D3D11_BIND_RENDER_TARGET;
    d.CPUAccessFlags = 0;
    ComPtr<ID3D11Texture2D> target;
    ComPtr<ID3D11RenderTargetView> view;
    check(dev->CreateTexture2D(&d,nullptr,&target),"test target");
    check(dev->CreateRenderTargetView(target.Get(),nullptr,&view),"test RTV");

    auto stats = [&] {
        xiv::stats val{};
        UINT len = sizeof(val);
        check(dev->GetPrivateData(xiv::stats_id, &len, &val),"frame stats");
        if (len != sizeof(val)) throw std::runtime_error("bad frame report");
        return val;
    };
    auto present = [&] {
        check(swap->Present(0,0),"gate present");
        return stats();
    };
    auto set = [&](UINT64 deadline) {
        check(dev->SetPrivateData(xiv::deadline_id,sizeof(deadline),&deadline),"change lease");
        return present();
    };
    auto color = [&] {
        ctx->CopyResource(staging,target.Get());
        D3D11_MAPPED_SUBRESOURCE m{};
        check(ctx->Map(staging,0,D3D11_MAP_READ,0,&m),"read color");
        UINT32 pixel{};
        memcpy(&pixel,static_cast<BYTE*>(m.pData)+8*m.RowPitch+8*4,4);
        ctx->Unmap(staging,0);
        return pixel;
    };
    auto draw = [&] {
        const float green[4]{0,1,0,1};
        ctx->ClearRenderTargetView(view.Get(),green);
        ctx->OMSetRenderTargets(1,view.GetAddressOf(),nullptr);
        ctx->Draw(3,0);
        ctx->OMSetRenderTargets(0,nullptr,nullptr);
    };

    auto shaderData = shader("cs_5_0","[numthreads(1,1,1)] void main(){}");
    ComPtr<ID3D11ComputeShader> compute;
    check(dev->CreateComputeShader(shaderData->GetBufferPointer(),shaderData->GetBufferSize(),nullptr,&compute),"CS");
    ctx->CSSetShader(compute.Get(),nullptr,0);
    D3D11_QUERY_DESC counterDesc{D3D11_QUERY_PIPELINE_STATISTICS,0};
    ComPtr<ID3D11Query> counter;
    check(dev->CreateQuery(&counterDesc,&counter),"pipeline statistics");
    auto measure = [&](const char* label) {
        ctx->Begin(counter.Get());
        draw();
        ctx->Dispatch(1,1,1);
        ctx->End(counter.Get());
        ctx->Flush();
        D3D11_QUERY_DATA_PIPELINE_STATISTICS data{};
        const auto started = GetTickCount64();
        HRESULT hr = S_FALSE;
        while (hr==S_FALSE && GetTickCount64()-started<1500) {
            hr = ctx->GetData(counter.Get(),&data,sizeof(data),0);
            if (hr==S_FALSE) Sleep(1);
        }
        if (hr!=S_OK) throw std::runtime_error("No pipeline statistics");
        std::printf("  %s pipeline: IA=%llu VS=%llu PS=%llu CS=%llu\n",label,
            data.IAVertices,data.VSInvocations,data.PSInvocations,data.CSInvocations);
        return data;
    };
    const auto normal = measure("normal");
    if (!normal.IAVertices || !normal.VSInvocations || !normal.PSInvocations)
        throw std::runtime_error("no pipeline work in reference draw");
    const float red[4]{1,0,0,1};
    ctx->ClearRenderTargetView(view.Get(),red);
    if (color()!=0xff0000ff) throw std::runtime_error("bad initial color");
    const auto before = set(GetTickCount64()+2500);
    if (!before.until) throw std::runtime_error("lease not active");
    const auto suppressed = measure("blank");
    if (suppressed.IAVertices || suppressed.VSInvocations || suppressed.PSInvocations || suppressed.CSInvocations)
        throw std::runtime_error("pipeline still executed work");
    const auto during = present();
    if (color()!=0xff0000ff || during.frame <= before.frame || during.forwarded_draws!=before.forwarded_draws ||
        during.skipped_draws != before.skipped_draws+1 || during.skipped_dispatches != before.skipped_dispatches+1 ||
        during.skipped_clears != before.skipped_clears+1) throw std::runtime_error("suppression mismatch");
    const auto after = set(0);
    const auto restored = measure("restored");
    if (normal.IAVertices != restored.IAVertices || !restored.VSInvocations || !restored.PSInvocations ||
        normal.CSInvocations != restored.CSInvocations) throw std::runtime_error("pipeline not restored");
    if (color()!=0xffff0000 || after.until || present().forwarded_draws!=before.forwarded_draws+1)
        throw std::runtime_error("draw not restored");
    if (set(GetTickCount64()+60000).until) throw std::runtime_error("invalid lease accepted");
    if (!set(GetTickCount64()+200).until) throw std::runtime_error("short lease failed");
    Sleep(250);
    ctx->ClearRenderTargetView(view.Get(),red);
    if (color()!=0xff0000ff || present().until) throw std::runtime_error("watchdog failed");
    std::puts("  gate: RGB red -> red (blocked) -> blue (restored), dispatch, clear, watchdog OK");
}
