using System.Net.NetworkInformation;
using System.ServiceProcess;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Management;
using Microsoft.Win32;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;
using SurfaceStudioPro.Core.Monitoring;

namespace SurfaceStudioPro.Core.Diagnostics;

public sealed record DiagItem(string Label, string Value);
public sealed record DiagSection(string Id, string Title, List<DiagItem> Items);

/// <summary>Read-only diagnostics. Every collector is isolated: an unsupported API yields an "unavailable" line, never an exception.</summary>
public sealed class DiagnosticsService
{
    private static string NA => Loc.T("diag_unavailable");

    public async Task<List<DiagSection>> RunAsync(IProgress<string>? progress, CancellationToken ct)
    {
        var sections = new List<DiagSection>();
        var steps = new (string id, string titleKey, Func<CancellationToken, Task<List<DiagItem>>> run)[]
        {
            ("hardware", "diag_hardware", c => Task.Run(Hardware, c)),
            ("cpuram", "diag_cpuram", c => Task.Run(() => CpuRam(c), c)),
            ("storage", "diag_ssd", c => Task.Run(Storage, c)),
            ("windows", "diag_windows", c => Task.Run(WindowsStatus, c)),
            ("network", "diag_network", c => Task.Run(Network, c)),
            ("wifi", "diag_wifi", WifiAsync),
            ("drivers", "diag_drivers", c => Task.Run(Drivers, c)),
        };
        foreach (var (id, key, run) in steps)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(Loc.T(key));
            List<DiagItem> items;
            try { items = await run(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { items = new() { new DiagItem(Loc.T("diag_unavailable"), ex.Message) }; }
            sections.Add(new DiagSection(id, Loc.T(key), items));
        }
        return sections;
    }

    private static List<DiagItem> Hardware()
    {
        var l = new List<DiagItem>();
        Try(() =>
        {
            var cs = Wmi.Query(Wmi.CimV2, "SELECT Manufacturer, Model FROM Win32_ComputerSystem").FirstOrDefault();
            if (cs != null) l.Add(new("diag_model".L(), $"{Wmi.Str(cs, "Manufacturer")} {Wmi.Str(cs, "Model")}"));
        });
        Try(() =>
        {
            var b = Wmi.Query(Wmi.CimV2, "SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS").FirstOrDefault();
            if (b != null)
            {
                var d = Wmi.Str(b, "ReleaseDate");
                var date = d != null ? ManagementDateTimeConverter.ToDateTime(d).ToString("yyyy-MM-dd") : "?";
                l.Add(new("diag_bios".L(), $"{Wmi.Str(b, "SMBIOSBIOSVersion")} ({date})"));
            }
        });
        Try(() =>
        {
            foreach (var v in Wmi.Query(Wmi.CimV2, "SELECT Name, DriverVersion, CurrentHorizontalResolution, CurrentVerticalResolution FROM Win32_VideoController"))
                l.Add(new("diag_gpu".L(), $"{Wmi.Str(v, "Name")} — {Wmi.Long(v, "CurrentHorizontalResolution")}×{Wmi.Long(v, "CurrentVerticalResolution")}, driver {Wmi.Str(v, "DriverVersion")}"));
        });
        Try(() =>
        {
            foreach (var d in Wmi.Query(Wmi.CimV2, "SELECT Model, Size, InterfaceType FROM Win32_DiskDrive"))
                l.Add(new("diag_disk".L(), $"{Wmi.Str(d, "Model")} — {Fmt.Bytes(Wmi.Long(d, "Size") ?? 0)} ({Wmi.Str(d, "InterfaceType")})"));
        });
        l.Add(new("diag_winver".L(), WindowsInfo.Describe()));
        return l.Count > 0 ? l : new() { new(NA, "") };
    }

    private static List<DiagItem> CpuRam(CancellationToken ct)
    {
        var l = new List<DiagItem>();
        Try(() =>
        {
            var c = Wmi.Query(Wmi.CimV2, "SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L3CacheSize FROM Win32_Processor").FirstOrDefault();
            if (c != null)
            {
                l.Add(new("diag_cpu".L(), Wmi.Str(c, "Name") ?? NA));
                l.Add(new("diag_cores".L(), $"{Wmi.Long(c, "NumberOfCores")} / {Wmi.Long(c, "NumberOfLogicalProcessors")}"));
                l.Add(new("diag_baseclock".L(), $"{Wmi.Long(c, "MaxClockSpeed")} MHz"));
            }
        });
        using (var mon = new SystemMonitor())
        {
            mon.SampleCpu();
            double sum = 0, max = 0; int n = 0;
            for (int i = 0; i < 5; i++)
            {
                ct.WaitHandle.WaitOne(1000);
                ct.ThrowIfCancellationRequested();
                var v = mon.SampleCpu(); sum += v; max = Math.Max(max, v); n++;
            }
            l.Add(new("diag_cpu_load".L(), $"{sum / n:0.#}% avg, {max:0.#}% peak (5 s)"));
            var (total, avail) = mon.SampleMemory();
            l.Add(new("diag_ram_total".L(), Fmt.Bytes(total)));
            l.Add(new("diag_ram_avail".L(), $"{Fmt.Bytes(avail)} ({(total > 0 ? avail * 100.0 / total : 0):0}% free)"));
        }
        Try(() =>
        {
            foreach (var m in Wmi.Query(Wmi.CimV2, "SELECT Capacity, Speed, Manufacturer FROM Win32_PhysicalMemory"))
                l.Add(new("diag_ram_module".L(), $"{Fmt.Bytes(Wmi.Long(m, "Capacity") ?? 0)} @ {Wmi.Long(m, "Speed")} MHz {Wmi.Str(m, "Manufacturer")}"));
        });
        l.Add(new("diag_ram_test".L(), Loc.T("diag_ram_test_d")));
        return l;
    }

    private static List<DiagItem> Storage()
    {
        var l = new List<DiagItem>();
        Try(() =>
        {
            foreach (var d in Wmi.Query(Wmi.Storage, "SELECT FriendlyName, MediaType, HealthStatus, OperationalStatus, Size FROM MSFT_PhysicalDisk"))
            {
                var media = Wmi.Long(d, "MediaType") switch { 3 => "HDD", 4 => "SSD", 5 => "SCM", _ => "?" };
                var health = Wmi.Long(d, "HealthStatus") switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => "Unknown" };
                l.Add(new(Wmi.Str(d, "FriendlyName") ?? "Disk", $"{media}, {Fmt.Bytes(Wmi.Long(d, "Size") ?? 0)}, {health}"));
            }
        });
        Try(() =>
        {
            foreach (var p in Wmi.Query(Wmi.RootWmi, "SELECT PredictFailure FROM MSStorageDriver_FailurePredictStatus"))
                l.Add(new("diag_smart".L(), Wmi.Bool(p, "PredictFailure") == true ? Loc.T("diag_smart_fail") : Loc.T("diag_smart_ok")));
        });
        Try(() =>
        {
            using var s = new ManagementObjectSearcher(Wmi.Storage, "SELECT * FROM MSFT_PhysicalDisk");
            foreach (var o in s.Get())
            {
                using var disk = (ManagementObject)o;
                using var rel = disk.GetRelated("MSFT_StorageReliabilityCounter");
                foreach (var r in rel)
                {
                    using var ro = (ManagementObject)r;
                    var wear = ro["Wear"]; var hours = ro["PowerOnHours"]; var temp = ro["Temperature"];
                    if (wear != null) l.Add(new("diag_wear".L(), $"{wear}%"));
                    if (hours != null) l.Add(new("diag_poh".L(), $"{hours} h"));
                    if (temp != null) l.Add(new("diag_temp".L(), $"{temp} °C"));
                }
            }
        });
        try
        {
            var di = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            l.Add(new("diag_sysdrive".L(), $"{Fmt.Bytes(di.AvailableFreeSpace)} free of {Fmt.Bytes(di.TotalSize)}"));
        }
        catch { }
        if (l.Count == 0) l.Add(new(NA, ""));
        return l;
    }

    private static List<DiagItem> WindowsStatus()
    {
        var l = new List<DiagItem> { new("diag_winver".L(), WindowsInfo.Describe()) };
        Try(() =>
        {
            var rows = Wmi.Query(Wmi.CimV2, "SELECT LicenseStatus, Name FROM SoftwareLicensingProduct WHERE ApplicationId='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL");
            if (rows.Count > 0)
            {
                var st = Wmi.Long(rows[0], "LicenseStatus") switch
                {
                    1 => Loc.T("diag_act_ok"), 0 => Loc.T("diag_act_none"), 2 or 3 or 4 or 5 => Loc.T("diag_act_grace"),
                    6 => Loc.T("diag_act_notif"), _ => NA,
                };
                l.Add(new("diag_activation".L(), st));
            }
            else l.Add(new("diag_activation".L(), NA));
        });
        Try(() =>
        {
            using var sc = new ServiceController("wuauserv");
            l.Add(new("diag_wu_service".L(), $"{sc.Status} ({sc.StartType})"));
        });
        Try(() =>
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\Results\Install");
            var t = k?.GetValue("LastSuccessTime") as string;
            l.Add(new("diag_wu_last".L(), t ?? NA));
        });
        Try(() =>
        {
            using var a = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            using var b = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            l.Add(new("diag_reboot".L(), a != null || b != null ? Loc.T("diag_yes") : Loc.T("diag_no")));
        });
        Try(() =>
        {
            var fixes = Wmi.Query(Wmi.CimV2, "SELECT HotFixID, InstalledOn FROM Win32_QuickFixEngineering");
            l.Add(new("diag_hotfix_count".L(), fixes.Count.ToString()));
        });
        return l;
    }

    private static List<DiagItem> Network()
    {
        var l = new List<DiagItem>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var ip = n.GetIPProperties().UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.Address;
            var speed = n.Speed > 0 ? $"{n.Speed / 1_000_000} Mbps" : "";
            l.Add(new(n.Name, $"{n.OperationalStatus}, {n.NetworkInterfaceType} {speed} {ip}".Trim()));
        }
        l.Add(new("diag_internet".L(), NetworkInterface.GetIsNetworkAvailable() ? Loc.T("diag_yes") : Loc.T("diag_no")));
        return l;
    }

    // netsh output is localised, so values are shown with the labels Windows itself printed.
    private static async Task<List<DiagItem>> WifiAsync(CancellationToken ct)
    {
        var l = new List<DiagItem>();
        var r = await ProcessRunner.RunAsync("netsh.exe", "wlan show interfaces", 10000, ct).ConfigureAwait(false);
        if (!r.Success) { l.Add(new(NA, Loc.T("diag_wifi_none"))); return l; }
        foreach (var line in r.StdOut.Split('\n'))
        {
            var idx = line.IndexOf(" : ", StringComparison.Ordinal);
            if (idx < 0) continue;
            var key = line[..idx].Trim(); var val = line[(idx + 3)..].Trim();
            if (key.Length == 0 || val.Length == 0) continue;
            if (Regex.IsMatch(key, "(?i)^(GUID|Physical address|物理アドレス)")) continue; // skip hardware identifiers in reports
            l.Add(new(key, val));
        }
        if (l.Count == 0) l.Add(new(NA, Loc.T("diag_wifi_none")));
        return l;
    }

    private static List<DiagItem> Drivers()
    {
        var l = new List<DiagItem>();
        var classes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "DISPLAY", "NET", "BLUETOOTH", "MEDIA", "CAMERA", "HIDCLASS", "SYSTEM", "FIRMWARE" };
        var rows = Wmi.Query(Wmi.CimV2, "SELECT DeviceName, DriverVersion, DriverDate, Manufacturer, DeviceClass FROM Win32_PnPSignedDriver WHERE DeviceName IS NOT NULL");
        foreach (var d in rows
            .Where(d => classes.Contains(Wmi.Str(d, "DeviceClass") ?? ""))
            .Where(d => (Wmi.Str(d, "Manufacturer") ?? "").Length > 0 && !(Wmi.Str(d, "Manufacturer") ?? "").Equals("Microsoft", StringComparison.OrdinalIgnoreCase)
                        || (Wmi.Str(d, "DeviceClass") ?? "") is "DISPLAY" or "NET" or "BLUETOOTH" or "MEDIA")
            .OrderBy(d => Wmi.Str(d, "DeviceClass")).ThenBy(d => Wmi.Str(d, "DeviceName")).Take(60))
        {
            string date = "?";
            try { var ds = Wmi.Str(d, "DriverDate"); if (ds != null) date = ManagementDateTimeConverter.ToDateTime(ds).ToString("yyyy-MM-dd"); } catch { }
            l.Add(new(Wmi.Str(d, "DeviceName") ?? "?", $"{Wmi.Str(d, "DriverVersion")} · {date} · {Wmi.Str(d, "Manufacturer")}"));
        }
        if (l.Count == 0) l.Add(new(NA, ""));
        return l;
    }

    private static void Try(Action a) { try { a(); } catch { } }

    // ---------- export ----------

    public static string ToText(IEnumerable<DiagSection> sections)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Surface Studio Pro — diagnostic report");
        sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine("All data was read locally from this device. Nothing was uploaded.");
        foreach (var s in sections)
        {
            sb.AppendLine().AppendLine($"== {s.Title} ==");
            foreach (var i in s.Items) sb.AppendLine($"{i.Label}: {i.Value}");
        }
        return sb.ToString();
    }

    public static string ToJson(IEnumerable<DiagSection> sections)
        => JsonSerializer.Serialize(new { generated = DateTime.Now, sections }, new JsonSerializerOptions { WriteIndented = true });

    public static void Export(IEnumerable<DiagSection> sections, string path)
        => File.WriteAllText(path, path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? ToJson(sections) : ToText(sections), Encoding.UTF8);
}

internal static class LocExt
{
    public static string L(this string key) => Loc.T(key);
}
