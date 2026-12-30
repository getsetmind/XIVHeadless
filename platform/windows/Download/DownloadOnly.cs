// SPDX-License-Identifier: GPL-3.0-only
// Built inside the pinned XIVLauncher.Common checkout for first-time setup only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using XIVLauncher.Common.Game.Patch.PatchList;
using XIVLauncher.Common.Util;

namespace XIVLauncher.Common.Game.Patch;

public sealed record StoredPatch(int Expansion, string Path, string Version, long Length, long BlockSize, string[] Hashes);

public partial class PatchManager
{
    public static bool InSetupFolder(DirectoryInfo? game, DirectoryInfo? patches)
    {
        var root = Environment.GetEnvironmentVariable("XIVHEADLESS_SETUP_WORK");
        return !string.IsNullOrEmpty(root) &&
            string.Equals(game?.FullName, Path.Combine(root, "Client"), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(patches?.FullName, Path.Combine(root, "Patches"), StringComparison.OrdinalIgnoreCase);
    }

    public static bool VerifyStoredPatch(StoredPatch record, FileInfo file) =>
        record.BlockSize is > 0 and <= 64 * 1024 * 1024 && record.Length > 0 &&
        CheckPatchValidity(new PatchListEntry
        {
            HashType = "sha1", Length = record.Length, VersionId = record.Version,
            HashBlockSize = record.BlockSize, Hashes = record.Hashes
        }, file) == HashCheckResult.Pass;

    // Keep the upstream download queue and integrity checks. Only boot is
    // installed conventionally. Nothing from the login request is serialized.
    private async Task<bool> SaveGamePatches()
    {
        var records = new List<StoredPatch>();
        long needed = 0;
        foreach (var download in Downloads)
        {
            var patch = download.Patch;
            var relative = patch.GetFilePath();
            if (patch.HashType != "sha1" || !relative.StartsWith(@"game\", StringComparison.OrdinalIgnoreCase)
                || !relative.EndsWith(".patch", StringComparison.OrdinalIgnoreCase)
                || relative.Split('\\').Any(x => x is "." or ".." or "" || x.Contains(':')))
                throw new InvalidDataException("Unexpected game patch.");
            var cached = GetPatchFile(patch);
            needed += Math.Max(0, patch.Length - (cached.Exists ? cached.Length : 0));
            records.Add(new((int)patch.GetRepo() - (int)Repository.Ffxiv, relative,
                patch.VersionId, patch.Length, patch.HashBlockSize, patch.Hashes));
        }
        var free = PlatformHelpers.GetDiskFreeSpace(patchStore);
        if (free < needed)
            throw new NotEnoughSpaceException(NotEnoughSpaceException.SpaceKind.AllPatches, needed, free);
        await acquisition.StartIfNeededAsync(speedLimitBps).ConfigureAwait(false);
        await Task.Run(() => RunQueue(RunDownloadQueue), _cancelTokenSource.Token).ConfigureAwait(false);
        while (!IsCancelling)
        {
            lock (downloadFinalizationLock)
            {
                CurrentInstallIndex = Downloads.Count(x => x.State == PatchState.Downloaded);
                if (CurrentInstallIndex == Downloads.Count) break;
            }
            await Task.Delay(200, _cancelTokenSource.Token).ConfigureAwait(false);
        }
        if (IsCancelling || records.Count == 0) return false;
        var file = Path.Combine(patchStore.Parent!.FullName, "patches.json");
        var draft = file + "." + Guid.NewGuid().ToString("N");
        using (var stream = new FileStream(draft, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            JsonSerializer.Serialize(stream, records);
        File.Move(draft, file);
        return true;
    }
}
