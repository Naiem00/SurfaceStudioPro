namespace SurfaceStudioPro.Core.Infrastructure;

public sealed class AppPaths
{
    public AppPaths(string root) { Root = root; }
    public static AppPaths Default => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SurfaceStudioPro"));

    public string Root { get; }
    public string SettingsFile => Path.Combine(Root, "settings.json");
    public string AuditLogFile => Path.Combine(Root, "audit.log");
    public string BackupDir => Path.Combine(Root, "backups");
    public string HistoryFile => Path.Combine(Root, "battery-history.json");
    public string TrendFile => Path.Combine(Root, "battery-trend.json");
    public string ReportDir => Path.Combine(Root, "reports");

    public void Ensure()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(BackupDir);
        Directory.CreateDirectory(ReportDir);
    }
}
