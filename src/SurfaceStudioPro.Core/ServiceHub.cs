using SurfaceStudioPro.Core.Battery;
using SurfaceStudioPro.Core.Boost;
using SurfaceStudioPro.Core.Diagnostics;
using SurfaceStudioPro.Core.Entertainment;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Monitoring;
using SurfaceStudioPro.Core.Profiles;
using SurfaceStudioPro.Core.Startup;
using SurfaceStudioPro.Core.Storage;

namespace SurfaceStudioPro.Core;

/// <summary>Composition root shared by the WPF app and the headless self-test.</summary>
public sealed class ServiceHub
{
    public AppPaths Paths { get; }
    public AuditLog Audit { get; }
    public SettingsService Settings { get; }
    public SystemMonitor Monitor { get; } = new();
    public BatteryService Battery { get; }
    public BatteryHistoryStore BatteryHistory { get; }
    public BatteryTrendStore BatteryTrend { get; }
    public RuntimeEstimator Runtime { get; } = new();
    public StartupService Startup { get; } = new();
    public StorageService Storage { get; }
    public BackupStore Backups { get; }
    public BoostEngine Boost { get; }
    public ProfileService Profiles { get; }
    public EntertainmentService Entertainment { get; }
    public DiagnosticsService Diagnostics { get; } = new();
    public IBrightnessService Brightness { get; } = new WmiBrightnessService();

    public ServiceHub(AppPaths? paths = null)
    {
        Paths = paths ?? AppPaths.Default;
        Paths.Ensure();
        Audit = new AuditLog(Paths);
        Settings = new SettingsService(Paths);
        Battery = new BatteryService(Paths);
        BatteryHistory = new BatteryHistoryStore(Paths);
        BatteryTrend = new BatteryTrendStore(Paths);
        Storage = new StorageService(Audit);
        Backups = new BackupStore(Paths);
        var power = new PowerCfg();
        Boost = new BoostEngine(Startup, new WindowsVisualEffects(), power, Brightness, Backups, Audit, Storage);
        Profiles = new ProfileService(power, Boost, Brightness, Audit);
        Entertainment = new EntertainmentService(Settings, Audit);
    }
}
