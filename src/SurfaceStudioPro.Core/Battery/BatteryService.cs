using SurfaceStudioPro.Core.Infrastructure;

namespace SurfaceStudioPro.Core.Battery;

public sealed class BatteryService
{
    private readonly AppPaths _paths;
    private BatteryReportData? _reportCache;
    private DateTime _reportCacheTime;

    public BatteryService(AppPaths paths) { _paths = paths; }

    /// <summary>Reads battery data via Win32 power status and the WMI battery classes (root\WMI).</summary>
    public BatteryInfo Read()
    {
        var info = new BatteryInfo { Source = "Windows power API + WMI" };
        bool? charging = null, discharging = null;

        if (Native.GetSystemPowerStatus(out var s))
        {
            info.OnAc = s.ACLineStatus == 1;
            info.Present = (s.BatteryFlag & 128) == 0 && s.BatteryFlag != 255;
            if (s.BatteryLifePercent <= 100) info.ChargePercent = s.BatteryLifePercent;
            if (s.BatteryLifeTime >= 0) info.WindowsEstimate = TimeSpan.FromSeconds(s.BatteryLifeTime);
            if ((s.BatteryFlag & 8) != 0) charging = true;
        }

        if (!info.Present)
        {
            info.State = ChargeState.NoBattery;
            return info;
        }

        try
        {
            var st = Wmi.Query(Wmi.RootWmi, "SELECT DesignedCapacity FROM BatteryStaticData");
            if (st.Count > 0 && Wmi.Long(st[0], "DesignedCapacity") is > 0 and var dc) info.DesignCapacityMWh = (int)dc;
        }
        catch (Exception ex) { info.Notes.Add("BatteryStaticData: " + ex.Message); }

        try
        {
            var fc = Wmi.Query(Wmi.RootWmi, "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity");
            if (fc.Count > 0 && Wmi.Long(fc[0], "FullChargedCapacity") is > 0 and var f) info.FullChargeCapacityMWh = (int)f;
        }
        catch (Exception ex) { info.Notes.Add("BatteryFullChargedCapacity: " + ex.Message); }

        try
        {
            var cc = Wmi.Query(Wmi.RootWmi, "SELECT CycleCount FROM BatteryCycleCount");
            if (cc.Count > 0 && Wmi.Long(cc[0], "CycleCount") is > 0 and var c) info.CycleCount = (int)c;
        }
        catch { /* many firmwares do not expose cycle count */ }

        try
        {
            var bs = Wmi.Query(Wmi.RootWmi, "SELECT * FROM BatteryStatus");
            if (bs.Count > 0)
            {
                var r = bs[0];
                if (Wmi.Long(r, "RemainingCapacity") is > 0 and var rem) info.RemainingCapacityMWh = (int)rem;
                if (Wmi.Long(r, "Voltage") is > 0 and var v) info.VoltageMv = (int)v;
                if (Wmi.Long(r, "DischargeRate") is { } dr && dr != 0) info.DischargeRateMw = (int)Math.Abs(dr);
                if (Wmi.Long(r, "ChargeRate") is { } cr && cr != 0) info.ChargeRateMw = (int)Math.Abs(cr);
                charging = Wmi.Bool(r, "Charging") ?? charging;
                discharging = Wmi.Bool(r, "Discharging");
            }
        }
        catch (Exception ex) { info.Notes.Add("BatteryStatus: " + ex.Message); }

        if (info.RemainingCapacityMWh == null && info.FullChargeCapacityMWh != null && info.ChargePercent != null)
            info.RemainingCapacityMWh = (int)(info.FullChargeCapacityMWh.Value * info.ChargePercent.Value / 100.0);

        info.State = charging == true ? ChargeState.Charging
            : discharging == true ? ChargeState.Discharging
            : info.OnAc ? ChargeState.PluggedIn : ChargeState.Discharging;
        return info;
    }

    /// <summary>Reads via WMI and, if capacities are missing, falls back to a powercfg battery report.</summary>
    public async Task<BatteryInfo> ReadWithFallbackAsync(CancellationToken ct = default)
    {
        var info = await Task.Run(Read, ct).ConfigureAwait(false);
        if (!info.Present) return info;
        if (info.DesignCapacityMWh == null || info.FullChargeCapacityMWh == null)
        {
            var rep = await GetReportDataAsync(ct).ConfigureAwait(false);
            if (rep != null)
            {
                info.DesignCapacityMWh ??= rep.Design;
                info.FullChargeCapacityMWh ??= rep.Full;
                info.CycleCount ??= rep.Cycles;
                info.Source += " + powercfg battery report";
            }
            else info.Notes.Add("Capacity data is not exposed by this device's firmware.");
        }
        return info;
    }

    public async Task<BatteryReportData?> GetReportDataAsync(CancellationToken ct = default)
    {
        if (_reportCache != null && DateTime.UtcNow - _reportCacheTime < TimeSpan.FromHours(6)) return _reportCache;
        try
        {
            _paths.Ensure();
            var xml = Path.Combine(_paths.ReportDir, "battery-report.xml");
            var r = await ProcessRunner.RunAsync("powercfg.exe", $"/batteryreport /xml /output \"{xml}\"", 30000, ct).ConfigureAwait(false);
            if (!r.Success || !File.Exists(xml)) return null;
            _reportCache = BatteryReportParser.Parse(await File.ReadAllTextAsync(xml, ct).ConfigureAwait(false));
            _reportCacheTime = DateTime.UtcNow;
            return _reportCache;
        }
        catch { return null; }
    }

    /// <summary>Generates the official Windows HTML battery report at the given path.</summary>
    public async Task<bool> ExportHtmlReportAsync(string destination, CancellationToken ct = default)
    {
        var r = await ProcessRunner.RunAsync("powercfg.exe", $"/batteryreport /output \"{destination}\"", 30000, ct).ConfigureAwait(false);
        return r.Success && File.Exists(destination);
    }
}
