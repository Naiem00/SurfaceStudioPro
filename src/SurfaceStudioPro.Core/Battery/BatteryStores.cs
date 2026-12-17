using System.Text.Json;
using SurfaceStudioPro.Core.Infrastructure;

namespace SurfaceStudioPro.Core.Battery;

/// <summary>One capacity snapshot per day, merged with Windows' own capacity history when available.</summary>
public sealed class BatteryHistoryStore
{
    private readonly string _file;
    private List<BatteryHistoryPoint> _points = new();
    public IReadOnlyList<BatteryHistoryPoint> Points => _points;

    public BatteryHistoryStore(AppPaths paths) { _file = paths.HistoryFile; Load(); }

    private void Load()
    {
        try { if (File.Exists(_file)) _points = JsonSerializer.Deserialize<List<BatteryHistoryPoint>>(File.ReadAllText(_file)) ?? new(); }
        catch { _points = new(); }
    }

    public void Upsert(BatteryHistoryPoint p)
    {
        _points.RemoveAll(x => x.Date.Date == p.Date.Date);
        _points.Add(p with { Date = p.Date.Date });
        _points = _points.OrderBy(x => x.Date).TakeLast(1500).ToList();
    }

    public void Merge(IEnumerable<BatteryHistoryPoint> points)
    {
        foreach (var p in points)
            if (!_points.Any(x => x.Date.Date == p.Date.Date)) _points.Add(p with { Date = p.Date.Date });
        _points = _points.OrderBy(x => x.Date).TakeLast(1500).ToList();
    }

    public void Save()
    {
        try { File.WriteAllText(_file, JsonSerializer.Serialize(_points)); } catch { }
    }
}

/// <summary>Rolling charge-level trend (about 24 h at one sample/minute).</summary>
public sealed class BatteryTrendStore
{
    private readonly string _file;
    private List<TrendPoint> _points = new();
    private const int Max = 1440;
    public IReadOnlyList<TrendPoint> Points => _points;

    public BatteryTrendStore(AppPaths paths) { _file = paths.TrendFile; Load(); }

    private void Load()
    {
        try { if (File.Exists(_file)) _points = JsonSerializer.Deserialize<List<TrendPoint>>(File.ReadAllText(_file)) ?? new(); }
        catch { _points = new(); }
        _points = _points.Where(p => p.Time > DateTime.Now.AddHours(-24)).ToList();
    }

    public void Add(TrendPoint p)
    {
        if (_points.Count > 0 && (p.Time - _points[^1].Time).TotalSeconds < 50) return;
        _points.Add(p);
        if (_points.Count > Max) _points.RemoveRange(0, _points.Count - Max);
    }

    public void Save()
    {
        try { File.WriteAllText(_file, JsonSerializer.Serialize(_points)); } catch { }
    }
}
