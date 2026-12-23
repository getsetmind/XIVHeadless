#requires -Version 7
[CmdletBinding()]
param([switch]$Live)
$ErrorActionPreference='Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    $dir = New-Item -ItemType Directory artifacts/view-test -Force
    npm install --prefix $dir.FullName --ignore-scripts --no-audit --no-fund --no-save --package-lock=false '@napi-rs/canvas@1.2.1' 'linkedom@0.18.15'
    if ($LASTEXITCODE) {throw 'Test dependency installation failed'}
    node --test tests/model.test.mjs
    if ($LASTEXITCODE) {throw 'Model tests failed'}
    node tests/view.mjs
    if ($LASTEXITCODE) {throw 'DOM/Canvas tests failed'}
    if ($Live) {
        $s = & ./xh.cmd status | ConvertFrom-Json
        if (!$s.mapKey) {throw 'Needs an active game with a local surface'}
        dotnet run --project tests -c Release -- $s.mapKey
        if ($LASTEXITCODE) {throw 'Local surface test failed'}
        node tests/view.mjs --live
        if ($LASTEXITCODE) {throw 'Live view test failed'}
    }
} finally { Pop-Location }
