using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;

namespace SurfaceStudioPro.Core.Advisor;

public enum Severity { Good, Info, Warning, Critical }

public sealed record Recommendation(string Id, Severity Severity, string Title, string Detail, string? ActionId, string? ActionLabel);

public sealed record AdvisorInput(
    double CpuAverage, double RamPercent, ulong RamTotal, double DiskFreePercent, long DiskFreeBytes,
    bool HasBattery, double? BatteryHealth, int? BatteryPercent, bool OnAc,
    IReadOnlyList<(string Name, long Bytes)> HeavyApps, long BrowserBytes,
    int EnabledStartupCount, long TempBytes, string? ActiveProfile);

/// <summary>Offline, deterministic rule engine. No machine learning, no network, no generative AI.</summary>
public static class AdvisorEngine
{
    public static IReadOnlyList<Recommendation> Evaluate(AdvisorInput i)
    {
        var r = new List<Recommendation>();

        if (i.RamPercent >= 92)
            r.Add(new("ram-critical", Severity.Critical, Loc.T("adv_ram_crit"), Loc.F("adv_ram_detail", $"{i.RamPercent:0}"), "page:boost", Loc.T("adv_open_boost")));
        else if (i.RamPercent >= 85)
            r.Add(new("ram-high", Severity.Warning, Loc.T("adv_ram_high"), Loc.F("adv_ram_detail", $"{i.RamPercent:0}"), "page:boost", Loc.T("adv_open_boost")));

        if (i.CpuAverage >= 80)
            r.Add(new("cpu-high", Severity.Warning, Loc.T("adv_cpu_high"), Loc.F("adv_cpu_detail", $"{i.CpuAverage:0}"), "page:boost", Loc.T("adv_open_boost")));

        if (i.DiskFreePercent < 8 || i.DiskFreeBytes < 8L * 1024 * 1024 * 1024)
            r.Add(new("disk-critical", Severity.Critical, Loc.T("adv_disk_crit"), Loc.F("adv_disk_detail", Fmt.Bytes(i.DiskFreeBytes), $"{i.DiskFreePercent:0}"), "page:storage", Loc.T("adv_open_storage")));
        else if (i.DiskFreePercent < 15)
            r.Add(new("disk-low", Severity.Warning, Loc.T("adv_disk_low"), Loc.F("adv_disk_detail", Fmt.Bytes(i.DiskFreeBytes), $"{i.DiskFreePercent:0}"), "page:storage", Loc.T("adv_open_storage")));

        if (i.HasBattery && i.BatteryHealth is double h)
        {
            if (h < 60)
                r.Add(new("battery-replace", Severity.Critical, Loc.T("adv_batt_replace"), Loc.F("adv_batt_detail", $"{h:0}"), "page:battery", Loc.T("adv_open_battery")));
            else if (h < 80)
                r.Add(new("battery-degraded", Severity.Warning, Loc.T("adv_batt_degraded"), Loc.F("adv_batt_detail", $"{h:0}"), "page:battery", Loc.T("adv_open_battery")));
        }
        if (i.HasBattery && !i.OnAc && i.BatteryPercent is < 20)
            r.Add(new("battery-low", Severity.Warning, Loc.T("adv_batt_low"), Loc.F("adv_batt_low_detail", i.BatteryPercent ?? 0), "profile:saver", Loc.T("adv_use_saver")));

        var browserLimit = i.RamTotal > 0 ? Math.Min(2L << 30, (long)(i.RamTotal / 3)) : 2L << 30;
        if (i.BrowserBytes >= browserLimit)
            r.Add(new("browser-heavy", Severity.Warning, Loc.T("adv_browser"), Loc.F("adv_browser_detail", Fmt.Bytes(i.BrowserBytes)), "page:boost", Loc.T("adv_open_boost")));

        foreach (var (name, bytes) in i.HeavyApps.Where(a => a.Bytes >= 800L * 1024 * 1024).Take(2))
            r.Add(new("heavy:" + name, Severity.Info, Loc.F("adv_heavy", name), Loc.F("adv_heavy_detail", Fmt.Bytes(bytes)), "page:boost", Loc.T("adv_open_boost")));

        if (i.EnabledStartupCount > 8)
            r.Add(new("startup-many", Severity.Warning, Loc.T("adv_startup"), Loc.F("adv_startup_detail", i.EnabledStartupCount), "page:startup", Loc.T("adv_open_startup")));

        if (i.TempBytes >= 500L * 1024 * 1024)
            r.Add(new("temp-large", Severity.Info, Loc.T("adv_temp"), Loc.F("adv_temp_detail", Fmt.Bytes(i.TempBytes)), "page:storage", Loc.T("adv_open_storage")));

        // profile suggestion
        if (i.HasBattery && !i.OnAc && (i.BatteryHealth is < 80 || i.BatteryPercent is < 40) && i.ActiveProfile != "saver")
            r.Add(new("profile-saver", Severity.Info, Loc.T("adv_prof_saver"), Loc.T("adv_prof_saver_d"), "profile:saver", Loc.T("adv_use_saver")));
        else if (i.OnAc && i.ActiveProfile is not ("turbo" or "cinema") && (i.CpuAverage >= 50 || i.RamPercent >= 75))
            r.Add(new("profile-turbo", Severity.Info, Loc.T("adv_prof_turbo"), Loc.T("adv_prof_turbo_d"), "profile:turbo", Loc.T("adv_use_turbo")));

        if (r.Count == 0)
            r.Add(new("healthy", Severity.Good, Loc.T("adv_healthy"), Loc.T("adv_healthy_d"), null, null));

        return r.OrderByDescending(x => x.Severity).ToList();
    }
}
