using SurfaceStudioPro.Core.Battery;

namespace SurfaceStudioPro.Tests;

public class BatteryTests
{
    [Theory]
    [InlineData(27000, 45000, 60.0)]
    [InlineData(45000, 45000, 100.0)]
    [InlineData(50000, 45000, 100.0)]   // capped at 100
    [InlineData(1234, 5678, 21.7)]
    public void Health_is_full_over_design(int full, int design, double expected)
        => Assert.Equal(expected, BatteryMath.Health(full, design));

    [Theory]
    [InlineData(null, 45000)]
    [InlineData(27000, null)]
    [InlineData(0, 45000)]
    [InlineData(27000, 0)]
    public void Health_is_unknown_when_data_missing(int? full, int? design)
        => Assert.Null(BatteryMath.Health(full, design));

    [Theory]
    [InlineData(95.0, HealthBand.Good)]
    [InlineData(80.0, HealthBand.Good)]
    [InlineData(79.9, HealthBand.Fair)]
    [InlineData(60.0, HealthBand.Fair)]
    [InlineData(59.9, HealthBand.Poor)]
    [InlineData(40.0, HealthBand.Poor)]
    [InlineData(39.9, HealthBand.Critical)]
    public void Band_thresholds(double h, HealthBand expected) => Assert.Equal(expected, BatteryMath.Band(h));

    [Fact] public void Band_unknown() => Assert.Equal(HealthBand.Unknown, BatteryMath.Band(null));

    [Fact]
    public void Replacement_recommended_when_badly_worn()
    {
        Assert.True(BatteryMath.ReplacementRecommended(55, null));
        Assert.True(BatteryMath.ReplacementRecommended(70, 1200));
        Assert.False(BatteryMath.ReplacementRecommended(70, 300));
        Assert.False(BatteryMath.ReplacementRecommended(null, null));
        Assert.False(BatteryMath.ReplacementRecommended(90, 2000));
    }

    [Fact]
    public void Runtime_is_remaining_energy_over_draw()
    {
        var t = BatteryMath.EstimateRuntime(20000, 10000);
        Assert.Equal(2.0, t!.Value.TotalHours, 3);
    }

    [Theory]
    [InlineData(null, 5000.0)]
    [InlineData(20000, null)]
    [InlineData(20000, 0.0)]
    [InlineData(0, 5000.0)]
    [InlineData(100000, 100.0)]   // absurd (>48 h) rejected
    public void Runtime_rejects_bad_inputs(int? remaining, double? draw)
        => Assert.Null(BatteryMath.EstimateRuntime(remaining, draw));

    [Fact]
    public void Time_to_full()
    {
        Assert.Equal(1.0, BatteryMath.EstimateTimeToFull(15000, 30000, 15000)!.Value.TotalHours, 3);
        Assert.Equal(TimeSpan.Zero, BatteryMath.EstimateTimeToFull(30000, 30000, 15000));
        Assert.Null(BatteryMath.EstimateTimeToFull(10000, 30000, null));
    }

    [Fact]
    public void Estimator_needs_samples_then_averages_observed_draw()
    {
        var e = new RuntimeEstimator();
        e.AddDischargeSample(8000); e.AddDischargeSample(12000);
        Assert.Null(e.AverageMw);                  // too few samples
        e.AddDischargeSample(10000);
        Assert.Equal(10000, e.AverageMw!.Value, 3);
        Assert.Equal(1.0, e.Remaining(10000)!.Value.TotalHours, 3);
        e.AddDischargeSample(0);                   // ignored
        e.AddDischargeSample(-5);                  // ignored
        Assert.Equal(10000, e.AverageMw!.Value, 3);
        e.Reset();
        Assert.Null(e.AverageMw);
    }

    // Synthetic sample written by hand to mirror the documented "powercfg /batteryreport /xml" layout.
    // It has NOT been captured from a real device; real-device parsing is exercised by the Windows CI self-test.
    private const string SampleXml = """
        <BatteryReport xmlns="http://schemas.microsoft.com/battery/2012">
          <Batteries>
            <Battery>
              <Id>SURFACE-TEST</Id>
              <DesignCapacity>45,000 mWh</DesignCapacity>
              <FullChargeCapacity>27000</FullChargeCapacity>
              <CycleCount>312</CycleCount>
            </Battery>
          </Batteries>
          <BatteryCapacityHistory>
            <HistoryEntry StartDate="2026-09-01" DesignCapacity="45000" FullChargeCapacity="30000"/>
            <HistoryEntry StartDate="2026-10-01" DesignCapacity="45000" FullChargeCapacity="28500"/>
            <HistoryEntry StartDate="not-a-date" DesignCapacity="45000" FullChargeCapacity="28000"/>
          </BatteryCapacityHistory>
        </BatteryReport>
        """;

    [Fact]
    public void Report_parser_reads_capacities_and_history()
    {
        var r = BatteryReportParser.Parse(SampleXml);
        Assert.Equal(45000, r.Design);
        Assert.Equal(27000, r.Full);
        Assert.Equal(312, r.Cycles);
        Assert.Equal(2, r.History.Count);          // invalid date row skipped
        Assert.Equal(new DateTime(2026, 9, 1), r.History[0].Date);
        Assert.Equal(66.7, r.History[0].Health);
    }

    [Fact]
    public void Report_parser_handles_missing_data_gracefully()
    {
        var r = BatteryReportParser.Parse("<BatteryReport><Batteries/></BatteryReport>");
        Assert.Null(r.Design); Assert.Null(r.Full); Assert.Null(r.Cycles); Assert.Empty(r.History);
    }
}
