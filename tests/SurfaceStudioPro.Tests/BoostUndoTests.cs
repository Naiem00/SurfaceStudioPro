using Microsoft.Win32;
using SurfaceStudioPro.Core.Boost;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Profiles;
using SurfaceStudioPro.Core.Startup;
using SurfaceStudioPro.Core.Storage;

namespace SurfaceStudioPro.Tests;

public sealed class BoostFixture : IDisposable
{
    public string Dir = Path.Combine(Path.GetTempPath(), "ssp-boost-" + Guid.NewGuid().ToString("N"));
    public string RegKey = @"Software\SurfaceStudioProTests\" + Guid.NewGuid().ToString("N");
    internal FakeStartup Startup = new();
    internal FakeFx Fx = new();
    internal FakePower Power = new();
    internal FakeBrightness Brightness = new();
    public AuditLog Audit;
    public BackupStore Backups;
    public BoostEngine Engine;
    public ProfileService Profiles;

    public BoostFixture()
    {
        var paths = new AppPaths(Dir); paths.Ensure();
        Audit = new AuditLog(paths);
        Backups = new BackupStore(paths);
        Engine = new BoostEngine(Startup, Fx, Power, Brightness, Backups, Audit, new StorageService(Audit), RegKey);
        Profiles = new ProfileService(Power, Engine, Brightness, Audit);
    }

    public void SetTransparency(int? v)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RegKey, true);
        if (v.HasValue) k.SetValue("EnableTransparency", v.Value, RegistryValueKind.DWord); else k.DeleteValue("EnableTransparency", false);
    }
    public int? Transparency()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RegKey);
        return k?.GetValue("EnableTransparency") as int?;
    }
    public void Dispose()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\SurfaceStudioProTests", false); } catch { }
        try { Directory.Delete(Dir, true); } catch { }
    }
}

public class BoostUndoTests
{
    [Fact]
    public async Task Apply_then_undo_restores_registry_and_animations()
    {
        using var f = new BoostFixture();
        f.SetTransparency(1); f.Fx.Anim = true; f.Fx.Min = true;

        var changes = f.Engine.VisualEffectChanges();
        Assert.Equal(3, changes.Count);
        var r = await f.Engine.ApplyAsync(changes);
        Assert.Equal(3, r.Applied.Count); Assert.Empty(r.Failed);
        Assert.Equal(0, f.Transparency()); Assert.False(f.Fx.Anim); Assert.False(f.Fx.Min);
        Assert.Single(f.Engine.ActiveSessions("boost"));

        var (reverted, errors) = await f.Engine.UndoAsync("boost");
        Assert.Equal(3, reverted); Assert.Empty(errors);
        Assert.Equal(1, f.Transparency()); Assert.True(f.Fx.Anim); Assert.True(f.Fx.Min);
        Assert.Empty(f.Engine.ActiveSessions("boost"));
    }

    [Fact]
    public async Task Undo_deletes_value_that_did_not_exist_before()
    {
        using var f = new BoostFixture();
        f.SetTransparency(null);
        var t = f.Engine.VisualEffectChanges().First(c => c.Id == "fx-transparency");
        await f.Engine.ApplyAsync(new[] { t });
        Assert.Equal(0, f.Transparency());
        await f.Engine.UndoAsync("boost");
        Assert.Null(f.Transparency());
    }

    [Fact]
    public void Already_reduced_effects_are_not_proposed()
    {
        using var f = new BoostFixture();
        f.SetTransparency(0); f.Fx.Anim = false; f.Fx.Min = false;
        Assert.Empty(f.Engine.VisualEffectChanges());
    }

    [Fact]
    public async Task Backup_survives_a_new_engine_instance()
    {
        using var f = new BoostFixture();
        f.SetTransparency(1);
        await f.Engine.ApplyAsync(f.Engine.VisualEffectChanges());
        // simulate app restart: brand-new store/engine reading the same folder
        var paths = new AppPaths(f.Dir);
        var engine2 = new BoostEngine(f.Startup, f.Fx, f.Power, f.Brightness, new BackupStore(paths), f.Audit, new StorageService(f.Audit), f.RegKey);
        Assert.Single(engine2.ActiveSessions("boost"));
        await engine2.UndoAsync("boost");
        Assert.Equal(1, f.Transparency());
    }

    [Fact]
    public async Task Startup_change_is_reversible_and_protected_entries_are_never_proposed()
    {
        using var f = new BoostFixture();
        f.Startup.Entries.Add(new StartupEntry("HkcuRun|Spotify", "Spotify", "s.exe", "s.exe", "Spotify AB", StartupSource.HkcuRun, true, false, false));
        f.Startup.Entries.Add(new StartupEntry("HkcuRun|SecurityHealth", "SecurityHealth", "x", "x", "Microsoft", StartupSource.HkcuRun, true, true, false));
        var plan = await f.Engine.AnalyzeAsync();
        var startupChanges = plan.Changes.Where(c => c.Id.StartsWith("startup:")).ToList();
        Assert.Single(startupChanges);
        Assert.Equal("startup:HkcuRun|Spotify", startupChanges[0].Id);
        Assert.False(startupChanges[0].SelectedByDefault);   // opt-in only

        await f.Engine.ApplyAsync(startupChanges);
        Assert.False(f.Startup.Entries.First(e => e.Name == "Spotify").Enabled);
        Assert.True(f.Startup.Entries.First(e => e.Name == "SecurityHealth").Enabled);
        await f.Engine.UndoAsync("boost");
        Assert.True(f.Startup.Entries.First(e => e.Name == "Spotify").Enabled);
    }

    [Fact]
    public async Task Failed_change_is_reported_and_does_not_block_others()
    {
        using var f = new BoostFixture();
        f.SetTransparency(1);
        var good = f.Engine.VisualEffectChanges().First(c => c.Id == "fx-transparency");
        var bad = new ProposedChange { Id = "bad", Title = "bad", ApplyAsync = _ => throw new InvalidOperationException("boom") };
        var r = await f.Engine.ApplyAsync(new[] { bad, good });
        Assert.Single(r.Failed); Assert.Single(r.Applied);
        Assert.Equal(0, f.Transparency());
    }

    [Fact]
    public async Task Everything_applied_is_written_to_the_audit_log()
    {
        using var f = new BoostFixture();
        f.SetTransparency(1);
        await f.Engine.ApplyAsync(f.Engine.VisualEffectChanges());
        await f.Engine.UndoAsync("boost");
        var log = string.Join("\n", f.Audit.ReadTail());
        Assert.Contains("applied", log); Assert.Contains("Transparency effects off", log);
    }
}

public class ProfileRollbackTests
{
    [Fact]
    public async Task Turbo_creates_a_scheme_and_restore_brings_back_the_original()
    {
        using var f = new BoostFixture();
        f.SetTransparency(1);
        var r = await f.Profiles.ApplyAsync(ProfileCatalog.Turbo, null);
        Assert.True(r.Success);
        Assert.StartsWith("new-guid", f.Power.Active);
        Assert.Equal("turbo", f.Profiles.ActiveProfileId());
        Assert.All(f.Power.Values, v => Assert.Contains(v.sub, ProfileCatalog.AllowedSubgroups));
        Assert.Equal(0, f.Transparency());               // turbo reduces visual effects

        var (_, errors) = await f.Profiles.RestoreOriginalAsync();
        Assert.Empty(errors);
        Assert.Equal("orig-guid", f.Power.Active);
        Assert.Single(f.Power.Deleted);                  // only the scheme this app created is deleted
        Assert.Null(f.Profiles.ActiveProfileId());
        Assert.Equal(1, f.Transparency());
    }

    [Fact]
    public async Task Switching_profiles_never_loses_the_original_plan()
    {
        using var f = new BoostFixture();
        await f.Profiles.ApplyAsync(ProfileCatalog.Turbo, null);
        await f.Profiles.ApplyAsync(ProfileCatalog.Cinema, null);
        await f.Profiles.ApplyAsync(ProfileCatalog.BatterySaver, null);
        Assert.Equal("saver", f.Profiles.ActiveProfileId());
        await f.Profiles.RestoreOriginalAsync();
        Assert.Equal("orig-guid", f.Power.Active);
        Assert.Equal(3, f.Power.Deleted.Count);
    }

    [Fact]
    public async Task Brightness_is_changed_only_when_requested_and_restored()
    {
        using var f = new BoostFixture();
        await f.Profiles.ApplyAsync(ProfileCatalog.BatterySaver, null);
        Assert.Equal(80, f.Brightness.Value);
        await f.Profiles.RestoreOriginalAsync();
        await f.Profiles.ApplyAsync(ProfileCatalog.BatterySaver, 40);
        Assert.Equal(40, f.Brightness.Value);
        await f.Profiles.RestoreOriginalAsync();
        Assert.Equal(80, f.Brightness.Value);
    }

    [Fact]
    public async Task Balanced_returns_to_windows_balanced_without_creating_schemes()
    {
        using var f = new BoostFixture();
        var r = await f.Profiles.ApplyAsync(ProfileCatalog.Balanced, null);
        Assert.True(r.Success);
        Assert.Equal(ProfileCatalog.BalancedSchemeGuid, f.Power.Active);   // SCHEME_BALANCED alias mapped by fake
        Assert.Empty(f.Power.Values);
        await f.Profiles.RestoreOriginalAsync();
        Assert.Equal("orig-guid", f.Power.Active);
    }
}
