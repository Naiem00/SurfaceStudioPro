using SurfaceStudioPro.Core.Boost;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;

namespace SurfaceStudioPro.Core.Profiles;

/// <summary>One powercfg setting. Subgroup/setting use documented powercfg aliases. Null = leave unchanged.</summary>
public sealed record PowerSetting(string Subgroup, string Setting, int? Ac, int? Dc);

public sealed record ProfileDefinition(
    string Id, string TitleKey, string DescKey, string Glyph, string BaseScheme, bool CreatesScheme,
    IReadOnlyList<PowerSetting> Settings, bool ReduceVisualEffects, int? BatterySaverBrightness, bool PluggedInRecommended);

public static class ProfileCatalog
{
    public const string Turbo = "turbo", Balanced = "balanced", Cinema = "cinema", BatterySaver = "saver";
    public const string BalancedSchemeGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";

    // Only these subgroups may ever be modified by a profile (safety whitelist, enforced by tests).
    public static readonly IReadOnlySet<string> AllowedSubgroups =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SUB_PROCESSOR", "SUB_VIDEO", "SUB_ENERGYSAVER" };

    public static readonly IReadOnlyList<ProfileDefinition> All = new List<ProfileDefinition>
    {
        new(Turbo, "prof_turbo", "prof_turbo_d", "", "SCHEME_BALANCED", true, new[]
        {
            new PowerSetting("SUB_PROCESSOR", "PROCTHROTTLEMIN", 40, null),
            new PowerSetting("SUB_PROCESSOR", "PROCTHROTTLEMAX", 100, null),
            new PowerSetting("SUB_PROCESSOR", "PERFBOOSTMODE", 2, null),
            new PowerSetting("SUB_PROCESSOR", "PERFEPP", 10, null),
        }, true, null, true),

        new(Balanced, "prof_balanced", "prof_balanced_d", "", "SCHEME_BALANCED", false,
            Array.Empty<PowerSetting>(), false, null, false),

        new(Cinema, "prof_cinema", "prof_cinema_d", "", "SCHEME_BALANCED", true, new[]
        {
            new PowerSetting("SUB_PROCESSOR", "PROCTHROTTLEMIN", 10, 5),
            new PowerSetting("SUB_PROCESSOR", "PROCTHROTTLEMAX", 100, 100),
            new PowerSetting("SUB_PROCESSOR", "PERFBOOSTMODE", 1, 1),
            new PowerSetting("SUB_PROCESSOR", "PERFEPP", 33, 50),
        }, false, null, false),

        new(BatterySaver, "prof_saver", "prof_saver_d", "", "SCHEME_BALANCED", true, new[]
        {
            new PowerSetting("SUB_PROCESSOR", "PROCTHROTTLEMIN", null, 5),
            new PowerSetting("SUB_PROCESSOR", "PROCTHROTTLEMAX", null, 80),
            new PowerSetting("SUB_PROCESSOR", "PERFBOOSTMODE", null, 0),
            new PowerSetting("SUB_PROCESSOR", "PERFEPP", null, 80),
            new PowerSetting("SUB_VIDEO", "VIDEODIM", null, 60),
            new PowerSetting("SUB_VIDEO", "VIDEOIDLE", null, 180),
            new PowerSetting("SUB_ENERGYSAVER", "ESBATTTHRESHOLD", null, 50),
        }, true, 40, false),
    };

    public static ProfileDefinition Get(string id) => All.First(p => p.Id == id);
}

public sealed record ProfileResult(bool Success, List<string> Warnings, string? Error);

public sealed class ProfileService
{
    private readonly IPowerCfg _power;
    private readonly BoostEngine _engine;
    private readonly IBrightnessService _brightness;
    private readonly AuditLog _audit;

    public ProfileService(IPowerCfg power, BoostEngine engine, IBrightnessService brightness, AuditLog audit)
    { _power = power; _engine = engine; _brightness = brightness; _audit = audit; }

    /// <summary>The profile currently applied by this app (derived from un-undone backup sessions), or null.</summary>
    public string? ActiveProfileId()
        => _engine.ActiveSessions("profile").LastOrDefault()?.Label;

    public async Task<ProfileResult> ApplyAsync(string profileId, int? brightnessPercent, CancellationToken ct = default)
    {
        var def = ProfileCatalog.Get(profileId);
        var warnings = new List<string>();

        // Return to the user's original configuration first so profiles never stack and the original is never lost.
        var (_, undoErrors) = await _engine.UndoAsync("profile").ConfigureAwait(false);
        warnings.AddRange(undoErrors);

        var active = await _power.GetActiveSchemeAsync().ConfigureAwait(false);
        if (active == null) return new ProfileResult(false, warnings, Loc.T("prof_err_powercfg"));

        var session = _engine.BeginSession("profile", def.Id);
        try
        {
            if (def.CreatesScheme)
            {
                var guid = await _power.DuplicateAsync(def.BaseScheme).ConfigureAwait(false);
                if (guid == null) { MarkUndone(session); return new ProfileResult(false, warnings, Loc.T("prof_err_duplicate")); }
                _engine.Record(session, new[] { new ChangeRecord { Kind = "power-scheme", Target = "active", Previous = active, ExistedBefore = true, Extra = guid, Description = $"Power scheme -> {def.Id}" } });
                await _power.RenameAsync(guid, "Surface Studio Pro - " + def.Id, "Created by Surface Studio Pro. Remove with Restore.").ConfigureAwait(false);
                foreach (var s in def.Settings)
                {
                    if (!ProfileCatalog.AllowedSubgroups.Contains(s.Subgroup)) continue;
                    if (!await _power.SetValueAsync(guid, s.Subgroup, s.Setting, s.Ac, s.Dc).ConfigureAwait(false))
                        warnings.Add($"{s.Setting}: {Loc.T("prof_setting_unsupported")}");
                }
                if (!await _power.SetActiveAsync(guid).ConfigureAwait(false))
                    return new ProfileResult(false, warnings, Loc.T("prof_err_activate"));
            }
            else if (!string.Equals(active, ProfileCatalog.BalancedSchemeGuid, StringComparison.OrdinalIgnoreCase))
            {
                _engine.Record(session, new[] { new ChangeRecord { Kind = "power-scheme", Target = "active", Previous = active, ExistedBefore = true, Description = "Power scheme -> balanced" } });
                await _power.SetActiveAsync("SCHEME_BALANCED").ConfigureAwait(false);
            }

            if (def.ReduceVisualEffects)
            {
                foreach (var change in _engine.VisualEffectChanges())
                {
                    try { _engine.Record(session, await change.ApplyAsync(ct).ConfigureAwait(false)); }
                    catch (Exception ex) { warnings.Add($"{change.Title}: {ex.Message}"); }
                }
            }

            if (brightnessPercent is int pct && def.BatterySaverBrightness != null)
            {
                var prev = _brightness.Get();
                if (prev != null && _brightness.Set(pct))
                    _engine.Record(session, new[] { new ChangeRecord { Kind = "brightness", Target = "display", Previous = prev.ToString(), ExistedBefore = true, Description = $"Brightness {prev}% -> {pct}%" } });
                else warnings.Add(Loc.T("prof_brightness_unsupported"));
            }

            if (session.Changes.Count == 0) MarkUndone(session);
            _audit.Write("profile", $"applied {def.Id}; warnings={warnings.Count}");
            return new ProfileResult(true, warnings, null);
        }
        catch (Exception ex)
        {
            _audit.Write("profile", $"FAILED {def.Id}: {ex.Message}");
            return new ProfileResult(false, warnings, ex.Message);
        }
    }

    private void MarkUndone(BackupSession s) { s.Undone = true; _engine.Record(s, Array.Empty<ChangeRecord>()); }

    /// <summary>Restores the original Windows power configuration and removes schemes this app created.</summary>
    public async Task<(int reverted, List<string> errors)> RestoreOriginalAsync()
    {
        var r = await _engine.UndoAsync("profile").ConfigureAwait(false);
        _audit.Write("profile", $"restore original: reverted={r.reverted} errors={r.errors.Count}");
        return r;
    }
}
