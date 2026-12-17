using Microsoft.Win32;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;
using SurfaceStudioPro.Core.Monitoring;
using SurfaceStudioPro.Core.Startup;
using SurfaceStudioPro.Core.Storage;

namespace SurfaceStudioPro.Core.Boost;

public sealed class ProposedChange
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string What { get; init; } = "";
    public string Benefit { get; init; } = "";
    public string SideEffects { get; init; } = "";
    public bool RequiresAdmin { get; init; }
    public bool Reversible { get; init; } = true;
    public bool SelectedByDefault { get; init; } = true;
    public Func<CancellationToken, Task<List<ChangeRecord>>> ApplyAsync { get; init; } = _ => Task.FromResult(new List<ChangeRecord>());
}

public sealed record Finding(string Id, string Severity, string Title, string Detail, string? ProcessName = null);
public sealed class BoostPlan
{
    public List<ProposedChange> Changes { get; } = new();
    public List<Finding> Findings { get; } = new();
}
public sealed record BoostResult(List<string> Applied, List<string> Failed, long BytesFreed);

public sealed class BoostEngine
{
    public const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private readonly IStartupService _startup;
    private readonly IVisualEffects _fx;
    private readonly IPowerCfg _power;
    private readonly IBrightnessService _brightness;
    private readonly BackupStore _backups;
    private readonly AuditLog _audit;
    private readonly StorageService _storage;
    private readonly string _personalizeKey;

    public BoostEngine(IStartupService startup, IVisualEffects fx, IPowerCfg power, IBrightnessService brightness,
        BackupStore backups, AuditLog audit, StorageService storage, string? personalizeKey = null)
    {
        _startup = startup; _fx = fx; _power = power; _brightness = brightness;
        _backups = backups; _audit = audit; _storage = storage; _personalizeKey = personalizeKey ?? PersonalizeKey;
    }

    // ---------- analysis ----------

    public async Task<BoostPlan> AnalyzeAsync(CancellationToken ct = default)
    {
        var plan = await Task.Run(() =>
        {
            var p = new BoostPlan();
            p.Changes.AddRange(VisualEffectChanges());
            AddStartupChanges(p);
            AddProcessFindings(p);
            return p;
        }, ct).ConfigureAwait(false);

        // temp files
        try
        {
            var cats = await _storage.ScanAsync(false, null, ct).ConfigureAwait(false);
            var temp = cats.Where(c => !c.IsRecycleBin && c.Bytes > 0 && !c.RequiresAdmin).ToList();
            var total = temp.Sum(c => c.Bytes);
            if (total > 0)
            {
                plan.Changes.Add(new ProposedChange
                {
                    Id = "temp-cleanup",
                    Title = Loc.T("boost_temp_title"),
                    What = Loc.F("boost_temp_what", Fmt.Bytes(total), temp.Sum(c => c.Files.Count)),
                    Benefit = Loc.T("boost_temp_benefit"),
                    SideEffects = Loc.T("boost_temp_side"),
                    Reversible = false,
                    SelectedByDefault = total > 50L * 1024 * 1024,
                    ApplyAsync = async c =>
                    {
                        await _storage.CleanAsync(temp, c).ConfigureAwait(false);
                        return new List<ChangeRecord>();
                    },
                });
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }
        return plan;
    }

    /// <summary>Transparency and animation reductions. Only proposed when currently enabled.</summary>
    public List<ProposedChange> VisualEffectChanges()
    {
        var list = new List<ProposedChange>();
        int? transparency = null;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(_personalizeKey);
            if (k?.GetValue("EnableTransparency") is int t) transparency = t;
        }
        catch { }

        if (transparency != 0)
            list.Add(new ProposedChange
            {
                Id = "fx-transparency", Title = Loc.T("fx_transparency_title"), What = Loc.T("fx_transparency_what"),
                Benefit = Loc.T("fx_transparency_benefit"), SideEffects = Loc.T("fx_transparency_side"),
                ApplyAsync = _ => Task.FromResult(SetTransparency(false)),
            });

        bool anim = true, minAnim = true;
        try { anim = _fx.GetClientAreaAnimation(); minAnim = _fx.GetMinAnimate(); } catch { }

        if (anim)
            list.Add(new ProposedChange
            {
                Id = "fx-animations", Title = Loc.T("fx_anim_title"), What = Loc.T("fx_anim_what"),
                Benefit = Loc.T("fx_anim_benefit"), SideEffects = Loc.T("fx_anim_side"),
                ApplyAsync = _ =>
                {
                    var rec = new ChangeRecord { Kind = "client-animation", Target = "SPI_CLIENTAREAANIMATION", Previous = "1", ExistedBefore = true, Description = "Animation effects off" };
                    _fx.SetClientAreaAnimation(false);
                    return Task.FromResult(new List<ChangeRecord> { rec });
                },
            });

        if (minAnim)
            list.Add(new ProposedChange
            {
                Id = "fx-minanimate", Title = Loc.T("fx_min_title"), What = Loc.T("fx_min_what"),
                Benefit = Loc.T("fx_min_benefit"), SideEffects = Loc.T("fx_min_side"),
                ApplyAsync = _ =>
                {
                    var rec = new ChangeRecord { Kind = "min-animate", Target = "SPI_ANIMATION", Previous = "1", ExistedBefore = true, Description = "Window min/max animation off" };
                    _fx.SetMinAnimate(false);
                    return Task.FromResult(new List<ChangeRecord> { rec });
                },
            });
        return list;
    }

    private List<ChangeRecord> SetTransparency(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(_personalizeKey, true);
        var existed = k.GetValue("EnableTransparency") is int;
        var prev = existed ? ((int)k.GetValue("EnableTransparency")!).ToString() : null;
        k.SetValue("EnableTransparency", on ? 1 : 0, RegistryValueKind.DWord);
        BroadcastSettingChange();
        return new List<ChangeRecord>
        {
            new() { Kind = "registry-dword", Target = _personalizeKey + "|EnableTransparency", Previous = prev,
                    ExistedBefore = existed, Description = "Transparency effects off" },
        };
    }

    private void AddStartupChanges(BoostPlan plan)
    {
        IReadOnlyList<StartupEntry> entries;
        try { entries = _startup.GetEntries(); } catch { return; }
        var candidates = entries.Where(e => e.Enabled && !e.IsProtected).ToList();
        if (candidates.Count > 6)
            plan.Findings.Add(new Finding("startup-many", "warning", Loc.T("find_startup_title"),
                Loc.F("find_startup_detail", candidates.Count)));
        foreach (var e in candidates)
        {
            var entry = e;
            plan.Changes.Add(new ProposedChange
            {
                Id = "startup:" + entry.Id,
                Title = Loc.F("boost_startup_title", entry.Name),
                What = Loc.F("boost_startup_what", entry.Name, string.IsNullOrEmpty(entry.Publisher) ? "?" : entry.Publisher),
                Benefit = Loc.T("boost_startup_benefit"),
                SideEffects = Loc.T("boost_startup_side"),
                RequiresAdmin = entry.RequiresAdmin,
                SelectedByDefault = false, // user must opt in per app
                ApplyAsync = _ =>
                {
                    var (ok, err) = _startup.SetEnabled(entry, false);
                    if (!ok) throw new InvalidOperationException(err ?? "failed");
                    return Task.FromResult(new List<ChangeRecord>
                    {
                        new() { Kind = "startup", Target = entry.Id, Previous = "1", ExistedBefore = true, Description = "Startup disabled: " + entry.Name },
                    });
                },
            });
        }
    }

    private static void AddProcessFindings(BoostPlan plan)
    {
        try
        {
            var (total, _) = new SystemMonitor().SampleMemory();
            foreach (var b in ProcessAnalyzer.BrowserMemory())
            {
                if (b.Bytes >= 1L << 30 || (total > 0 && b.Bytes > (long)total / 4))
                    plan.Findings.Add(new Finding("browser:" + b.Name, "warning", Loc.F("find_browser_title", b.Name),
                        Loc.F("find_browser_detail", Fmt.Bytes(b.Bytes), b.ProcessCount), b.Name));
            }
            foreach (var p in ProcessAnalyzer.Aggregated(8))
            {
                if (p.IsProtected || p.WorkingSetBytes < 500L * 1024 * 1024) continue;
                if (plan.Findings.Any(f => f.ProcessName == p.Name)) continue;
                plan.Findings.Add(new Finding("proc:" + p.Name, "info", Loc.F("find_heavy_title", p.Name),
                    Loc.F("find_heavy_detail", Fmt.Bytes(p.WorkingSetBytes)), p.Name));
            }
        }
        catch { }
    }

    // ---------- apply / undo ----------

    public BackupSession BeginSession(string kind, string label) => _backups.Begin(kind, label);

    public void Record(BackupSession s, IEnumerable<ChangeRecord> records)
    {
        s.Changes.AddRange(records);
        _backups.Save(s); // persist immediately so a crash can still be undone
    }

    public async Task<BoostResult> ApplyAsync(IReadOnlyList<ProposedChange> selected, CancellationToken ct = default)
    {
        var session = BeginSession("boost", "Smart Boost");
        var applied = new List<string>(); var failed = new List<string>();
        foreach (var change in selected)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var records = await change.ApplyAsync(ct).ConfigureAwait(false);
                Record(session, records);
                applied.Add(change.Title);
                _audit.Write("boost", "applied: " + change.Title);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                failed.Add($"{change.Title}: {ex.Message}");
                _audit.Write("boost", $"FAILED: {change.Title}: {ex.Message}");
            }
        }
        if (session.Changes.Count == 0) { session.Undone = true; _backups.Save(session); }
        return new BoostResult(applied, failed, 0);
    }

    public IReadOnlyList<BackupSession> ActiveSessions(string kind) => _backups.Active(kind);

    /// <summary>Reverts every un-undone session of the given kind, newest first. Returns (reverted, failed).</summary>
    public async Task<(int reverted, List<string> errors)> UndoAsync(string kind)
    {
        int reverted = 0; var errors = new List<string>();
        foreach (var s in _backups.Active(kind).OrderByDescending(x => x.CreatedAt))
        {
            bool allOk = true;
            foreach (var r in Enumerable.Reverse(s.Changes))
            {
                try { await RevertAsync(r).ConfigureAwait(false); reverted++; _audit.Write("undo", r.Description); }
                catch (Exception ex) { allOk = false; errors.Add($"{r.Description}: {ex.Message}"); }
            }
            if (allOk) { s.Undone = true; _backups.Save(s); }
        }
        return (reverted, errors);
    }

    private async Task RevertAsync(ChangeRecord r)
    {
        switch (r.Kind)
        {
            case "registry-dword":
            {
                var parts = r.Target.Split('|');
                using var k = Registry.CurrentUser.CreateSubKey(parts[0], true);
                if (r.ExistedBefore && int.TryParse(r.Previous, out var v)) k.SetValue(parts[1], v, RegistryValueKind.DWord);
                else k.DeleteValue(parts[1], false);
                BroadcastSettingChange();
                break;
            }
            case "client-animation": _fx.SetClientAreaAnimation(r.Previous == "1"); break;
            case "min-animate": _fx.SetMinAnimate(r.Previous == "1"); break;
            case "startup":
            {
                var entry = _startup.GetEntries().FirstOrDefault(e => e.Id == r.Target);
                if (entry == null) break; // entry no longer exists: nothing to restore
                var (ok, err) = _startup.SetEnabled(entry, r.Previous == "1");
                if (!ok) throw new InvalidOperationException(err ?? "failed");
                break;
            }
            case "power-scheme":
                if (!string.IsNullOrEmpty(r.Previous)) await _power.SetActiveAsync(r.Previous).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(r.Extra)) await _power.DeleteAsync(r.Extra).ConfigureAwait(false);
                break;
            case "brightness":
                if (int.TryParse(r.Previous, out var b)) _brightness.Set(b);
                break;
            default: throw new InvalidOperationException("unknown change kind " + r.Kind);
        }
    }

    internal static void BroadcastSettingChange()
    {
        try { Native.SendMessageTimeout((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 150, out _); } catch { }
    }
}
