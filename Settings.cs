using System;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace SvitloTray;

public sealed class AppSettings
{
    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SvitloTray");
    static string FilePath => Path.Combine(Dir, "settings.json");

    /// <summary>"address" або "manual".</summary>
    public string Mode { get; set; } = "address";
    public string? Group { get; set; }
    public int? StreetId { get; set; }
    public string? StreetName { get; set; }
    public int? HouseId { get; set; }
    public string? HouseName { get; set; }
    public bool Notify { get; set; } = true;
    public int NotifyMinutes { get; set; } = 15;
    /// <summary>Тема віджета: "system", "light" або "dark".</summary>
    public string Theme { get; set; } = "system";

    public string? AddressText =>
        Mode == "address" && !string.IsNullOrEmpty(StreetName)
            ? (string.IsNullOrEmpty(HouseName) ? StreetName : $"{StreetName}, {HouseName}")
            : null;

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}

public static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "SvitloTray";

    public static bool IsEnabled
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(Name) is string;
        }
    }

    public static void Set(bool enabled)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) k.SetValue(Name, $"\"{Environment.ProcessPath}\"");
        else k.DeleteValue(Name, false);
    }
}
