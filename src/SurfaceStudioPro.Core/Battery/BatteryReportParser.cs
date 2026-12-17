using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SurfaceStudioPro.Core.Battery;

/// <summary>Parses the XML produced by "powercfg /batteryreport /xml". Matches by local element name so
/// schema namespace changes do not break it; anything missing is returned as null.</summary>
public static class BatteryReportParser
{
    public static BatteryReportData Parse(string xml)
    {
        var doc = XDocument.Parse(xml);
        int? design = null, full = null, cycles = null;
        var battery = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Battery");
        if (battery != null)
        {
            design = Num(Val(battery, "DesignCapacity"));
            full = Num(Val(battery, "FullChargeCapacity"));
            cycles = Num(Val(battery, "CycleCount"));
            if (cycles == 0) cycles = null;
        }
        var history = new List<BatteryHistoryPoint>();
        foreach (var e in doc.Descendants().Where(x => x.Name.LocalName == "HistoryEntry"))
        {
            var d = Val(e, "StartDate") ?? Val(e, "Date");
            var dc = Num(Val(e, "DesignCapacity"));
            var fc = Num(Val(e, "FullChargeCapacity"));
            if (dc is > 0 && fc is > 0 && DateTime.TryParse(d, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                history.Add(new BatteryHistoryPoint(dt.Date, dc.Value, fc.Value));
        }
        return new BatteryReportData(design, full, cycles, history);
    }

    private static string? Val(XElement e, string name)
        => e.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value
           ?? e.Elements().FirstOrDefault(c => c.Name.LocalName == name)?.Value;

    private static int? Num(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var digits = Regex.Replace(s, "[^0-9]", "");
        return int.TryParse(digits, out var n) ? n : null;
    }
}
