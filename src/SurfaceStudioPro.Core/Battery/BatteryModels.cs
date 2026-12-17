namespace SurfaceStudioPro.Core.Battery;

public enum ChargeState { Unknown, NoBattery, Charging, Discharging, PluggedIn }
public enum HealthBand { Unknown, Good, Fair, Poor, Critical }

public sealed class BatteryInfo
{
    public bool Present { get; set; }
    public int? ChargePercent { get; set; }
    public ChargeState State { get; set; } = ChargeState.Unknown;
    public bool OnAc { get; set; }
    public int? DesignCapacityMWh { get; set; }
    public int? FullChargeCapacityMWh { get; set; }
    public int? RemainingCapacityMWh { get; set; }
    public int? CycleCount { get; set; }
    public int? VoltageMv { get; set; }
    public int? DischargeRateMw { get; set; }
    public int? ChargeRateMw { get; set; }
    public TimeSpan? WindowsEstimate { get; set; }
    public string Source { get; set; } = "";
    public List<string> Notes { get; } = new();
    public double? HealthPercent => BatteryMath.Health(FullChargeCapacityMWh, DesignCapacityMWh);
}

public sealed record BatteryHistoryPoint(DateTime Date, int DesignMWh, int FullChargeMWh)
{
    public double? Health => BatteryMath.Health(FullChargeMWh, DesignMWh);
}

public sealed record TrendPoint(DateTime Time, int Percent, int? RateMw, bool Charging);

public sealed record BatteryReportData(int? Design, int? Full, int? Cycles, List<BatteryHistoryPoint> History);
