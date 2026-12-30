// SPDX-License-Identifier: GPL-3.0-only
using XIVHeadless.Compact;

try
{
    switch (args)
    {
        case ["prepare", var game]:
            using (var files = new PatchFiles(game)) await files.Prepare();
            break;
        case ["build" or "resume", var source, var trial]:
            using (var files = new PatchFiles(source))
            {
                files.OpenPrepared();
                CompactCopy.Build(files, trial, 64, resume: args[0] == "resume");
            }
            break;
        default:
            Console.Error.WriteLine("Expected prepare <game> or build|resume <game> <trial>.");
            return 2;
    }
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
