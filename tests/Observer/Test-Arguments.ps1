#requires -Version 7
param([Parameter(Mandatory)][string]$Cli)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
# An invalid request should fail before a game or an open pipe is needed.
$cases = [ordered]@{
    '--pid 0 status' = 'Expected --pid'
    '--pid nope status' = 'Expected --pid'
    '--pid 12' = 'Expected --pid'
    '--pid 2 serve-all' = 'Omit --pid'
    'serve-all 999' = 'Invalid port'
    '--pid 2 serve 66666' = 'Invalid port'
    '--pid 2 watch 0' = 'Duration must be positive'
    '--pid 2 watch x' = 'Duration must be positive'
    '--pid 2 hold -1' = 'Duration must be positive'
    'verify-surface' = 'Select one trial'
}
foreach ($case in $cases.GetEnumerator()) {
    $arguments = $case.Key.Split(' ')
    $message = & $Cli @arguments 2>&1
    if ($LASTEXITCODE -ne 1 -or !"$message".StartsWith($case.Value)) {
        throw "Unexpected response to xh $($case.Key) ($LASTEXITCODE) $message"
    }
}
Write-Host "$($cases.Count) CLI argument checks passed."
