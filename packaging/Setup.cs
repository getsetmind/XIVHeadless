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
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        bool test = args.Length == 1 && args[0] == "--test";
        try
        {
            using (var mutex = new Mutex(false, @"Local\XIVHeadlessSetup"))
            {
                if (!mutex.WaitOne(0)) throw new Exception(Language.Text("セットアップがすでに起動しています。", "Setup is already running.", "安装程序已在运行。"));
                var root = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "XIVHeadless", "Desktop");
                if (test) root = Path.Combine(Path.GetTempPath(), "XH setup " + Guid.NewGuid());
                Console.WriteLine(Language.Text("インストール先  ", "Install location  ", "安装位置  ") + root);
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
                start.EnvironmentVariables["XIVHEADLESS_LANGUAGE"] = Language.Code;
                try
                {
                    using (var p = Process.Start(start))
                    {
                        p.WaitForExit();
                        if (p.ExitCode != 0) throw new Exception(Language.Text("インストールを完了できませんでした。", "Setup could not finish.", "安装未完成。"));
                    }
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    throw new Exception(Language.Text("PowerShell 7 が必要です。Microsoft Store で PowerShell をインストールしてから再実行してください。", "Install PowerShell 7 from Microsoft Store and run setup again.", "请从 Microsoft Store 安装 PowerShell 7 后重试。"));
                }
                File.Delete(Path.Combine(stage, "Install.ps1"));
                Directory.Delete(stage, false);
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
