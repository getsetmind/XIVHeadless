#requires -Version 7
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    foreach ($dir in 'build','benchmarks','tools','packaging') {
        foreach ($script in Get-ChildItem -LiteralPath $dir -Filter '*.ps1') {
            $errors = $null
            $null = [Management.Automation.Language.Parser]::ParseFile($script.FullName,[ref]$null,[ref]$errors)
            if ($errors) { throw "$script $errors" }
        }
    }
    & ./tools/Test-DisplayMode.ps1
    # Keep these outputs separate from any running dashboard and plugin.
    foreach ($project in 'src/Observer','src/Preview','tests') {
        dotnet build $project -c Release --artifacts-path artifacts/check --source https://api.nuget.org/v3/index.json -v:q
        if ($LASTEXITCODE) {throw "Failed to build $project"}
    }
    & ./artifacts/check/bin/Tests/release/Tests.exe
    if ($LASTEXITCODE) {throw 'Managed checks failed'}
    node --test tests/model.test.mjs
    if ($LASTEXITCODE) {throw 'Dashboard checks failed'}
} finally {
    Pop-Location
}
