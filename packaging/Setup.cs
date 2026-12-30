using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

class Setup
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool CreateHardLink(string name, string existing, IntPtr reserved);

    static void Extract(ZipArchive zip, string stage)
    {
        // Extended Win32 paths require backslashes. Check each component
        // before combining it with an extended path, which skips normalization.
        foreach (var file in zip.Entries)
        {
            var target = stage;
            foreach (var part in file.FullName.Split('/'))
            {
                if (part.Length == 0 || part == "." || part == ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new InvalidDataException("Invalid setup file name.");
                target = Path.Combine(target, part);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            file.ExtractToFile(target);
        }
    }

    static void RestoreRuntimeFiles(string stage)
    {
        var root = Path.Combine(stage, "App", "artifacts", "SurfaceTrial");
        foreach (var line in File.ReadAllLines(Path.Combine(stage, "runtime-files.txt")))
        {
            var parts = line.Split('/');
            if (parts.Length != 2 || (parts[0] != "Preview" && parts[0] != "Compact") ||
                !parts[1].EndsWith(".dll", StringComparison.Ordinal) || parts[1].IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Invalid runtime file reference.");
            var original = Path.Combine(root, "Observer", parts[1]);
            var target = Path.Combine(root, parts[0], parts[1]);
            if (!CreateHardLink(target, original, IntPtr.Zero)) File.Copy(original, target);
        }
    }

    // The scratch directory only holds files extracted or built by setup.
    // The profile, game, and resumable patch cache all live outside it.
    static void DeleteStage(DirectoryInfo folder)
    {
        if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Unexpected link in setup folder.");
        foreach (var item in folder.GetFileSystemInfos())
        {
            var sub = item as DirectoryInfo;
            if (sub != null) DeleteStage(sub);
            else item.Delete();
        }
        folder.Delete();
    }

    static int Main(string[] args)
    {
        // csc.exe targets the older .NET Framework defaults. A nested
        // installation folder can exceed MAX_PATH during extraction.
        AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
        AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        bool test = args.Length > 0 && args[0] == "--test";
        try
        {
            if ((args.Length != 0 && !test) || args.Length > 3 ||
                (args.Length == 3 && args[2] != "Shared" && args[2] != "Compact"))
                throw new ArgumentException("Usage: XIVHeadless-Setup.exe [--test [GAME_FOLDER [Shared|Compact]]]");
            string game = args.Length >= 2 ? Path.GetFullPath(args[1]).TrimEnd('\\', '/') : null;
            if (game != null && (!Directory.Exists(game) || game.IndexOf('"') >= 0))
                throw new ArgumentException("Invalid test game folder.");
            using (var mutex = new Mutex(false, @"Local\XIVHeadlessSetup"))
            {
                if (!mutex.WaitOne(0)) throw new Exception(Language.Text("セットアップがすでに起動しています。", "Setup is already running.", "安装程序已在运行。"));
                var root = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "XIVHeadless", "Desktop");
                if (test) root = Path.Combine(Path.GetTempPath(), "XH setup " + Guid.NewGuid());
                Console.WriteLine(Language.Text("インストール先  ", "Install location  ", "安装位置  ") + root);
                var stage = Path.GetFullPath(Path.Combine(root, "Setup-" + Guid.NewGuid()));
                if (Directory.Exists(stage) || !String.Equals(Path.GetDirectoryName(stage), Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Unexpected setup directory.");
                var ioPath = stage.StartsWith(@"\\", StringComparison.Ordinal)
                    ? @"\\?\UNC\" + stage.Substring(2) : @"\\?\" + stage;
                Directory.CreateDirectory(ioPath);
                var start = new ProcessStartInfo {
                    FileName = "pwsh.exe", UseShellExecute = false,
                    WorkingDirectory = stage,
                    Arguments = "-NoLogo -NoProfile -STA -File \"Install.ps1\"" + (test ? " -TestOnly" : "")
                };
                if (game != null) start.Arguments += " -GameRoot \"" + game + "\"";
                if (args.Length == 3) start.Arguments += " -DataMode " + args[2];
                start.EnvironmentVariables["XIVHEADLESS_LANGUAGE"] = Language.Code;
                try
                {
                    using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload"))
                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                        Extract(zip, ioPath);
                    RestoreRuntimeFiles(ioPath);
                    using (var p = Process.Start(start))
                    {
                        p.WaitForExit();
                        if (p.ExitCode == 2) {
                            Console.WriteLine(Language.Text("キャンセルしました。", "Setup canceled.", "已取消安装。"));
                            return 2;
                        }
                        if (p.ExitCode != 0) throw new Exception(Language.Text("インストールを完了できませんでした。", "Setup could not finish.", "安装未完成。"));
                    }
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    throw new Exception(Language.Text("PowerShell 7 が必要です。Microsoft Store で PowerShell をインストールしてから再実行してください。", "Install PowerShell 7 from Microsoft Store and run setup again.", "请从 Microsoft Store 安装 PowerShell 7 后重试。"));
                }
                finally
                {
                    try { DeleteStage(new DirectoryInfo(ioPath)); }
                    catch (Exception error) { Console.Error.WriteLine(error.Message + " " + stage); }
                }
                Console.WriteLine(Language.Text("セットアップが完了しました。", "Setup complete.", "安装完成。"));
            }
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
        finally
        {
            if (!test && !Console.IsInputRedirected) {
                Console.WriteLine(Language.Text("Enter で閉じます。", "Press Enter to close.", "按 Enter 键关闭。"));
                Console.ReadLine();
            }
        }
    }
}
