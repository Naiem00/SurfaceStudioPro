using System.IO;
using System.Text.Json;
using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Battery;
using SurfaceStudioPro.Core.Entertainment;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;

namespace SurfaceStudioPro.App.ViewModels;

public sealed class BatteryViewModel : PageViewModel
{
    private readonly LiveData _live;
    public override string Id => "battery";
    protected override string TitleKey => "nav_battery";
    public override string Glyph => "";

    public AsyncCommand RefreshCommand { get; }
    public AsyncCommand ExportCommand { get; }
    public RelayCommand OpenSettingsCommand { get; }

    public BatteryViewModel(ServiceHub hub, LiveData live) : base(hub)
    {
        _live = live;
        live.Updated += () => OnPropertyChanged(string.Empty);
        RefreshCommand = new AsyncCommand(() => _live.TickAsync(true));
        ExportCommand = new AsyncCommand(ExportAsync);
        OpenSettingsCommand = new RelayCommand(() => WindowsTools.Open(new WindowsTools.Tool("", "ms-settings:batterysaver")));
    }

    public override void OnActivated() => _ = _live.TickAsync(true);

    private BatteryInfo? B => _live.Battery;
    public bool Present => B?.Present == true;
    public bool Missing => B != null && !B.Present;
    public double? Health => B?.HealthPercent;
    public double HealthValue => Health ?? 0;
    public string HealthText => Health is double h ? $"{h:0.#}%" : Loc.T("na");
    public string BandText => BatteryMath.Band(Health) switch
    {
        HealthBand.Good => Loc.T("batt_band_good"), HealthBand.Fair => Loc.T("batt_band_fair"),
        HealthBand.Poor => Loc.T("batt_band_poor"), HealthBand.Critical => Loc.T("batt_band_critical"), _ => Loc.T("na"),
    };
    public string BandSeverity => BatteryMath.Band(Health) switch
    {
        HealthBand.Good => "good", HealthBand.Fair => "warning", HealthBand.Poor or HealthBand.Critical => "critical", _ => "info",
    };
    public string DesignText => B?.DesignCapacityMWh is int d ? $"{d:N0} mWh" : Loc.T("na");
    public string FullText => B?.FullChargeCapacityMWh is int f ? $"{f:N0} mWh" : Loc.T("na");
    public string RemainingText => B?.RemainingCapacityMWh is int r ? $"{r:N0} mWh" : Loc.T("na");
    public string CycleText => B?.CycleCount is int c ? c.ToString() : Loc.T("batt_cycles_na");
    public string VoltageText => B?.VoltageMv is int v ? $"{v / 1000.0:0.00} V" : Loc.T("na");
    public string RateText => B == null ? Loc.T("na")
        : B.State == ChargeState.Charging && B.ChargeRateMw is int c ? Loc.F("batt_rate_in", $"{c / 1000.0:0.0}")
        : B.DischargeRateMw is int d ? Loc.F("batt_rate_out", $"{d / 1000.0:0.0}") : Loc.T("na");
    public string PercentText => B?.ChargePercent is int p ? $"{p}%" : "—";
    public string StateText => B == null ? "" : B.State switch
    {
        ChargeState.Charging => Loc.T("batt_charging"), ChargeState.PluggedIn => Loc.T("batt_pluggedin"),
        ChargeState.Discharging => Loc.T("batt_discharging"), _ => Loc.T("na"),
    };
    public string WindowsEstimateText => B?.WindowsEstimate is TimeSpan t ? Fmt.Duration(t) : Loc.T("batt_calculating");
    public string ObservedRemainingText => Hub.Runtime.Remaining(B?.RemainingCapacityMWh) is TimeSpan t ? Fmt.Duration(t) : Loc.T("batt_needs_samples");
    public string ObservedFullText => Hub.Runtime.FullChargeRuntime(B?.FullChargeCapacityMWh) is TimeSpan t ? Fmt.Duration(t) : Loc.T("batt_needs_samples");
    public string AvgDrawText => Hub.Runtime.AverageMw is double a ? $"{a / 1000.0:0.0} W" : Loc.T("batt_needs_samples");
    public string SourceText => B == null ? "" : Loc.F("batt_source", B.Source);

    public IReadOnlyList<string> Warnings
    {
        get
        {
            var l = new List<string>();
            if (B == null || !B.Present) return l;
            if (BatteryMath.ReplacementRecommended(Health, B.CycleCount)) l.Add(Loc.F("batt_warn_replace", $"{Health:0}"));
            else if (BatteryMath.DegradationWarning(Health)) l.Add(Loc.F("batt_warn_degraded", $"{Health:0}"));
            if (Health == null) l.Add(Loc.T("batt_warn_nodata"));
            if (B.CycleCount == null) l.Add(Loc.T("batt_warn_nocycles"));
            return l;
        }
    }
    public bool HasWarnings => Warnings.Count > 0;

    public double[] HealthHistory => Hub.BatteryHistory.Points.Select(p => p.Health ?? 0).ToArray();
    public string HistoryText => Hub.BatteryHistory.Points.Count switch
    {
        0 => Loc.T("batt_history_none"),
        1 => Loc.T("batt_history_one"),
        var n => Loc.F("batt_history_range", Hub.BatteryHistory.Points[0].Date.ToString("yyyy-MM-dd"), Hub.BatteryHistory.Points[^1].Date.ToString("yyyy-MM-dd"), n),
    };
    public double[] TrendPercent => Hub.BatteryTrend.Points.Select(p => (double)p.Percent).ToArray();
    public double[] TrendPower => Hub.BatteryTrend.Points.Select(p => Math.Abs((p.RateMw ?? 0) / 1000.0)).ToArray();
    public string TrendText => Hub.BatteryTrend.Points.Count < 2 ? Loc.T("batt_trend_none") : Loc.F("batt_trend_range", Hub.BatteryTrend.Points.Count);

    private async Task ExportAsync()
    {
        var path = Dialogs.SaveFile("HTML (*.html)|*.html|JSON (*.json)|*.json", $"battery-report-{DateTime.Now:yyyyMMdd}.html");
        if (path == null) return;
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            var b = B;
            var json = JsonSerializer.Serialize(new
            {
                generated = DateTime.Now, b?.Present, b?.ChargePercent, state = b?.State.ToString(), b?.DesignCapacityMWh,
                b?.FullChargeCapacityMWh, healthPercent = b?.HealthPercent, b?.CycleCount, b?.VoltageMv, b?.Source,
                capacityHistory = Hub.BatteryHistory.Points,
            }, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(path, json);
        }
        else if (!await Hub.Battery.ExportHtmlReportAsync(path)) { Dialogs.Error(Loc.T("batt_export_failed")); return; }
        Hub.Audit.Write("export", "battery report " + path);
        Dialogs.Info(Loc.F("batt_export_done", path));
    }
}
