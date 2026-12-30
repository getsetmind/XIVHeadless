#requires -Version 7
[CmdletBinding()]
param([ValidateSet('x64','Win32')] [string]$Platform = 'x64', [switch]$Windowless)
if ($Windowless -and $Platform -ne 'x64') { throw 'Windowless trials require x64' }
. "$PSScriptRoot/Renderer-Surface.ps1"
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root $(if ($Windowless) {'artifacts/SurfaceBuild'} else {'artifacts'})
$dir = Join-Path $out 'ReShade'
$pin = '564c6c1b0c5fe5861ce3adc3ce8573ef9ecd492a'
New-Item -ItemType Directory -Force $out | Out-Null
if (!(Test-Path "$dir/.git")) {
    git clone --branch v6.9.1 --depth 1 --recurse-submodules --shallow-submodules --jobs 4 https://github.com/crosire/reshade.git $dir
    if ($LASTEXITCODE) {throw 'ReShade checkout failed'}
}
if ((git -C $dir rev-parse HEAD) -ne $pin) {throw 'Wrong ReShade revision'}
function Set-RendererSource([string]$File, [hashtable]$Changes) {
    $source = if ($File -like 'dxgi*') {"source/dxgi/$File"} elseif ($File -eq 'user32.cpp') {"source/windows/$File"} elseif ($File -eq 'exports.def') {"res/$File"} else {"source/d3d11/$File"}
    if ($Windowless) { Add-SurfaceChanges $File $Changes }
    $path = Join-Path $dir $source
    $original = (git -C $dir show "HEAD:$source") -join [Environment]::NewLine
    $modified = $original
    foreach ($entry in $Changes.GetEnumerator()) {
        if (($modified.Split([string]$entry.Key)).Length -ne 2) { throw "Unexpected upstream source: $File" }
        $modified = $modified.Replace($entry.Key, $entry.Value)
    }
    if ($File -eq 'd3d11_device_context.cpp') {
        $groups = @{
            draw = 'Draw','DrawIndexed','DrawInstanced','DrawIndexedInstanced','DrawAuto','DrawIndexedInstancedIndirect','DrawInstancedIndirect'
            dispatch = 'Dispatch','DispatchIndirect'
            clear = 'ClearRenderTargetView','ClearUnorderedAccessViewUint','ClearUnorderedAccessViewFloat','ClearDepthStencilView','ClearView','GenerateMips'
        }
        foreach ($kind in $groups.Keys) {
            foreach ($method in $groups[$kind]) {
                $pattern = "D3D11DeviceContext::$method\([^\r\n]*\)\r?\n\{"
                if ([regex]::Matches($modified,$pattern).Count -ne 1) {throw "Missing $method"}
                $extra = "if (static_cast<D3D11Device *>(_device)->_xiv_gate.skip(xiv::work::$kind)) return;"
                $modified = [regex]::Replace($modified, $pattern, ('$0' + $nl + $extra))
            }
        }
    }
    $modified = $modified -replace '\r?\n', [Environment]::NewLine
    $existing = (Get-Content -LiteralPath $path) -join [Environment]::NewLine
    if ($existing -ceq $modified) {return}
    $stamp = Join-Path $out "generated-$File.sha256"
    if ($existing -cne $original -and (!(Test-Path $stamp) -or (Get-FileHash $path).Hash -ne (Get-Content $stamp -Raw))) {
        throw "Refusing to overwrite local changes in $File"
    }
    Set-Content -LiteralPath $path -Value $modified -Encoding utf8NoBOM
    (Get-FileHash $path).Hash | Set-Content -LiteralPath $stamp -NoNewline
}
$nl = [Environment]::NewLine + [char]9
foreach ($file in 'exports.def','user32.cpp','dxgi.cpp','dxgi_factory.cpp','dxgi_swapchain.hpp') {
    Set-RendererSource $file @{}
}
Set-RendererSource 'd3d11.cpp' @{
    'if (DriverType == D3D_DRIVER_TYPE_WARP || DriverType == D3D_DRIVER_TYPE_REFERENCE)' = 'if ((DriverType == D3D_DRIVER_TYPE_WARP && selection != xiv::backend::warp) || DriverType == D3D_DRIVER_TYPE_REFERENCE)'
    'adapter_desc.VendorId == 0x1414' = 'selection != xiv::backend::warp && adapter_desc.VendorId == 0x1414'
    'com_ptr<DXGIAdapter> adapter_proxy;' = '#include "select-renderer.inl"' + $nl + 'com_ptr<DXGIAdapter> adapter_proxy;'
    'device_proxy = D3D11Device::wrap(adapter.get(), dxgi_device.get(), device);' = 'device_proxy = D3D11Device::wrap(adapter.get(), dxgi_device.get(), device);' + $nl + [char]9 + '#include "mark-device.inl"'
}
Set-RendererSource 'd3d11_device.hpp' @{
    '#include "d3d11_impl_device.hpp"' = '#include "d3d11_impl_device.hpp"' + [Environment]::NewLine + '#include "frame-gate.hpp"'
    'D3D11DeviceContext *_immediate_context = nullptr;' = 'D3D11DeviceContext *_immediate_context = nullptr;' + $nl + 'bool _xiv_null = false;' + $nl + 'xiv::frame_gate _xiv_gate;'
}
Set-RendererSource 'd3d11_device_context.cpp' @{
    'return _orig->GetData(pAsync, pData, DataSize, GetDataFlags);' = '#include "null-query.inl"'
    '_orig->End(pAsync);' = '_orig->End(pAsync);' + $nl + '#include "null-clock.inl"'
}
Set-RendererSource 'dxgi_swapchain.cpp' @{
    '// Also skip when the same frame is presented multiple times' = @'
if (_direct3d_version == reshade::api::device_api::d3d11)
    {
        auto *device = static_cast<D3D11Device *>(static_cast<ID3D11Device *>(_direct3d_device));
        if (device->_xiv_null || device->_xiv_gate.present(device)) return;
    }
    // Also skip when the same frame is presented multiple times
'@
    'return _orig->GetContainingOutput(ppOutput);' = '#include "d3d11/null-output.inl"'
}
# ReShade consumes flat d3d11 includes. Keep the build inputs explicit so
# neither the session executable nor test-only code can enter the renderer.
$includes = @('renderer/select-renderer.inl','renderer/null-query.inl','renderer/mark-device.inl',
    'renderer/null-clock.inl','renderer/null-output.inl','renderer/frame-gate.hpp')
if ($Windowless) {
    $includes += 'protocol/surface-status.hpp','protocol/preview-header.hpp',
        'renderer/surface.hpp','renderer/surface-publisher.hpp','renderer/texture-chain.hpp',
        'renderer/surface-frontend.inl','renderer/surface-create.inl','renderer/surface-resize.inl',
        'renderer/surface-present.inl','renderer/preview.hpp'
}
foreach ($file in $includes) {
    $source = Join-Path "$root/native" $file
    $target = Join-Path "$dir/source/d3d11" (Split-Path -Leaf $file)
    if (!(Test-Path -LiteralPath $target) -or (Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $source).Hash) {
        Copy-Item -LiteralPath $source -Destination $target
    }
}
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find 'MSBuild\Current\Bin\MSBuild.exe' | Select-Object -First 1
if (!$msbuild) {throw 'MSVC x64 with Windows SDK required'}
$venv = Join-Path $out 'renderer-python'
if (!(Test-Path "$venv/Scripts/python.exe")) {
    py -3 -m venv $venv
    if ($LASTEXITCODE) {throw 'Python 3 venv creation failed'}
}
$oldPath = $env:Path
try {
    $env:Path = "$venv\Scripts;$oldPath"
    & $msbuild "$dir\ReShade.vcxproj" -nologo -m:3 -v:minimal -p:Configuration=Release "-p:Platform=$Platform" "-p:SolutionDir=$dir\" -p:CL_MPCount=3
    if ($LASTEXITCODE) {throw "ReShade build failed $LASTEXITCODE"}
    Get-Item "$dir/bin/$Platform/Release/ReShade*.dll"
} finally {
    $env:Path = $oldPath
}
