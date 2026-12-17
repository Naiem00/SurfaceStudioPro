using System.Diagnostics;
using System.Security;
using Microsoft.Win32;
using SurfaceStudioPro.Core.Infrastructure;

namespace SurfaceStudioPro.Core.Startup;

public enum StartupSource { HkcuRun, HklmRun, HklmRun32, UserFolder, CommonFolder }

public sealed record StartupEntry(
    string Id, string Name, string Command, string? ExePath, string Publisher,
    StartupSource Source, bool Enabled, bool IsProtected, bool RequiresAdmin)
{
    public string Location => Source switch
    {
        StartupSource.HkcuRun => @"HKCU\...\Run",
        StartupSource.HklmRun => @"HKLM\...\Run",
        StartupSource.HklmRun32 => @"HKLM\...\WOW6432Node\Run",
        StartupSource.UserFolder => "Startup folder (user)",
        _ => "Startup folder (all users)",
    };
}

public interface IStartupService
{
    IReadOnlyList<StartupEntry> GetEntries();
    (bool ok, string? error) SetEnabled(StartupEntry entry, bool enabled);
}

public static class StartupSafety
{
    private static readonly string[] Keywords =
    {
        "securityhealth", "defender", "windowssecurity", "windows security", "firewall", "ctfmon", "msime", "ime",
        "audio", "realtek", "rtkaud", "waves", "bluetooth", "wireless", "wifi", "wi-fi", "touch", "surface",
        "intel", "igfx", "igcc", "nvidia", "amd", "synaptics", "elan", "hid", "windowsupdate", "windows update",
        "userinit", "explorer",
    };

    /// <summary>Entries that must never be disabled by this app: Windows components, security, input, audio, drivers.</summary>
    public static bool IsProtected(string name, string? exePath, string? publisher)
    {
        var n = name.ToLowerInvariant();
        foreach (var k in Keywords) if (n.Contains(k)) return true;
        if (!string.IsNullOrEmpty(exePath))
        {
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrEmpty(win) && exePath.StartsWith(win, StringComparison.OrdinalIgnoreCase)) return true;
            var p = exePath.ToLowerInvariant();
            foreach (var k in new[] { "securityhealth", "defender", "ctfmon", "msime", "surface" })
                if (p.Contains(k)) return true;
        }
        if (publisher != null && publisher.Contains("Microsoft Windows", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static string? ExtractExePath(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        var c = Environment.ExpandEnvironmentVariables(command.Trim());
        if (c.StartsWith('"'))
        {
            var end = c.IndexOf('"', 1);
            return end > 1 ? c[1..end] : c.Trim('"');
        }
        var idx = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0) return c[..(idx + 4)];
        var sp = c.IndexOf(' ');
        return sp > 0 ? c[..sp] : c;
    }
}

/// <summary>Lists and toggles startup entries using the same StartupApproved mechanism as Task Manager and
/// Windows Settings. It never deletes entries and never touches services or scheduled tasks.</summary>
public sealed class StartupService : IStartupService
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedBase = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public IReadOnlyList<StartupEntry> GetEntries()
    {
        var list = new List<StartupEntry>();
        ReadRun(list, RegistryHive.CurrentUser, RegistryView.Registry64, StartupSource.HkcuRun, "Run");
        ReadRun(list, RegistryHive.LocalMachine, RegistryView.Registry64, StartupSource.HklmRun, "Run");
        ReadRun(list, RegistryHive.LocalMachine, RegistryView.Registry32, StartupSource.HklmRun32, "Run32");
        ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), StartupSource.UserFolder);
        ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), StartupSource.CommonFolder);
        return list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static RegistryHive HiveOf(StartupSource s) => s is StartupSource.HkcuRun or StartupSource.UserFolder
        ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;

    private static string ApprovedSubKey(StartupSource s) => s switch
    {
        StartupSource.HklmRun32 => "Run32",
        StartupSource.UserFolder or StartupSource.CommonFolder => "StartupFolder",
        _ => "Run",
    };

    private static bool IsEnabled(StartupSource s, string valueName)
    {
        try
        {
            using var bk = RegistryKey.OpenBaseKey(HiveOf(s), RegistryView.Registry64);
            using var k = bk.OpenSubKey(ApprovedBase + ApprovedSubKey(s));
            if (k?.GetValue(valueName) is byte[] b && b.Length > 0) return (b[0] & 1) == 0; // odd first byte = disabled
        }
        catch { }
        return true;
    }

    private static string Publisher(string? exe)
    {
        try
        {
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
            {
                var c = FileVersionInfo.GetVersionInfo(exe).CompanyName;
                if (!string.IsNullOrWhiteSpace(c)) return c.Trim();
            }
        }
        catch { }
        return "";
    }

    private static void ReadRun(List<StartupEntry> list, RegistryHive hive, RegistryView view, StartupSource src, string approvedKey)
    {
        try
        {
            using var bk = RegistryKey.OpenBaseKey(hive, view);
            using var k = bk.OpenSubKey(RunPath);
            if (k == null) return;
            foreach (var name in k.GetValueNames())
            {
                var cmd = k.GetValue(name)?.ToString() ?? "";
                if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(cmd)) continue;
                var exe = StartupSafety.ExtractExePath(cmd);
                var pub = Publisher(exe);
                list.Add(new StartupEntry($"{src}|{name}", name, cmd, exe, pub, src,
                    IsEnabled(src, name), StartupSafety.IsProtected(name, exe, pub), hive == RegistryHive.LocalMachine));
            }
        }
        catch { }
    }

    private static string? ResolveShortcut(string lnk)
    {
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return null;
            dynamic shell = Activator.CreateInstance(t)!;
            dynamic sc = shell.CreateShortcut(lnk);
            string target = sc.TargetPath;
            return string.IsNullOrWhiteSpace(target) ? null : target;
        }
        catch { return null; }
    }

    private static void ReadFolder(List<StartupEntry> list, string dir, StartupSource src)
    {
        try
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            foreach (var f in Directory.EnumerateFiles(dir))
            {
                var file = Path.GetFileName(f);
                if (file.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                var exe = f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ResolveShortcut(f) : f;
                var pub = Publisher(exe);
                var name = Path.GetFileNameWithoutExtension(f);
                list.Add(new StartupEntry($"{src}|{file}", name, f, exe, pub, src,
                    IsEnabled(src, file), StartupSafety.IsProtected(name, exe, pub), src == StartupSource.CommonFolder));
            }
        }
        catch { }
    }

    public (bool ok, string? error) SetEnabled(StartupEntry entry, bool enabled)
    {
        if (entry.IsProtected) return (false, "protected");
        try
        {
            var valueName = entry.Source is StartupSource.UserFolder or StartupSource.CommonFolder
                ? Path.GetFileName(entry.Command) : entry.Name;
            using var bk = RegistryKey.OpenBaseKey(HiveOf(entry.Source), RegistryView.Registry64);
            using var k = bk.CreateSubKey(ApprovedBase + ApprovedSubKey(entry.Source), true);
            var data = new byte[12];
            if (enabled) data[0] = 2;
            else { data[0] = 3; BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4); }
            k.SetValue(valueName, data, RegistryValueKind.Binary);
            return (true, null);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            return (false, "admin");
        }
        catch (Exception ex) { return (false, ex.Message); }
    }
}
