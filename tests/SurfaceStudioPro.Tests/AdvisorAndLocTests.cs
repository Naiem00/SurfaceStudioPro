using SurfaceStudioPro.Core.Advisor;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;

namespace SurfaceStudioPro.Tests;

[Collection("Loc")]
public class AdvisorTests
{
    private static readonly IReadOnlyList<(string, long)> None = Array.Empty<(string, long)>();

    private static AdvisorInput Input(double cpu = 10, double ram = 40, double diskPct = 50, long diskFree = 100L << 30,
        bool hasBattery = true, double? health = 90, int? pct = 80, bool ac = true, long browser = 0,
        int startup = 2, long temp = 0, string? profile = null, IReadOnlyList<(string, long)>? heavy = null)
        => new(cpu, ram, 8UL << 30, diskPct, diskFree, hasBattery, health, pct, ac, heavy ?? None, browser, startup, temp, profile);

    private static HashSet<string> Ids(AdvisorInput i) { Loc.Instance.SetLanguage("en"); return AdvisorEngine.Evaluate(i).Select(r => r.Id).ToHashSet(); }

    [Fact] public void Healthy_system_gets_the_all_clear() => Assert.Equal(new[] { "healthy" }, Ids(Input()).ToArray());
    [Fact] public void High_ram() => Assert.Contains("ram-high", Ids(Input(ram: 88)));
    [Fact] public void Critical_ram_replaces_high() { var ids = Ids(Input(ram: 95)); Assert.Contains("ram-critical", ids); Assert.DoesNotContain("ram-high", ids); }
    [Fact] public void High_cpu() => Assert.Contains("cpu-high", Ids(Input(cpu: 90)));
    [Fact] public void Low_disk_by_percent() => Assert.Contains("disk-low", Ids(Input(diskPct: 12, diskFree: 40L << 30)));
    [Fact] public void Critical_disk_by_absolute_size() => Assert.Contains("disk-critical", Ids(Input(diskPct: 30, diskFree: 5L << 30)));
    [Fact] public void Poor_battery_recommends_replacement() => Assert.Contains("battery-replace", Ids(Input(health: 55)));
    [Fact] public void Degraded_battery_warns() => Assert.Contains("battery-degraded", Ids(Input(health: 72)));
    [Fact] public void Unknown_battery_health_raises_no_battery_warning()
    { var ids = Ids(Input(health: null)); Assert.DoesNotContain("battery-replace", ids); Assert.DoesNotContain("battery-degraded", ids); }
    [Fact] public void No_battery_means_no_battery_rules() => Assert.DoesNotContain("battery-replace", Ids(Input(hasBattery: false, health: 30)));
    [Fact] public void Low_battery_off_charger_suggests_saver() => Assert.Contains("battery-low", Ids(Input(pct: 12, ac: false)));
    [Fact] public void Browser_memory() => Assert.Contains("browser-heavy", Ids(Input(browser: 3L << 30)));
    [Fact] public void Heavy_app() => Assert.Contains("heavy:Foo", Ids(Input(heavy: new[] { ("Foo", 1L << 30) })));
    [Fact] public void Many_startup_apps() => Assert.Contains("startup-many", Ids(Input(startup: 12)));
    [Fact] public void Large_temp() => Assert.Contains("temp-large", Ids(Input(temp: 700L << 20)));
    [Fact] public void Worn_battery_unplugged_suggests_saver_profile() => Assert.Contains("profile-saver", Ids(Input(health: 70, ac: false, pct: 60)));
    [Fact] public void Plugged_in_under_load_suggests_turbo() => Assert.Contains("profile-turbo", Ids(Input(cpu: 70, ac: true)));
    [Fact] public void Turbo_not_suggested_when_already_active() => Assert.DoesNotContain("profile-turbo", Ids(Input(cpu: 70, ac: true, profile: "turbo")));

    [Fact]
    public void Results_are_ordered_most_severe_first()
    {
        Loc.Instance.SetLanguage("en");
        var r = AdvisorEngine.Evaluate(Input(ram: 95, startup: 12));
        Assert.Equal(Severity.Critical, r[0].Severity);
    }
}

[Collection("Loc")]
public class LocalizationTests
{
    [Fact]
    public void English_and_Japanese_define_exactly_the_same_keys()
    {
        Assert.Empty(Strings.En.Keys.Except(Strings.Ja.Keys));
        Assert.Empty(Strings.Ja.Keys.Except(Strings.En.Keys));
    }

    [Fact]
    public void Placeholders_match_between_languages()
    {
        foreach (var (k, en) in Strings.En)
        {
            var a = System.Text.RegularExpressions.Regex.Matches(en, @"\{(\d)\}").Select(m => m.Value).Distinct().OrderBy(x => x);
            var b = System.Text.RegularExpressions.Regex.Matches(Strings.Ja[k], @"\{(\d)\}").Select(m => m.Value).Distinct().OrderBy(x => x);
            Assert.True(a.SequenceEqual(b), $"placeholder mismatch in '{k}'");
        }
    }

    [Fact]
    public void No_value_is_empty_and_japanese_is_really_translated()
    {
        foreach (var (k, v) in Strings.En) Assert.False(string.IsNullOrWhiteSpace(v), k);
        var translated = Strings.Ja.Count(kv => kv.Value != Strings.En[kv.Key]);
        Assert.True(translated > Strings.En.Count * 0.9);
    }

    [Fact]
    public void Switching_language_changes_text_and_raises_change_notifications()
    {
        var changes = new List<string?>();
        Loc.Instance.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        Loc.Instance.SetLanguage("ja");
        Assert.Equal("ダッシュボード", Loc.T("nav_dashboard"));
        Loc.Instance.SetLanguage("en");
        Assert.Equal("Dashboard", Loc.T("nav_dashboard"));
        Assert.Contains("Item[]", changes);
        Assert.Contains("Language", changes);
    }

    [Fact]
    public void Unknown_keys_fall_back_to_the_key_and_bad_formats_do_not_throw()
    {
        Loc.Instance.SetLanguage("en");
        Assert.Equal("no_such_key", Loc.T("no_such_key"));
        Assert.Equal("no_such_key", Loc.F("no_such_key", 1, 2));   // missing key + extra args: no exception
    }
}

public class InfrastructureTests
{
    [Theory]
    [InlineData(0L, "0 B")] [InlineData(1023L, "1023 B")] [InlineData(1024L, "1 KB")]
    [InlineData(1536L, "1.5 KB")] [InlineData(1073741824L, "1 GB")]
    public void Bytes_format(long b, string expected) => Assert.Equal(expected, Fmt.Bytes(b));

    [Fact]
    public void Audit_log_appends_reads_back_and_never_throws()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ssp-audit-" + Guid.NewGuid().ToString("N"));
        try
        {
            var log = new AuditLog(new AppPaths(dir));
            log.Write("test", "first\nsecond line");
            log.Write("test", "third");
            var lines = log.ReadTail(10);
            Assert.Equal(2, lines.Count);
            Assert.Contains("first second line", lines[0]);
            Assert.Single(log.ReadTail(1));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Settings_round_trip_and_survive_corruption()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ssp-set-" + Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new AppPaths(dir); paths.Ensure();
            var s = new SettingsService(paths);
            s.Current.Language = "ja"; s.Current.Theme = "light"; s.Save();
            Assert.Equal("ja", new SettingsService(paths).Current.Language);
            File.WriteAllText(paths.SettingsFile, "{ this is not json");
            Assert.Equal("auto", new SettingsService(paths).Current.Language);   // falls back to defaults
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Backup_store_lists_active_sessions_oldest_first()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ssp-bk-" + Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new AppPaths(dir); paths.Ensure();
            var store = new SurfaceStudioPro.Core.Boost.BackupStore(paths);
            var a = store.Begin("boost", "a"); var b = store.Begin("profile", "b");
            b.Undone = true; store.Save(b);
            Assert.Single(store.Active("boost")); Assert.Empty(store.Active("profile"));
            Assert.Equal(2, store.List().Count);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
