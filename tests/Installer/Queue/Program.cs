// SPDX-License-Identifier: GPL-3.0-only
// Exercise the setup-only queue with synthetic files and an in-memory transfer.
using System.Text.Json;
using XIVLauncher.Common;
using XIVLauncher.Common.Game.Patch;
using XIVLauncher.Common.Game.Patch.Acquisition;
using XIVLauncher.Common.Game.Patch.PatchList;

var work = Path.GetFullPath(args.Single());
var manifest = Path.Combine(work, "patches.json");
var raw = File.ReadAllText(manifest);
var records = JsonSerializer.Deserialize<StoredPatch[]>(raw)!;
var entries = records.Select(p => new PatchListEntry
{
    VersionId = p.Version, Length = p.Length, HashBlockSize = p.BlockSize, Hashes = p.Hashes,
    HashType = "sha1", Url = "https://fixture.invalid/" + p.Path.Replace('\\', '/')
});
var game = new DirectoryInfo(Path.Combine(work, "Client"));
var cache = new DirectoryInfo(Path.Combine(work, "Patches"));
Environment.SetEnvironmentVariable("XIVHEADLESS_SETUP_WORK", work);
if (!PatchManager.InSetupFolder(game, cache) || PatchManager.InSetupFolder(cache, game))
    throw new InvalidDataException("Wrong download workspace.");
var acquisition = new Offline();
var boot = new PatchListEntry
{
    Url = "https://fixture.invalid/boot/fixture/D2026.12.01.0000.0000.patch",
    VersionId = "2026.12.01.0000.0000", HashType = ""
};
boot.Length = new FileInfo(Path.Combine(cache.FullName, boot.GetFilePath())).Length;
using (var installer = new PatchInstaller(game, keepPatches: true))
{
    var init = new PatchManager(acquisition, 0, Repository.Boot, [boot], game, cache, installer, null!, null!);
    if (!await init.PatchAsync().WaitAsync(TimeSpan.FromSeconds(30)) || acquisition.Requested ||
        File.ReadAllText(Path.Combine(game.FullName, "boot", "bootstrap.dat")) != "test boot" ||
        Repository.Boot.GetVer(game) != boot.VersionId)
        throw new InvalidOperationException("Boot provisioning failed.");
}
Console.WriteLine("Boot installer verified against the synthetic boot update.");
// Exercise a partial cache through the same completion event used by the
// launcher. Fail once with bad bytes, then retry only the missing patch.
PatchManager NewQueue(IPatchAcquisition source) =>
    new(source, 0, Repository.Ffxiv, entries, game, cache, null!, null!, null!);
var rel = @"game\4e9a232b\D2026.12.02.0000.0000.patch";
var missing = Path.Combine(cache.FullName, rel);
var original = File.ReadAllBytes(missing);
File.Move(manifest, manifest + ".expected");
try
{
    var payload = (byte[])original.Clone();
    payload[^1] ^= 1;
    File.Move(missing, missing + ".original");
    try
    {
        var bad = new Offline(missing, payload);
        var failed = NewQueue(bad);
        if (await failed.PatchAsync().WaitAsync(TimeSpan.FromSeconds(20)) || !bad.Requested || File.Exists(manifest))
            throw new InvalidDataException("A bad transfer did not stop the queue.");
        var retry = new Offline(missing, original);
        var queue = NewQueue(retry);
        if (!await queue.PatchAsync().WaitAsync(TimeSpan.FromSeconds(20)) || !retry.Requested ||
            !queue.DownloadsDone || queue.CurrentInstallIndex != records.Length ||
            !File.ReadAllBytes(missing).AsSpan().SequenceEqual(original))
            throw new InvalidOperationException("Retry after a bad transfer failed.");
        File.Delete(manifest);
    }
    finally { File.Move(missing + ".original", missing, overwrite: true); }
    Console.WriteLine("Partial cache, invalid transfer and offline retry passed.");
    var queueFromCache = NewQueue(acquisition);
    if (!await queueFromCache.PatchAsync().WaitAsync(TimeSpan.FromSeconds(20)) || !queueFromCache.DownloadsDone ||
        acquisition.Requested || queueFromCache.CurrentInstallIndex != records.Length)
        throw new InvalidOperationException("Cache was not accepted.");
    var actual = File.ReadAllText(manifest);
    if (actual.Contains("fixture.invalid") || JsonSerializer.Serialize(records) != actual)
        throw new InvalidDataException("Patch order or stored metadata changed.");
    if (Directory.EnumerateFileSystemEntries(Path.Combine(game.FullName, "game")).Any())
        throw new InvalidDataException("Game files were installed during acquisition.");
}
finally
{
    if (!File.Exists(manifest)) File.Move(manifest + ".expected", manifest);
    else File.Delete(manifest + ".expected");
}
Console.WriteLine("Offline launcher queue, workspace binding and manifest checks passed.");

internal sealed class Offline(string? path = null, byte[]? bytes = null) : IPatchAcquisition
{
    public bool Requested { get; private set; }
    public Task StartIfNeededAsync(long speedLimitBps) => Task.CompletedTask;
    public Task SetGlobalSpeedLimitAsync(long speedLimitBps) => Task.CompletedTask;
    public PatchAcquisitionTask MakeTask(string url, FileInfo outFile)
    {
        if (path != outFile.FullName || bytes == null || Requested)
            throw new InvalidOperationException("Unexpected transfer request.");
        Requested = true;
        return new Transfer(path, bytes);
    }

    private sealed class Transfer(string path, byte[] bytes) : PatchAcquisitionTask
    {
        public override Task CancelAsync() => Task.CompletedTask;

        public override async Task StartAsync()
        {
            await File.WriteAllBytesAsync(path, bytes);
            OnComplete(AcquisitionResult.Success);
        }
    }
}
