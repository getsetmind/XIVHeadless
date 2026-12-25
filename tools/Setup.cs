using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;

class Setup
{
    static int Main(string[] args)
    {
        bool test = args.Length == 1 && args[0] == "--test";
        try
        {
            using (var mutex = new Mutex(false, @"Local\XIVHeadlessSetup"))
            {
                if (!mutex.WaitOne(0)) throw new Exception("セットアップがすでに起動しています。");
                var root = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "XIVHeadless", "Desktop");
                if (test) root = Path.Combine(Path.GetTempPath(), "XH setup " + Guid.NewGuid());
                Console.WriteLine("インストール先  " + root);
                var stage = Path.Combine(root, "Setup-" + Guid.NewGuid());
                Directory.CreateDirectory(stage);
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload"))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                    zip.ExtractToDirectory(stage);
                var start = new ProcessStartInfo {
                    FileName = "pwsh.exe", UseShellExecute = false,
                    WorkingDirectory = stage,
                    Arguments = "-NoLogo -NoProfile -File \"Install.ps1\"" + (test ? " -TestOnly" : "")
                };
                try
                {
                    using (var p = Process.Start(start))
                    {
                        p.WaitForExit();
                        if (p.ExitCode != 0) throw new Exception("インストールを完了できませんでした。");
                    }
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    throw new Exception("PowerShell 7 が必要です。Microsoft Store で PowerShell をインストールしてから再実行してください。");
                }
                File.Delete(Path.Combine(stage, "Install.ps1"));
                Directory.Delete(stage, false);
                Console.WriteLine("セットアップが完了しました。");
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
                Console.WriteLine("Enter で閉じます。");
                Console.ReadLine();
            }
        }
    }
}
