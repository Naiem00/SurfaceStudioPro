using System.Management;

namespace SurfaceStudioPro.Core.Infrastructure;

public static class Wmi
{
    public const string CimV2 = @"root\cimv2";
    public const string RootWmi = @"root\WMI";
    public const string Storage = @"root\Microsoft\Windows\Storage";

    public static List<Dictionary<string, object?>> Query(string scope, string wql)
    {
        var rows = new List<Dictionary<string, object?>>();
        using var searcher = new ManagementObjectSearcher(scope, wql);
        searcher.Options.Timeout = TimeSpan.FromSeconds(15);
        using var results = searcher.Get();
        foreach (var o in results)
        {
            using var mo = (ManagementObject)o;
            var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in mo.Properties) d[p.Name] = p.Value;
            rows.Add(d);
        }
        return rows;
    }

    public static string? Str(Dictionary<string, object?> d, string key)
        => d.TryGetValue(key, out var v) && v != null ? Convert.ToString(v)?.Trim() : null;

    public static long? Long(Dictionary<string, object?> d, string key)
    {
        if (!d.TryGetValue(key, out var v) || v == null) return null;
        try { return Convert.ToInt64(v); } catch { return null; }
    }

    public static bool? Bool(Dictionary<string, object?> d, string key)
    {
        if (!d.TryGetValue(key, out var v) || v == null) return null;
        try { return Convert.ToBoolean(v); } catch { return null; }
    }
}
