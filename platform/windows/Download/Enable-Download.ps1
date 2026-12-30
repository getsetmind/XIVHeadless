# SPDX-License-Identifier: GPL-3.0-only
# Operate only on the verified, temporary source archive. Never modify the
# launcher used at runtime or any installed copy.
function Enable-DownloadOnly([string]$Source) {
    $manager = Join-Path $Source 'XIVLauncher.Common/Game/Patch/PatchManager.cs'
    $worker = Join-Path $Source 'XIVLauncher.Common/Patching/RemotePatchInstaller.cs'
    $view = Join-Path $Source 'XIVLauncher/Windows/ViewModel/MainWindowViewModel.cs'
    if ((Get-FileHash -LiteralPath $manager).Hash -ne 'F572A86E1A8331969CBBD2C9879CB17F2EE7788DFA0619BCB32C5B4FFFDA29B3' -or
        (Get-FileHash -LiteralPath $worker).Hash -ne '2AFB1CC8FB5BFFD287ADFAB88942209078E710585D8B26354BF1E87F6A5E9943' -or
        (Get-FileHash -LiteralPath $view).Hash -ne 'BA4933989DA013B42B16912930A58179CBBB4B5920CEB9B636B5CE2B2306287A') {
        throw 'Unexpected XIVLauncher sources. Review the download-only build.'
    }
    $queue = @'
            if (!InSetupFolder(gamePath, patchStore))
                throw new InvalidOperationException("Unexpected download workspace.");
            if (repo != Repository.Boot)
                return await SaveGamePatches().ConfigureAwait(false);
            if (!EnvironmentSettings.IsIgnoreSpaceRequirements)
'@
    $code = [IO.File]::ReadAllText($manager).Replace('public class PatchManager', 'public partial class PatchManager')
    $code = $code.Replace('            if (!EnvironmentSettings.IsIgnoreSpaceRequirements)', $queue)
    # The user-owned scratch directory does not need a separate elevated
    # patcher. In-process boot updates must also stop the worker on Bye.
    $code = $code.Replace('this.installer.StartIfNeeded(external);','this.installer.StartIfNeeded(external: false);')
    $boot = [IO.File]::ReadAllText($worker).Replace('case PatcherIpcOpCode.Bye:', 'case PatcherIpcOpCode.Bye: this.patcherCancelToken.Cancel();')
    $stop = @'
            if (loginResult.State == Launcher.LoginState.Ok)
            {
                Application.Current.Dispatcher.Invoke(() => Application.Current.Shutdown());
                return false;
            }
            if (action == AfterLoginAction.UpdateOnly)
'@
    $ui = [IO.File]::ReadAllText($view).Replace('            if (action == AfterLoginAction.UpdateOnly)', $stop)
    $ui = $ui.Replace('if (App.Settings.GamePath == null || !Directory.Exists(App.Settings.GamePath.FullName))',
        'if (!PatchManager.InSetupFolder(App.Settings.GamePath, App.Settings.PatchPath) || !Directory.Exists(App.Settings.GamePath.FullName))')
    $ui = $ui.Replace('GetLoginFunc(AfterLoginAction.Repair), () => !IsLoggingIn','GetLoginFunc(AfterLoginAction.Repair), () => false')
    if (!$code.Contains('SaveGamePatches()') -or !$code.Contains('StartIfNeeded(external: false)') -or !$boot.Contains('this.patcherCancelToken.Cancel()') -or
        !$ui.Contains('PatchManager.InSetupFolder') -or !$ui.Contains('Dispatcher.Invoke(() => Application.Current.Shutdown())')) {
        throw 'Cannot prepare a download-only launcher.'
    }
    [IO.File]::WriteAllText($manager, $code)
    [IO.File]::WriteAllText($worker, $boot)
    [IO.File]::WriteAllText($view, $ui)
    Copy-Item -LiteralPath "$PSScriptRoot/DownloadOnly.cs" -Destination (Split-Path $manager)
}
