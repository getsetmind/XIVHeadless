#requires -Version 7
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    foreach ($dir in 'build','benchmarks','tools','packaging','platform/windows/Download','tests/Compact','tests/Installer','tests/Observer') {
        foreach ($script in Get-ChildItem -LiteralPath $dir -Filter '*.ps1') {
            $errors = $null
            $null = [Management.Automation.Language.Parser]::ParseFile($script.FullName,[ref]$null,[ref]$errors)
            if ($errors) { throw "$script $errors" }
        }
    }
    & ./tools/Test-DisplayMode.ps1
    & ./tests/Installer/Test-DataMode.ps1
    & ./tests/Compact/Test-Assets.ps1
    # Keep these outputs separate from any running dashboard and plugin.
    $projects = @('src/Observer','src/Preview','src/Compact','tests')
    $dlls = if ($env:DALAMUD_HOME) { $env:DALAMUD_HOME } else { "$env:APPDATA/XIVLauncher/addon/Hooks/dev" }
    if ((Test-Path -LiteralPath "$dlls/Lumina.dll") -and (Test-Path -LiteralPath "$dlls/Lumina.Excel.dll") -and
        (Test-Path -LiteralPath "$dlls/TerraFX.Interop.Windows.dll")) {
        $projects += 'tests/CompactCheck'
    }
    foreach ($project in $projects) {
        # Optional SDK references can change without a project file change.
        # Rebuild the test host so its .deps.json matches the active references.
        $options = @()
        if ($project -eq 'tests') { $options += '--no-incremental' }
        dotnet build $project -c Release --artifacts-path artifacts/check --source https://api.nuget.org/v3/index.json -v:q @options
        if ($LASTEXITCODE) {throw "Failed to build $project"}
    }
    & ./artifacts/check/bin/Tests/release/Tests.exe
    if ($LASTEXITCODE) {throw 'Managed checks failed'}
    & ./tests/Observer/Test-Arguments.ps1 -Cli ./artifacts/check/bin/Observer/release/xh.exe
    node --test tests/model.test.mjs
    if ($LASTEXITCODE) {throw 'Dashboard checks failed'}
} finally {
    Pop-Location
}
