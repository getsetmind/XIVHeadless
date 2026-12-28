#requires -Version 7
# Run once per build. The instrumented xh server uses its own port and exits
# at the end of this test. No game or pre-existing observer is stopped.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Observer,
    [ValidateRange(1024,65535)][int]$Port=17359
)
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath $Observer).Path
if ([IO.Path]::GetFileName($exe) -ne 'xh.exe') {throw 'Expected a local xh.exe build'}
$network=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties()
if ($Port -in $network.GetActiveTcpListeners().Port) {throw 'Test port is busy'}
$games=@(Get-Process -Name ffxiv_dx11 -ErrorAction Stop)
if (!$games.Count) {throw 'Start a windowless client with the observer plugin first'}
if (!('XhBench.ProcessIO' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace XhBench {
    public static class ProcessIO {
        [StructLayout(LayoutKind.Sequential)]
        public struct Counters { public ulong Reads, Writes, Other, ReadBytes, WrittenBytes, OtherBytes; }
        [DllImport("kernel32.dll")]
        public static extern bool GetProcessIoCounters(IntPtr process, out Counters counters);
    }
}
'@
}
function Read-ObserverUsage {
    if ($server.HasExited) {throw 'Observer exited'}
    $server.Refresh()
    $io=[XhBench.ProcessIO+Counters]::new()
    if (![XhBench.ProcessIO]::GetProcessIoCounters($server.Handle,[ref]$io)) {throw 'No process I/O counters'}
    [pscustomobject]@{
        time=$clock.Elapsed.TotalSeconds
        cpu=$server.TotalProcessorTime.TotalMilliseconds
        read=$io.ReadBytes
        private=$server.PrivateMemorySize64/1MB
    }
}
function Write-ObserverInterval($Start, $Stage, $Counts=@()) {
    $end=Read-ObserverUsage
    [pscustomobject]@{
        stage=$Stage
        seconds=[Math]::Round($end.time-$Start.time,2)
        cpuMs=[Math]::Round($end.cpu-$Start.cpu,1)
        readBytes=$end.read-$Start.read
        privateMiB=[Math]::Round($end.private,2)
        samples=@($Counts | Sort-Object)
    }
}

$address="http://127.0.0.1:$Port"
$server=Start-Process -FilePath $exe -ArgumentList 'serve-all',$Port -WorkingDirectory (Split-Path $exe) -WindowStyle Hidden -PassThru
$clock=[Diagnostics.Stopwatch]::StartNew()
$client=[Net.Http.HttpClient]::new([Net.Http.SocketsHttpHandler]@{UseProxy=$false})
$readers=@()
$timeout=[Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(60))
try {
    Start-Sleep -Milliseconds 1800
    if ($server.HasExited -or $server.Path -ne $exe) {throw 'Could not start the test server'}
    $null=$client.GetStringAsync("$address/model.js",$timeout.Token).GetAwaiter().GetResult()
    $a=Read-ObserverUsage
    Start-Sleep -Seconds 8
    Write-ObserverInterval $a idle
    foreach ($tab in 1,2) {
        $stream=$client.GetStreamAsync("$address/api/sessions",$timeout.Token).GetAwaiter().GetResult()
        $readers+=[IO.StreamReader]::new($stream)
    }
    $last=@{}
    $seen=@{}
    $warm=$true
    $a=Read-ObserverUsage
    do {
        for ($i=0; $i -lt $readers.Count; $i++) {
            $line=$readers[$i].ReadLineAsync($timeout.Token).AsTask().GetAwaiter().GetResult()
            if ($null -eq $line) {throw 'Stream closed early'}
            if (!$line.StartsWith('data: ')) {continue}
            foreach ($row in ($line.Substring(6) | ConvertFrom-Json)) {
                if (!$row.world -or $row.pid -notin $games.Id) {continue}
                if ($row.pid -ne $row.world.pid) {throw 'Session mismatch'}
                $key="$i/$($row.key)"
                if ($last[$key] -ne $row.world.frame) {
                    $last[$key]=$row.world.frame
                    $seen[$key]+=1
                }
            }
        }
        if ($warm -and $clock.Elapsed.TotalSeconds-$a.time -ge 8) {
            $a=Read-ObserverUsage
            $seen=@{}
            $warm=$false
        }
    } while ($warm -or $clock.Elapsed.TotalSeconds-$a.time -lt 12)
    if ($seen.Count -ne 2*$games.Count -or ($seen.Values | Measure-Object -Minimum).Minimum -lt 12) {
        throw 'Missing or stalled stream. Each running game needs the observer plugin.'
    }
    Write-ObserverInterval $a dualStream $seen.Values
    foreach ($reader in $readers) { $reader.Dispose() }
    $readers=@()
    $client.Dispose()
    Start-Sleep -Seconds 3
    $a=Read-ObserverUsage
    Start-Sleep -Seconds 8
    Write-ObserverInterval $a after
} finally {
    foreach ($reader in $readers) { $reader.Dispose() }
    $client.Dispose()
    $timeout.Dispose()
    if (!$server.HasExited -and $server.Path -eq $exe) {
        Stop-Process -InputObject $server
        $null=$server.WaitForExit(3000)
    }
    $server.Dispose()
}
