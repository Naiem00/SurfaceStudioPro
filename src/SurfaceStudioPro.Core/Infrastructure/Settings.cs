using System.Text.Json;

namespace SurfaceStudioPro.Core.Infrastructure;

public sealed class ShortcutSetting
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string? AppPath { get; set; }
    public string? Protocol { get; set; }
    public bool PreferApp { get; set; }
    public bool IsLocal { get; set; }
}

public sealed class AppSettings
{
    public string Language { get; set; } = "auto";      // auto | en | ja
    public string Theme { get; set; } = "dark";         // dark | light | system
    public string PreferredBrowser { get; set; } = "default"; // default | edge | chrome | firefox | brave
    public bool IncludeBrowserCache { get; set; }
    public bool AdjustBrightnessInBatterySaver { get; set; }
    public int BatterySaverBrightness { get; set; } = 40;
    public List<ShortcutSetting> Shortcuts { get; set; } = new();
}

public sealed class SettingsService
{
    private readonly string _file;
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };
    public AppSettings Current { get; private set; } = new();

    public SettingsService(AppPaths paths) { _file = paths.SettingsFile; Load(); }

    public void Load()
    {
        try
        {
            if (File.Exists(_file))
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_file)) ?? new AppSettings();
        }
        catch { Current = new AppSettings(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(Current, Opts));
        }
        catch { }
    }
}
