using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace SvitloTray;

public static class Theme
{
    public static bool IsLight { get; private set; }

    static int ReadPersonalize(string name, int fallback)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue(name) is int v ? v : fallback;
        }
        catch { return fallback; }
    }

    public static bool AppsLight => ReadPersonalize("AppsUseLightTheme", 1) == 1;
    public static bool TaskbarLight => ReadPersonalize("SystemUsesLightTheme", 0) == 1;

    public static void Apply()
    {
        IsLight = AppsLight;
        var res = Application.Current.Resources;
        res.MergedDictionaries.Clear();
        try
        {
            res.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.{(IsLight ? "Light" : "Dark")}.xaml")
            });
        }
        catch { /* без Fluent — стандартні контроли */ }

        bool l = IsLight;
        Set("TextPrimary", l ? "#E4000000" : "#FFFFFFFF");
        Set("TextSecondary", l ? "#9E000000" : "#C5FFFFFF");
        Set("TextTertiary", l ? "#72000000" : "#87FFFFFF");
        Set("CardBg", l ? "#B3FFFFFF" : "#0DFFFFFF");
        Set("CardStroke", l ? "#0F000000" : "#12FFFFFF");
        Set("Track", l ? "#12000000" : "#17FFFFFF");
        Set("Outage", l ? "#E0592A" : "#F7894F");
        Set("OutageSoft", l ? "#22E0592A" : "#33F7894F");
        Set("Possible", l ? "#9D5D00" : "#FCE100");
        Set("Ok", l ? "#0F7B0F" : "#6CCB5F");
        Set("OkSoft", l ? "#220F7B0F" : "#296CCB5F");
        Set("Neutral", l ? "#72000000" : "#87FFFFFF");
        Set("NeutralSoft", l ? "#0F000000" : "#14FFFFFF");
        Set("FlyoutSolid", l ? "#FFF9F9F9" : "#FF2C2C2C");
        Set("FlyoutTint", l ? "#80F3F3F3" : "#70202020");
        Set("WindowBg", l ? "#FFF3F3F3" : "#FF202020");
        Set("Hover", l ? "#0A000000" : "#0FFFFFFF");
        Set("Pressed", l ? "#06000000" : "#0AFFFFFF");
        Set("Accent", AccentHex(l));
        Set("OnAccent", l ? "#FFFFFFFF" : "#FF000000");
    }

    static string AccentHex(bool light)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");
            if (k?.GetValue("AccentPalette") is byte[] p && p.Length >= 32)
            {
                // палітра: 8 кольорів по 4 байти; Light1 (індекс 1) для темної теми, Dark1 (індекс 4) для світлої
                int i = light ? 4 : 1;
                return $"#FF{p[i * 4]:X2}{p[i * 4 + 1]:X2}{p[i * 4 + 2]:X2}";
            }
        }
        catch { }
        return light ? "#FF005FB8" : "#FF60CDFF";
    }

    static void Set(string key, string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        Application.Current.Resources[key] = b;
    }

    public static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
    public static Color Color(string key) => ((SolidColorBrush)Application.Current.Resources[key]).Color;

    /// <summary>Темний заголовок, заокруглені кути та (опційно) acrylic/mica-фон Windows 11.</summary>
    public static bool StyleWindow(Window w, int backdrop)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return false;
        int dark = IsLight ? 0 : 1;
        Native.DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
        int corner = 2;
        Native.DwmSetWindowAttribute(hwnd, 33, ref corner, 4);
        if (backdrop <= 0 || Environment.OSVersion.Version.Build < 22621) return false;

        var src = HwndSource.FromHwnd(hwnd);
        if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
        var m = new Native.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        Native.DwmExtendFrameIntoClientArea(hwnd, ref m);
        return Native.DwmSetWindowAttribute(hwnd, 38, ref backdrop, 4) == 0;
    }
}

public static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct MARGINS { public int Left, Right, Top, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd, int idx);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hwnd, int idx, int value);

    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
}
