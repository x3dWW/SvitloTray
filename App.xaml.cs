using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace SvitloTray;

public partial class App : Application
{
    Mutex? _mutex;
    TrayController? _tray;
    public static bool Snapshot;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _mutex = new Mutex(true, "SvitloTray.SingleInstance.7f3c", out bool created);
        if (!created) { Shutdown(); return; }

        Snapshot = e.Args.Contains("--snapshot");
        var settings = AppSettings.Load();
        int t = Array.IndexOf(e.Args, "--theme");   // лише для службових скриншотів, не зберігається
        Theme.Mode = t >= 0 && t + 1 < e.Args.Length ? e.Args[t + 1] : settings.Theme;
        Theme.Apply();
        _tray = new TrayController(settings);

        int j = Array.IndexOf(e.Args, "--snapshot-settings");
        if (j >= 0 && j + 1 < e.Args.Length)
        {
            Snapshot = true;
            _tray.OpenSettings();
            await Task.Delay(800);
            var sw = Windows.OfType<SettingsWindow>().First();
            sw.StreetBox.Text = "Хрещ";
            await Task.Delay(2500);
            Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(sw).Handle, out var sr);
            var srect = Rectangle.FromLTRB(sr.Left, sr.Top, sr.Right, sr.Bottom);
            using var sb = new Bitmap(srect.Width, srect.Height);
            using (var g = Graphics.FromImage(sb)) g.CopyFromScreen(srect.Location, System.Drawing.Point.Empty, srect.Size);
            sb.Save(e.Args[j + 1], ImageFormat.Png);
            Shutdown();
            return;
        }

        // Службовий режим для скриншотів: SvitloTray.exe --snapshot out.png
        int i = Array.IndexOf(e.Args, "--snapshot");
        if (i >= 0 && i + 1 < e.Args.Length)
        {
            await _tray.RefreshAsync();
            var wa = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
            _tray.ShowFlyout(true, new System.Drawing.Point(wa.Right - 60, wa.Bottom + 10));
            await Task.Delay(1500);
            var fw = Windows.OfType<FlyoutWindow>().First();
            Native.GetWindowRect(fw.Handle, out var r);
            int pad = 24;
            var rect = Rectangle.FromLTRB(r.Left - pad, r.Top - pad, Math.Min(wa.Right, r.Right + pad), Math.Min(wa.Bottom + 48, r.Bottom + pad + 48));
            using var bmp = new Bitmap(rect.Width, rect.Height);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(rect.Location, System.Drawing.Point.Empty, rect.Size);
            bmp.Save(e.Args[i + 1], ImageFormat.Png);
            Shutdown();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        base.OnExit(e);
    }
}

