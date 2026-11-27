using System.IO;
using System.Text.Json;

namespace NetDuck.Services;

public sealed class AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public bool AutoStart { get; set; }
    public bool AlwaysOnTop { get; set; } = true;
    public bool AutoHide { get; set; } = true;
    public bool EnableBottomDock { get; set; } = true;
    public bool TrayOnly { get; set; }
    public int BarLength { get; set; } = 220;
    public bool ResetTotalsOnRestart { get; set; }
    public string Theme { get; set; } = "midnight";
    public bool IsDocked { get; set; } = true;
    public string DockEdge { get; set; } = "right";
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double WindowWidth { get; set; } = 420;
    public double ExpandedHeight { get; set; } = 600;

    public static string FolderPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NetDuck");

    public static string SettingsPath => Path.Combine(FolderPath, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();
            }
        }
        catch
        {
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(FolderPath);
            var temporaryPath = SettingsPath + ".tmp";
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(temporaryPath, SettingsPath, true);
        }
        catch
        {
        }
    }
}
