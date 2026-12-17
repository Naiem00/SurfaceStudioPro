using SurfaceStudioPro.Core.Localization;

namespace SurfaceStudioPro.Core.Infrastructure;

public static class Fmt
{
    public static string Bytes(long b)
    {
        double v = Math.Abs((double)b);
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return (b < 0 ? "-" : "") + (i == 0 ? $"{v:0} {u[i]}" : $"{v:0.##} {u[i]}");
    }

    public static string Bytes(ulong b) => Bytes((long)Math.Min(b, long.MaxValue));

    public static string Duration(TimeSpan t)
    {
        if (t.TotalDays >= 1) return $"{(int)t.TotalDays}{Loc.T("unit_d")} {t.Hours}{Loc.T("unit_h")}";
        if (t.TotalHours >= 1) return $"{(int)t.TotalHours}{Loc.T("unit_h")} {t.Minutes}{Loc.T("unit_min")}";
        return $"{Math.Max(0, (int)t.TotalMinutes)}{Loc.T("unit_min")}";
    }

    public static string Pct(double? v) => v.HasValue ? $"{v.Value:0.#}%" : "—";
}
