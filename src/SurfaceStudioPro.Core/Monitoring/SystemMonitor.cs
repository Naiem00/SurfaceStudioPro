using System.Diagnostics;
using SurfaceStudioPro.Core.Infrastructure;

namespace SurfaceStudioPro.Core.Monitoring;

public sealed record SystemSnapshot(
    double CpuPercent, double? CpuClockMhz, double CpuBaseMhz, string CpuName, int LogicalCores,
    ulong RamTotal, ulong RamAvailable, double RamPercent,
    long DiskTotal, long DiskFree, string DiskName,
    double? GpuPercent, TimeSpan Uptime);

public sealed class SystemMonitor : IDisposable
{
    private ulong _prevIdle, _prevTotal;
    private bool _havePrev;
    private PerformanceCounter? _perf;
    private bool _perfTried;
    private PerformanceCounter? _uptime;
    private bool _uptimeTried;
    private readonly GpuMonitor _gpu = new();
    private string _cpuName = "";
    private double _baseMhz;
    private bool _cpuInfoLoaded;

    public string CpuName { get { EnsureCpuInfo(); return _cpuName; } }

    private void EnsureCpuInfo()
    {
        if (_cpuInfoLoaded) return;
        _cpuInfoLoaded = true;
        try
        {
            var rows = Wmi.Query(Wmi.CimV2, "SELECT Name, MaxClockSpeed FROM Win32_Processor");
            if (rows.Count > 0)
            {
                _cpuName = Wmi.Str(rows[0], "Name") ?? "";
                _baseMhz = Wmi.Long(rows[0], "MaxClockSpeed") ?? 0;
            }
        }
        catch { }
        if (string.IsNullOrWhiteSpace(_cpuName)) _cpuName = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "CPU";
    }

    public double SampleCpu()
    {
        if (!Native.GetSystemTimes(out var idle, out var kernel, out var user)) return 0;
        var i = idle.ToUInt64();
        var t = kernel.ToUInt64() + user.ToUInt64();
        double pct = 0;
        if (_havePrev && t > _prevTotal)
        {
            var dt = t - _prevTotal; var di = i - _prevIdle;
            pct = Math.Clamp((dt - di) * 100.0 / dt, 0, 100);
        }
        _prevIdle = i; _prevTotal = t; _havePrev = true;
        return pct;
    }

    private double? SampleClock()
    {
        EnsureCpuInfo();
        if (_baseMhz <= 0) return null;
        try
        {
            if (!_perfTried)
            {
                _perfTried = true;
                _perf = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total", true);
                _perf.NextValue();
            }
            if (_perf == null) return null;
            var perf = _perf.NextValue();
            return perf > 0 ? _baseMhz * perf / 100.0 : null;
        }
        catch { _perf = null; return null; }
    }

    private TimeSpan SampleUptime()
    {
        try
        {
            if (!_uptimeTried)
            {
                _uptimeTried = true;
                _uptime = new PerformanceCounter("System", "System Up Time", true);
            }
            if (_uptime != null) return TimeSpan.FromSeconds(_uptime.NextValue());
        }
        catch { _uptime = null; }
        return TimeSpan.FromMilliseconds(Environment.TickCount64);
    }

    public (ulong total, ulong avail) SampleMemory()
    {
        var m = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        return Native.GlobalMemoryStatusEx(ref m) ? (m.ullTotalPhys, m.ullAvailPhys) : (0, 0);
    }

    public SystemSnapshot Sample()
    {
        var cpu = SampleCpu();
        var clock = SampleClock();
        var (total, avail) = SampleMemory();
        var ramPct = total > 0 ? (total - avail) * 100.0 / total : 0;
        long dTotal = 0, dFree = 0; string dName = "C:";
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var di = new DriveInfo(root);
            dTotal = di.TotalSize; dFree = di.AvailableFreeSpace; dName = di.Name.TrimEnd('\\');
        }
        catch { }
        EnsureCpuInfo();
        return new SystemSnapshot(cpu, clock, _baseMhz, _cpuName, Environment.ProcessorCount,
            total, avail, ramPct, dTotal, dFree, dName, _gpu.Sample(), SampleUptime());
    }

    public void Dispose() { _perf?.Dispose(); _uptime?.Dispose(); _gpu.Dispose(); }
}

/// <summary>Reads the Windows "GPU Engine" performance counters (3D engine). Returns null when unsupported.</summary>
internal sealed class GpuMonitor : IDisposable
{
    private List<(string key, PerformanceCounter counter)>? _counters;
    private int _ticks;
    private bool _unsupported;
    private double? _last;

    public double? Sample()
    {
        if (_unsupported) return null;
        try
        {
            if (_counters == null || ++_ticks % 15 == 0) { Rebuild(); return _last; }
            if (_counters.Count == 0) return null;
            var perEngine = new Dictionary<string, double>();
            foreach (var (key, c) in _counters)
            {
                try { perEngine[key] = perEngine.GetValueOrDefault(key) + c.NextValue(); } catch { }
            }
            _last = perEngine.Count == 0 ? 0 : Math.Min(100, perEngine.Values.Max());
            return _last;
        }
        catch { _unsupported = true; return null; }
    }

    private void Rebuild()
    {
        Dispose();
        _counters = new();
        if (!PerformanceCounterCategory.Exists("GPU Engine")) { _unsupported = true; return; }
        var cat = new PerformanceCounterCategory("GPU Engine");
        foreach (var name in cat.GetInstanceNames())
        {
            if (!name.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase)) continue;
            var idx = name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
            var key = idx >= 0 ? name[idx..] : name;
            try
            {
                var pc = new PerformanceCounter("GPU Engine", "Utilization Percentage", name, true);
                pc.NextValue();
                _counters.Add((key, pc));
            }
            catch { }
        }
    }

    public void Dispose()
    {
        if (_counters == null) return;
        foreach (var (_, c) in _counters) c.Dispose();
        _counters = null;
    }
}
