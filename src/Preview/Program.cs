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
            using var view = map.CreateViewAccessor(0, 64 + 3840 * 2160 * 4);
            ApplicationConfiguration.Initialize();
            using var form = new Form { Text = Language.Text("XIVHeadless | 1/5 • 接続中", "XIVHeadless | 1/5 • Connecting", "XIVHeadless | 1/5 • 正在连接"), ClientSize = new Size(960, 540) };
            using var picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black };
            form.Controls.Add(picture);
            using var timer = new System.Windows.Forms.Timer { Interval = 40 };
            var last = view.ReadInt32(8);
            byte[] buffer = [];
            long renewed = 0, received = Environment.TickCount64;
            // A minimized viewer must not keep the software renderer busy.
            form.Resize += (_, _) =>
            {
                if (form.WindowState != FormWindowState.Minimized) return;
                view.Write(0, 0L);
                renewed = 0;
                picture.Image?.Dispose();
                picture.Image = null;
                buffer = [];
            };
            timer.Tick += (_, _) =>
            {
                long now = Environment.TickCount64;
                if (game.HasExited) { form.Close(); return; }
                if (form.WindowState == FormWindowState.Minimized) return;
                if (now - renewed >= 300 || renewed == 0)
                {
                    view.Write(0, now + 2000);
                    renewed = now;
                }
                if (now - received > 5000) form.Text = Language.Text("XIVHeadless | フレーム待機中", "XIVHeadless | Waiting for frames", "XIVHeadless | 等待画面");
                var sequence = view.ReadInt32(8);
                if ((sequence & 1) != 0 || sequence == last) return;
                Thread.MemoryBarrier();
                int w = view.ReadInt32(12), h = view.ReadInt32(16);
                if (w is < 1 or > 3840 || h is < 1 or > 2160) return;
                int bytes = w * h * 4;
                if (buffer.Length != bytes) buffer = new byte[bytes];
                view.ReadArray(64, buffer, 0, bytes);
                Thread.MemoryBarrier();
                if (view.ReadInt32(8) != sequence) return;
                if (picture.Image is not Bitmap image || image.Width != w || image.Height != h)
                {
                    image = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                    picture.Image?.Dispose();
                    picture.Image = image;
                }
                var pixels = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, image.PixelFormat);
                try { Marshal.Copy(buffer, 0, pixels.Scan0, bytes); }
                finally { image.UnlockBits(pixels); }
                last = sequence;
                received = now;
                picture.Invalidate();
                form.Text = Language.Text("XIVHeadless | 1/5 • 閉じるとヘッドレスに戻ります", "XIVHeadless | 1/5 • Close to resume headless mode", "XIVHeadless | 1/5 • 关闭预览后停止渲染");
            };
            timer.Start();
            try { Application.Run(form); }
            finally { view.Write(0, 0L); picture.Image?.Dispose(); }
            return 0;
        }
        catch (FileNotFoundException)
        {
            Console.Error.WriteLine(Language.Text("切替モードでゲームを起動し、初期化後にもう一度実行してください。", "Launch the game in Switchable mode and try again once it has initialized.", "请先以可切换模式启动游戏，等待初始化完成后重试。"));
            return 1;
        }
    }
}
