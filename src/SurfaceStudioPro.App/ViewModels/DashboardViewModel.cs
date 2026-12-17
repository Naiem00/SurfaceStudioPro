using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Battery;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;
using SurfaceStudioPro.Core.Monitoring;

namespace SurfaceStudioPro.App.ViewModels;

public sealed class DashboardViewModel : PageViewModel
{
    private readonly LiveData _live;
    public override string Id => "dashboard";
    protected override string TitleKey => "nav_dashboard";
    public override string Glyph => "";

    public DashboardViewModel(ServiceHub hub, LiveData live) : base(hub)
    {
        _live = live;
        live.Updated += () => OnPropertyChanged(string.Empty);
    }

    private SystemSnapshot? S => _live.Last;
    private BatteryInfo? B => _live.Battery;

    public string CpuName => S?.CpuName ?? Loc.T("loading");
    public double CpuPercent => S?.CpuPercent ?? 0;
    public string CpuText => $"{CpuPercent:0}%";
    public string ClockText => S == null ? "—"
        : S.CpuClockMhz is double c ? $"{c / 1000:0.00} GHz"
        : S.CpuBaseMhz > 0 ? Loc.F("dash_base_clock", $"{S.CpuBaseMhz / 1000:0.00}") : Loc.T("na");
    public string CoresText => S == null ? "" : Loc.F("dash_threads", S.LogicalCores);

    public double RamPercent => S?.RamPercent ?? 0;
    public string RamText => S == null ? "—" : $"{Fmt.Bytes(S.RamTotal - S.RamAvailable)} / {Fmt.Bytes(S.RamTotal)}";
    public string RamAvailText => S == null ? "—" : Loc.F("dash_available", Fmt.Bytes(S.RamAvailable));

    public double DiskPercent => S is { DiskTotal: > 0 } s ? (s.DiskTotal - s.DiskFree) * 100.0 / s.DiskTotal : 0;
    public string DiskText => S == null ? "—" : Loc.F("dash_disk", S.DiskName, Fmt.Bytes(S.DiskTotal - S.DiskFree), Fmt.Bytes(S.DiskTotal));
    public string DiskFreeText => S == null ? "—" : Loc.F("dash_free", Fmt.Bytes(S.DiskFree));

    public bool GpuAvailable => S?.GpuPercent != null;
    public double GpuPercent => S?.GpuPercent ?? 0;
    public string GpuText => S?.GpuPercent is double g ? $"{g:0}%" : Loc.T("dash_gpu_na");

    public bool BatteryPresent => B?.Present == true;
    public bool NoBattery => B != null && !B.Present;
    public double BatteryPercent => B?.ChargePercent ?? 0;
    public string BatteryText => B?.ChargePercent is int p ? $"{p}%" : "—";
    public string BatteryStateText => B == null ? "" : B.State switch
    {
        ChargeState.Charging => Loc.T("batt_charging"),
        ChargeState.PluggedIn => Loc.T("batt_pluggedin"),
        ChargeState.Discharging => Loc.T("batt_discharging"),
        ChargeState.NoBattery => Loc.T("batt_none"),
        _ => Loc.T("na"),
    };
    public string BatteryHealthText => B?.HealthPercent is double h ? $"{h:0.#}%" : Loc.T("na");
    public string DesignText => B?.DesignCapacityMWh is int d ? $"{d:N0} mWh" : Loc.T("na");
    public string FullText => B?.FullChargeCapacityMWh is int f ? $"{f:N0} mWh" : Loc.T("na");
    public string CycleText => B?.CycleCount is int c ? c.ToString() : Loc.T("batt_cycles_na");
    public string RuntimeText
    {
        get
        {
            if (B == null || !B.Present) return "—";
            if (B.State == ChargeState.Discharging)
            {
                var t = Hub.Runtime.Remaining(B.RemainingCapacityMWh) ?? B.WindowsEstimate;
                return t.HasValue ? Fmt.Duration(t.Value) : Loc.T("batt_calculating");
            }
            if (B.State == ChargeState.Charging)
            {
                var t = BatteryMath.EstimateTimeToFull(B.RemainingCapacityMWh, B.FullChargeCapacityMWh, B.ChargeRateMw);
                return t.HasValue ? Loc.F("batt_to_full", Fmt.Duration(t.Value)) : Loc.T("batt_charging");
            }
            return Loc.T("batt_pluggedin");
        }
    }

    public string WinVersion => WindowsInfo.Describe();
    public string UptimeText => S == null ? "—" : Fmt.Duration(S.Uptime);

    public double[] CpuHistory => _live.CpuHistory;
    public double[] RamHistory => _live.RamHistory;
    public double[] GpuHistory => _live.GpuHistory;
}
