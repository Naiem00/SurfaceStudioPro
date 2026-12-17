using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Monitoring;
using SurfaceStudioPro.Core.Profiles;
using SurfaceStudioPro.Core.Startup;
using SurfaceStudioPro.Core.Storage;

namespace SurfaceStudioPro.Tests;

public class PathGuardTests
{
    private static readonly string Temp = Path.Combine(Path.GetTempPath(), "ssp-guard-root");

    [Fact] public void Allows_files_inside_approved_root()
        => Assert.True(PathGuard.IsSafeToDelete(Path.Combine(Temp, "a", "b.tmp"), new[] { Temp }, out _));

    [Fact] public void Rejects_the_root_itself()
        => Assert.False(PathGuard.IsSafeToDelete(Temp, new[] { Temp }, out _));

    [Fact] public void Rejects_paths_outside_roots()
        => Assert.False(PathGuard.IsSafeToDelete(Path.Combine(Path.GetTempPath(), "other", "x.tmp"), new[] { Temp }, out _));

    [Fact] public void Rejects_dotdot_traversal()
        => Assert.False(PathGuard.IsSafeToDelete(Path.Combine(Temp, "..", "escape.txt"), new[] { Temp }, out _));

    [Fact] public void Rejects_sibling_with_same_prefix()
        => Assert.False(PathGuard.IsSafeToDelete(Temp + "-evil" + Path.DirectorySeparatorChar + "x.tmp", new[] { Temp }, out _));

    [Theory]
    [InlineData("Login Data")] [InlineData("Cookies")] [InlineData("Local State")] [InlineData("Bookmarks")]
    [InlineData("History")] [InlineData("Extensions")] [InlineData("Network")] [InlineData("logins.json")] [InlineData("key4.db")]
    public void Rejects_browser_credentials_and_profile_data(string name)
        => Assert.False(PathGuard.IsSafeToDelete(Path.Combine(Temp, "Profile 1", name), new[] { Temp }, out _));

    [Fact]
    public void Rejects_personal_folders_even_if_listed_as_a_root()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrEmpty(docs)) return;
        Assert.False(PathGuard.IsSafeToDelete(Path.Combine(docs, "thesis.docx"), new[] { docs }, out var reason));
        Assert.Equal("personal folder", reason);
        var dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Assert.False(PathGuard.IsSafeToDelete(Path.Combine(dl, "setup.exe"), new[] { dl }, out _));
    }

    [Fact]
    public async Task Cleaner_deletes_only_listed_files_inside_roots()
    {
        var root = Path.Combine(Path.GetTempPath(), "ssp-clean-" + Guid.NewGuid().ToString("N"));
        var outside = Path.Combine(Path.GetTempPath(), "ssp-outside-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); Directory.CreateDirectory(outside);
        try
        {
            var victim = Path.Combine(root, "old.tmp"); File.WriteAllBytes(victim, new byte[1000]);
            var decoy = Path.Combine(outside, "keep.txt"); File.WriteAllBytes(decoy, new byte[500]);
            var audit = new AuditLog(new AppPaths(Path.Combine(root + "-data")));
            var svc = new StorageService(audit);
            var cat = new CleanupCategory { Id = "t", Roots = { root } };
            cat.Files.Add(new FileCandidate(victim, 1000));
            cat.Files.Add(new FileCandidate(decoy, 500));   // maliciously/accidentally included: must be refused
            var r = await svc.CleanAsync(new[] { cat }, CancellationToken.None);
            Assert.False(File.Exists(victim));
            Assert.True(File.Exists(decoy));
            Assert.Equal(1000, r.FreedBytes);
            Assert.Equal(1, r.FilesDeleted);
            Assert.Equal(1, r.FilesSkipped);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
            try { Directory.Delete(outside, true); } catch { }
            try { Directory.Delete(root + "-data", true); } catch { }
        }
    }
}

public class StartupSafetyTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --silent", "C:\\Program Files\\App\\app.exe")]
    [InlineData("C:\\Tools\\thing.exe /minimized", "C:\\Tools\\thing.exe")]
    [InlineData("C:\\Program Files\\My App\\my.exe -x", "C:\\Program Files\\My App\\my.exe")]
    public void Extracts_executable_path(string cmd, string expected)
        => Assert.Equal(expected, StartupSafety.ExtractExePath(cmd));

    [Fact] public void Extract_handles_empty() => Assert.Null(StartupSafety.ExtractExePath(" "));

    [Theory]
    [InlineData("SecurityHealth")] [InlineData("Windows Defender notification icon")] [InlineData("ctfmon")]
    [InlineData("RtkAudUService")] [InlineData("Realtek HD Audio Manager")] [InlineData("Intel Bluetooth")]
    [InlineData("SurfaceDTX")] [InlineData("TouchPoint")] [InlineData("MicrosoftIME")] [InlineData("Wi-Fi helper")]
    public void Essential_components_are_protected(string name)
        => Assert.True(StartupSafety.IsProtected(name, null, null));

    [Fact]
    public void Windows_directory_and_windows_publisher_are_protected()
    {
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.True(StartupSafety.IsProtected("Whatever", Path.Combine(win, "System32", "thing.exe"), null));
        Assert.True(StartupSafety.IsProtected("Whatever", null, "Microsoft Windows"));
    }

    [Theory] [InlineData("Spotify")] [InlineData("Discord")] [InlineData("Steam")] [InlineData("Dropbox")]
    public void Ordinary_apps_are_not_protected(string name)
        => Assert.False(StartupSafety.IsProtected(name, @"C:\Users\me\AppData\Local\" + name + ".exe", name + " Ltd"));

    [Fact]
    public void Real_service_refuses_to_toggle_protected_entries()
    {
        var e = new StartupEntry("x", "SecurityHealth", "c", null, "", StartupSource.HkcuRun, true, true, false);
        var (ok, err) = new StartupService().SetEnabled(e, false);
        Assert.False(ok); Assert.Equal("protected", err);
    }
}

public class ProcessProtectionTests
{
    [Theory]
    [InlineData("explorer")] [InlineData("MsMpEng")] [InlineData("svchost")] [InlineData("audiodg")] [InlineData("ctfmon")]
    [InlineData("TextInputHost")] [InlineData("SurfaceStudioPro")] [InlineData("winlogon")] [InlineData("dwm")]
    public void Critical_processes_are_protected(string name) => Assert.True(ProcessAnalyzer.IsProtected(name));

    [Theory] [InlineData("chrome")] [InlineData("Spotify")] [InlineData("notepad")]
    public void Ordinary_processes_can_be_closed(string name) => Assert.False(ProcessAnalyzer.IsProtected(name));

    [Fact] public void Protected_processes_are_never_closed()
    {
        Assert.Equal(0, ProcessAnalyzer.CloseGracefully("explorer"));
        Assert.Equal(0, ProcessAnalyzer.ForceClose("explorer"));
    }
}

public class ProfileSafetyTests
{
    [Fact]
    public void Profiles_only_touch_whitelisted_power_subgroups()
    {
        foreach (var p in ProfileCatalog.All)
            foreach (var s in p.Settings)
                Assert.Contains(s.Subgroup, ProfileCatalog.AllowedSubgroups);
    }

    [Fact]
    public void Four_profiles_exist_with_unique_ids()
    {
        Assert.Equal(4, ProfileCatalog.All.Count);
        Assert.Equal(4, ProfileCatalog.All.Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void Battery_saver_only_changes_battery_side_and_turbo_only_ac_side()
    {
        Assert.All(ProfileCatalog.Get(ProfileCatalog.BatterySaver).Settings, s => Assert.Null(s.Ac));
        Assert.All(ProfileCatalog.Get(ProfileCatalog.Turbo).Settings, s => Assert.Null(s.Dc));
    }

    [Fact]
    public void Profile_values_are_in_valid_ranges()
    {
        foreach (var s in ProfileCatalog.All.SelectMany(p => p.Settings))
            foreach (var v in new[] { s.Ac, s.Dc }.Where(v => v.HasValue))
                Assert.InRange(v!.Value, 0, 100000);
        foreach (var s in ProfileCatalog.All.SelectMany(p => p.Settings).Where(x => x.Setting.StartsWith("PROCTHROTTLE")))
            foreach (var v in new[] { s.Ac, s.Dc }.Where(v => v.HasValue)) Assert.InRange(v!.Value, 0, 100);
    }
}
