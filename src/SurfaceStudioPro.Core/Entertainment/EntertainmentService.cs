using System.Diagnostics;
using Microsoft.Win32;
using SurfaceStudioPro.Core.Infrastructure;

namespace SurfaceStudioPro.Core.Entertainment;

public sealed record BrowserInfo(string Id, string Name, string? ExePath);

public static class BrowserLocator
{
    private static readonly (string id, string name, string exe)[] Known =
    {
        ("edge", "Microsoft Edge", "msedge.exe"), ("chrome", "Google Chrome", "chrome.exe"),
        ("firefox", "Mozilla Firefox", "firefox.exe"), ("brave", "Brave", "brave.exe"),
    };

    public static string? FindExe(string exeName)
    {
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            try
            {
                using var k = hive.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exeName}");
                var p = k?.GetValue(null) as string;
                if (!string.IsNullOrEmpty(p) && File.Exists(p.Trim('"'))) return p.Trim('"');
            }
            catch { }
        }
        return null;
    }

    public static IReadOnlyList<BrowserInfo> Detect()
    {
        var list = new List<BrowserInfo> { new("default", "Default browser", null) };
        foreach (var (id, name, exe) in Known)
        {
            var p = FindExe(exe);
            if (p != null) list.Add(new BrowserInfo(id, name, p));
        }
        return list;
    }

    public static BrowserInfo Resolve(string id)
        => Detect().FirstOrDefault(b => b.Id == id) ?? new BrowserInfo("default", "Default browser", null);
}

public static class MediaControl
{
    private const uint KeyUp = 2;
    private static void Tap(byte vk, bool extended)
    {
        var f = extended ? 1u : 0u;
        Native.keybd_event(vk, 0, f, UIntPtr.Zero);
        Native.keybd_event(vk, 0, f | KeyUp, UIntPtr.Zero);
    }
    public static void PlayPause() => Tap(0xB3, true);
    public static void Next() => Tap(0xB0, true);
    public static void Previous() => Tap(0xB1, true);
    public static void VolumeUp() => Tap(0xAF, true);
    public static void VolumeDown() => Tap(0xAE, true);
    public static void Mute() => Tap(0xAD, true);
    /// <summary>Sends F11 to the foreground window (browser fullscreen toggle).</summary>
    public static void ToggleFullscreen() => Tap(0x7A, false);
}

public sealed class EntertainmentService
{
    private readonly SettingsService _settings;
    private readonly AuditLog _audit;

    public EntertainmentService(SettingsService settings, AuditLog audit) { _settings = settings; _audit = audit; EnsureDefaults(); }

    public static List<ShortcutSetting> Defaults() => new()
    {
        new() { Id = "netflix", Title = "Netflix", Url = "https://www.netflix.com/", Protocol = "netflix" },
        new() { Id = "youtube", Title = "YouTube", Url = "https://www.youtube.com/" },
        new() { Id = "prime", Title = "Amazon Prime Video", Url = "https://www.primevideo.com/" },
        new() { Id = "spotify", Title = "Spotify", Url = "https://open.spotify.com/", Protocol = "spotify" },
        new() { Id = "disney", Title = "Disney+", Url = "https://www.disneyplus.com/", Protocol = "disneyplus" },
        new() { Id = "local", Title = "Local media player", Url = "", IsLocal = true },
    };

    private void EnsureDefaults()
    {
        var s = _settings.Current;
        foreach (var d in Defaults())
            if (!s.Shortcuts.Any(x => x.Id == d.Id)) s.Shortcuts.Add(d);
    }

    public IReadOnlyList<ShortcutSetting> Shortcuts => _settings.Current.Shortcuts;

    public void ResetShortcut(string id)
    {
        var d = Defaults().FirstOrDefault(x => x.Id == id);
        var i = _settings.Current.Shortcuts.FindIndex(x => x.Id == id);
        if (d != null && i >= 0) { _settings.Current.Shortcuts[i] = d; _settings.Save(); }
    }

    public static bool ProtocolRegistered(string? protocol)
    {
        if (string.IsNullOrEmpty(protocol)) return false;
        try { using var k = Registry.ClassesRoot.OpenSubKey(protocol); return k?.GetValue("URL Protocol") != null; }
        catch { return false; }
    }

    /// <summary>Launches an installed app (custom path or registered URL protocol) or the official site in the preferred browser.</summary>
    public bool Launch(ShortcutSetting s)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(s.AppPath) && File.Exists(s.AppPath) && (s.PreferApp || s.IsLocal))
            {
                Process.Start(new ProcessStartInfo(s.AppPath) { UseShellExecute = true });
                _audit.Write("launch", s.Title + " (app)");
                return true;
            }
            if (s.PreferApp && ProtocolRegistered(s.Protocol))
            {
                Process.Start(new ProcessStartInfo(s.Protocol + ":") { UseShellExecute = true });
                _audit.Write("launch", s.Title + " (protocol)");
                return true;
            }
            if (string.IsNullOrWhiteSpace(s.Url)) return false;
            OpenUrl(s.Url);
            _audit.Write("launch", s.Title + " (web)");
            return true;
        }
        catch { return false; }
    }

    public void OpenUrl(string url)
    {
        var b = BrowserLocator.Resolve(_settings.Current.PreferredBrowser);
        if (b.ExePath != null) Process.Start(new ProcessStartInfo(b.ExePath, $"\"{url}\"") { UseShellExecute = false });
        else Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    public void OpenMediaFile(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    /// <summary>Opens the browser's hardware-acceleration setting page so the user can verify it.</summary>
    public bool OpenBrowserAccelerationSettings()
    {
        var b = BrowserLocator.Resolve(_settings.Current.PreferredBrowser);
        var target = b.Id switch
        {
            "edge" => "edge://settings/system",
            "chrome" => "chrome://settings/system",
            "brave" => "brave://settings/system",
            "firefox" => "about:preferences#general",
            _ => null,
        };
        if (target == null)
        {
            var edge = BrowserLocator.FindExe("msedge.exe");
            if (edge == null) return false;
            Process.Start(new ProcessStartInfo(edge, "edge://settings/system") { UseShellExecute = false });
            return true;
        }
        Process.Start(new ProcessStartInfo(b.ExePath!, target) { UseShellExecute = false });
        return true;
    }
}

public static class WindowsTools
{
    public sealed record Tool(string Key, string Target, string? Args = null);

    public static readonly IReadOnlyList<Tool> Diagnostic = new List<Tool>
    {
        new("tool_taskmgr", "taskmgr.exe"), new("tool_resmon", "resmon.exe"), new("tool_perfmon", "perfmon.exe"),
        new("tool_reliability", "perfmon.exe", "/rel"), new("tool_mdsched", "mdsched.exe"), new("tool_devmgmt", "devmgmt.msc"),
        new("tool_eventvwr", "eventvwr.msc"), new("tool_msinfo", "msinfo32.exe"), new("tool_cleanmgr", "cleanmgr.exe"),
        new("tool_security", "windowsdefender:"), new("tool_update", "ms-settings:windowsupdate"),
        new("tool_troubleshoot", "ms-settings:troubleshoot"),
    };

    public static readonly IReadOnlyList<Tool> Settings = new List<Tool>
    {
        new("set_startup", "ms-settings:startupapps"), new("set_storage", "ms-settings:storagesense"),
        new("set_power", "ms-settings:powersleep"), new("set_battery", "ms-settings:batterysaver"),
        new("set_effects", "ms-settings:easeofaccess-visualeffects"), new("set_background", "ms-settings:privacy-backgroundapps"),
        new("set_focus", "ms-settings:quietmomentshome"), new("set_notifications", "ms-settings:notifications"),
    };

    public static bool Open(Tool t)
    {
        try
        {
            var psi = new ProcessStartInfo(t.Target) { UseShellExecute = true };
            if (t.Args != null) psi.Arguments = t.Args;
            Process.Start(psi);
            return true;
        }
        catch { return false; }
    }
}
