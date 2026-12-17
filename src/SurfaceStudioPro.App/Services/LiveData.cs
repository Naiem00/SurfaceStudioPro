using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Battery;
using SurfaceStudioPro.Core.Monitoring;

namespace SurfaceStudioPro.App.Services;

/// <summary>Single light-weight sampler shared by Dashboard, Battery and Advisor. Ticks only while the window is visible.</summary>
public sealed class LiveData
{
    public const int Capacity = 60;
    private readonly ServiceHub _hub;
    private int _tick;
    private bool _busy;
    private DateTime _lastHistorySave = DateTime.MinValue;
    private bool _reportMerged;
    private readonly List<double> _cpu = new(), _ram = new(), _gpu = new();

    public SystemSnapshot? Last { get; private set; }
    public BatteryInfo? Battery { get; private set; }
    public double[] CpuHistory => _cpu.ToArray();
    public double[] RamHistory => _ram.ToArray();
    public double[] GpuHistory => _gpu.ToArray();
    public event Action? Updated;

    public LiveData(ServiceHub hub) { _hub = hub; }

    public double CpuAverage(int last = 15) => _cpu.Count == 0 ? 0 : _cpu.TakeLast(last).Average();

    private static void Push(List<double> l, double v) { l.Add(v); if (l.Count > Capacity) l.RemoveAt(0); }

    public async Task TickAsync(bool forceBattery = false)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var snap = await Task.Run(() => _hub.Monitor.Sample());
            Last = snap;
            Push(_cpu, snap.CpuPercent); Push(_ram, snap.RamPercent);
            if (snap.GpuPercent.HasValue) Push(_gpu, snap.GpuPercent.Value);

            if (forceBattery || _tick++ % 5 == 0) await ReadBatteryAsync();
            Updated?.Invoke();
        }
        catch { }
        finally { _busy = false; }
    }

    private async Task ReadBatteryAsync()
    {
        var b = await _hub.Battery.ReadWithFallbackAsync();
        Battery = b;
        if (!b.Present) return;

        if (b.State == ChargeState.Discharging && b.DischargeRateMw is > 0) _hub.Runtime.AddDischargeSample(b.DischargeRateMw.Value);
        else if (b.State is ChargeState.Charging or ChargeState.PluggedIn) _hub.Runtime.Reset();

        int? rate = b.State == ChargeState.Charging ? b.ChargeRateMw : b.DischargeRateMw is int d ? -d : null;
        if (b.ChargePercent is int pct)
            _hub.BatteryTrend.Add(new TrendPoint(DateTime.Now, pct, rate, b.State == ChargeState.Charging));

        if (b.DesignCapacityMWh is int dc && b.FullChargeCapacityMWh is int fc && DateTime.Now - _lastHistorySave > TimeSpan.FromHours(6))
        {
            _lastHistorySave = DateTime.Now;
            _hub.BatteryHistory.Upsert(new BatteryHistoryPoint(DateTime.Today, dc, fc));
            _hub.BatteryHistory.Save();
        }

        if (!_reportMerged && _hub.BatteryHistory.Points.Count < 5)
        {
            _reportMerged = true;
            _ = Task.Run(async () =>
            {
                var rep = await _hub.Battery.GetReportDataAsync();
                if (rep != null && rep.History.Count > 0) { _hub.BatteryHistory.Merge(rep.History); _hub.BatteryHistory.Save(); }
            });
        }
    }

    public void Flush() { _hub.BatteryTrend.Save(); _hub.BatteryHistory.Save(); }
}
