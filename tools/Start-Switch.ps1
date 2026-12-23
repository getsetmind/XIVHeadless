#requires -Version 7
[CmdletBinding()]
param(
    [string]$Trial = "$env:LOCALAPPDATA\XIVHeadless\Trial",
    [switch]$KeepWindow,
    [switch]$ManualLogin
)
$ErrorActionPreference='Stop'
if (Get-Process -Name ffxiv_dx11,XIVLauncher -ErrorAction SilentlyContinue) {
    throw 'Exit the active game and launcher first. No process will be closed for you.'
}
& "$PSScriptRoot/Update-TrialRenderer.ps1" -Trial $Trial
& "$PSScriptRoot/Start-Trial.ps1" -Mode Switch -Trial $Trial -KeepWindow:$KeepWindow -ManualLogin:$ManualLogin
