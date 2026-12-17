using System.Diagnostics;

namespace SurfaceStudioPro.Core.Monitoring;

public sealed record ProcInfo(int Pid, string Name, long WorkingSetBytes, bool IsProtected);
public sealed record BrowserUsage(string Name, int ProcessCount, long Bytes);

public static class ProcessAnalyzer
{
    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
        { "msedge", "chrome", "firefox", "brave", "opera", "vivaldi" };

    // Never offered for closing. Includes Windows core, security, audio, input (IME/touch) and networking.
    private static readonly string[] ProtectedPrefixes =
    {
        "system", "idle", "registry", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "svchost", "dwm",
        "explorer", "fontdrvhost", "audiodg", "ctfmon", "textinputhost", "msmpeng", "nissrv", "securityhealth",
        "sihost", "taskhostw", "runtimebroker", "searchhost", "startmenuexperiencehost", "shellexperiencehost",
        "msime", "imejp", "imecfm", "touch", "wlanext", "conhost", "lsaiso", "wudfhost", "dllhost", "spoolsv",
        "realtek", "rtkaud", "surface", "intel", "igfx", "wmiprvse", "memory compression", "secure system",
        "surfacestudiopro",
    };

    public static bool IsProtected(string processName)
    {
        var n = processName.ToLowerInvariant();
        foreach (var p in ProtectedPrefixes) if (n.StartsWith(p)) return true;
        return false;
    }

    public static IReadOnlyList<ProcInfo> Top(int count)
    {
        var list = new List<ProcInfo>();
        foreach (var p in Process.GetProcesses())
        {
            try { list.Add(new ProcInfo(p.Id, p.ProcessName, p.WorkingSet64, IsProtected(p.ProcessName))); }
            catch { }
            finally { p.Dispose(); }
        }
        return list.OrderByDescending(x => x.WorkingSetBytes).Take(count).ToList();
    }

    /// <summary>Groups processes of the same app (e.g. all msedge.exe) to expose browser memory usage.</summary>
    public static IReadOnlyList<BrowserUsage> BrowserMemory()
    {
        var groups = new Dictionary<string, (int n, long b)>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (!Browsers.Contains(p.ProcessName)) continue;
                var g = groups.GetValueOrDefault(p.ProcessName);
                groups[p.ProcessName] = (g.n + 1, g.b + p.WorkingSet64);
            }
            catch { }
            finally { p.Dispose(); }
        }
        return groups.Select(kv => new BrowserUsage(kv.Key, kv.Value.n, kv.Value.b)).OrderByDescending(x => x.Bytes).ToList();
    }

    public static IReadOnlyList<ProcInfo> Aggregated(int count)
    {
        var groups = new Dictionary<string, (int pid, long b, bool prot)>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                var g = groups.GetValueOrDefault(p.ProcessName);
                groups[p.ProcessName] = (g.pid == 0 ? p.Id : g.pid, g.b + p.WorkingSet64, IsProtected(p.ProcessName));
            }
            catch { }
            finally { p.Dispose(); }
        }
        return groups.Select(kv => new ProcInfo(kv.Value.pid, kv.Key, kv.Value.b, kv.Value.prot))
            .OrderByDescending(x => x.WorkingSetBytes).Take(count).ToList();
    }

    /// <summary>Politely asks every window of the named app to close. Returns how many processes were signalled.</summary>
    public static int CloseGracefully(string processName)
    {
        if (IsProtected(processName)) return 0;
        int n = 0;
        foreach (var p in Process.GetProcessesByName(processName))
        {
            try { if (p.CloseMainWindow()) n++; } catch { } finally { p.Dispose(); }
        }
        return n;
    }

    /// <summary>Hard-terminates an app. Only called after a separate explicit user confirmation.</summary>
    public static int ForceClose(string processName)
    {
        if (IsProtected(processName)) return 0;
        int n = 0;
        foreach (var p in Process.GetProcessesByName(processName))
        {
            try { p.Kill(true); n++; } catch { } finally { p.Dispose(); }
        }
        return n;
    }
}
