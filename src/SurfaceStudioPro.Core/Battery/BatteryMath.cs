namespace SurfaceStudioPro.Core.Battery;

public static class BatteryMath
{
    /// <summary>Health = full-charge capacity / design capacity, capped at 100. Null when either value is unknown.</summary>
    public static double? Health(int? full, int? design)
    {
        if (full is not > 0 || design is not > 0) return null;
        return Math.Round(Math.Min(100.0, full.Value * 100.0 / design.Value), 1);
    }

    public static HealthBand Band(double? health) => health switch
    {
        null => HealthBand.Unknown,
        >= 80 => HealthBand.Good,
        >= 60 => HealthBand.Fair,
        >= 40 => HealthBand.Poor,
        _ => HealthBand.Critical,
    };

    public static bool ReplacementRecommended(double? health, int? cycles)
        => health is < 60 || (health is < 75 && cycles is > 1000);

    public static bool DegradationWarning(double? health) => health is < 80;

    /// <summary>Hours of runtime = remaining energy / average draw. Capped at 48 h to reject nonsense readings.</summary>
    public static TimeSpan? EstimateRuntime(int? remainingMWh, double? avgDrawMw)
    {
        if (remainingMWh is not > 0 || avgDrawMw is not > 0) return null;
        var h = remainingMWh.Value / avgDrawMw.Value;
        return h > 48 ? null : TimeSpan.FromHours(h);
    }

    public static TimeSpan? EstimateTimeToFull(int? remainingMWh, int? fullMWh, double? chargeRateMw)
    {
        if (remainingMWh is null || fullMWh is not > 0 || chargeRateMw is not > 0) return null;
        var left = fullMWh.Value - remainingMWh.Value;
        if (left <= 0) return TimeSpan.Zero;
        var h = left / chargeRateMw.Value;
        return h > 24 ? null : TimeSpan.FromHours(h);
    }
}

/// <summary>Rolling average of observed discharge draw, used for "based on observed consumption" runtime.</summary>
public sealed class RuntimeEstimator
{
    private readonly Queue<double> _samples = new();
    private const int Max = 30;

    public void AddDischargeSample(double mw)
    {
        if (mw <= 0) return;
        _samples.Enqueue(mw);
        while (_samples.Count > Max) _samples.Dequeue();
    }

    public void Reset() => _samples.Clear();
    public double? AverageMw => _samples.Count >= 3 ? _samples.Average() : null;
    public TimeSpan? Remaining(int? remainingMWh) => BatteryMath.EstimateRuntime(remainingMWh, AverageMw);
    public TimeSpan? FullChargeRuntime(int? fullMWh) => BatteryMath.EstimateRuntime(fullMWh, AverageMw);
}
