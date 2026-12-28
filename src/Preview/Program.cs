using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;

namespace XIVHeadless.Preview;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length != 1 || !int.TryParse(args[0], out var pid)) return 2;
        using var game = Process.GetProcessById(pid);
        using var single = new Mutex(true, $@"Local\XIVHeadless-Viewer-{pid}", out var created);
        if (!created) return 0;
        try
        {
            using var map = MemoryMappedFile.OpenExisting($@"Local\XIVHeadless-Preview-{pid}");
            using var frames = new FrameReader(map);
            ApplicationConfiguration.Initialize();
            using var form = new Form { Text = Language.Text("XIVHeadless | 1/5 • 接続中", "XIVHeadless | 1/5 • Connecting", "XIVHeadless | 1/5 • 正在连接"), ClientSize = new Size(960, 540) };
            using var picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black };
            form.Controls.Add(picture);
            using var timer = new System.Windows.Forms.Timer { Interval = 40 };
            long renewed = 0, received = Environment.TickCount64;
            // A minimized viewer must not keep the software renderer busy.
            form.Resize += (_, _) =>
            {
                if (form.WindowState != FormWindowState.Minimized) return;
                frames.Stop();
                renewed = 0;
                picture.Image?.Dispose();
                picture.Image = null;
            };
            timer.Tick += (_, _) =>
            {
                long now = Environment.TickCount64;
                if (game.HasExited) { form.Close(); return; }
                if (form.WindowState == FormWindowState.Minimized) return;
                if (now - renewed >= 300 || renewed == 0)
                {
                    frames.Request();
                    renewed = now;
                }
                if (now - received > 5000) form.Text = Language.Text("XIVHeadless | フレーム待機中", "XIVHeadless | Waiting for frames", "XIVHeadless | 等待画面");
                if (!frames.TryRead(out var w, out var h)) return;
                if (picture.Image is not Bitmap image || image.Width != w || image.Height != h)
                {
                    image = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                    picture.Image?.Dispose();
                    picture.Image = image;
                }
                var pixels = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, image.PixelFormat);
                try { Marshal.Copy(frames.Buffer, 0, pixels.Scan0, frames.Buffer.Length); }
                finally { image.UnlockBits(pixels); }
                received = now;
                picture.Invalidate();
                form.Text = Language.Text("XIVHeadless | 1/5 • 閉じるとヘッドレスに戻ります", "XIVHeadless | 1/5 • Close to resume headless mode", "XIVHeadless | 1/5 • 关闭预览后停止渲染");
            };
            timer.Start();
            try { Application.Run(form); }
            finally { picture.Image?.Dispose(); }
            return 0;
        }
        catch (FileNotFoundException)
        {
            Console.Error.WriteLine(Language.Text("切替モードでゲームを起動し、初期化後にもう一度実行してください。", "Launch the game in Switchable mode and try again once it has initialized.", "请先以可切换模式启动游戏，等待初始化完成后重试。"));
            return 1;
        }
    }
}
