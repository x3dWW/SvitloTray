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

    /// <summary>"system", "light" або "dark".</summary>
    public static string Mode { get; set; } = "system";

    public static void Apply()
    {
        IsLight = Mode switch { "light" => true, "dark" => false, _ => AppsLight };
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
        // Палітра: темна — графітово-синя, світла — біла з темно-синім
        Set("TextPrimary", l ? "#FF1A1C24" : "#FFFFFFFF");
        Set("TextSecondary", l ? "#FF5F6370" : "#FFB4B6C0");
        Set("TextTertiary", l ? "#FF8A8E99" : "#FF7E8190");
        Set("CardBg", l ? "#FFFFFFFF" : "#FF2A2B36");
        Set("CardStroke", l ? "#FFE4E5EB" : "#FF34353F");
        Set("Track", l ? "#FFEDEFF4" : "#FF34353F");
        Set("Outage", l ? "#FFC42B1C" : "#FFFF8A80");             // текст помилок
        Set("Possible", l ? "#FFCDD0D8" : "#FF454653");
        Set("Ok", l ? "#FF1A7FF0" : "#FF4DA3FF");
        Set("OkSoft", l ? "#1F1A7FF0" : "#2E4DA3FF");
        // Віджет: світло є / немає світла
        Set("PowerOn", l ? "#FFE8ECF3" : "#FF1A4470");
        Set("PowerOnStroke", l ? "#FFD5DAE4" : "#FF1A4470");
        Set("PowerOff", l ? "#FF1B2A47" : "#FF0E0F14");
        Set("PowerOffSoft", l ? "#FF1B2A47" : "#FF0E0F14");     // фон інтервалів
        Set("ChipText", "#FFFFFFFF");
        Set("StatusOnBg", l ? "#FFE8ECF3" : "#FF173A5F");
        Set("StatusOnFg", l ? "#FF1B2A47" : "#FFFFFFFF");
        Set("StatusOffBg", l ? "#FF1B2A47" : "#FF0E0F14");
        Set("StatusOffFg", "#FFFFFFFF");
        Set("NowMarker", l ? "#FF1A7FF0" : "#FF2F8CFF");
        Set("Neutral", l ? "#FF8A8E99" : "#FF7E8190");
        Set("NeutralSoft", l ? "#FFEDEFF4" : "#FF34353F");
        Set("FlyoutSolid", l ? "#FFF2F2F5" : "#FF1F2029");
        Set("FlyoutTint", l ? "#FFF2F2F5" : "#FF1F2029");
        Set("WindowBg", l ? "#FFF2F2F5" : "#FF1F2029");
        Set("Hover", l ? "#0F000000" : "#14FFFFFF");
        Set("Pressed", l ? "#08000000" : "#0AFFFFFF");
        Set("Accent", l ? "#FF1A7FF0" : "#FF4DA3FF");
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
