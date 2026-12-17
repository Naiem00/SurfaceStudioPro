using SurfaceStudioPro.Core.Boost;
using SurfaceStudioPro.Core.Startup;

namespace SurfaceStudioPro.Tests;

internal sealed class FakeStartup : IStartupService
{
    public List<StartupEntry> Entries { get; } = new();
    public List<string> Calls { get; } = new();
    public IReadOnlyList<StartupEntry> GetEntries() => Entries.ToList();
    public (bool ok, string? error) SetEnabled(StartupEntry entry, bool enabled)
    {
        if (entry.IsProtected) return (false, "protected");
        Calls.Add($"{entry.Id}={enabled}");
        var i = Entries.FindIndex(e => e.Id == entry.Id);
        if (i >= 0) Entries[i] = Entries[i] with { Enabled = enabled };
        return (true, null);
    }
}

internal sealed class FakeFx : IVisualEffects
{
    public bool Anim = true, Min = true;
    public bool GetClientAreaAnimation() => Anim;
    public void SetClientAreaAnimation(bool on) => Anim = on;
    public bool GetMinAnimate() => Min;
    public void SetMinAnimate(bool on) => Min = on;
}

internal sealed class FakeBrightness : IBrightnessService
{
    public int Value = 80;
    public int? Get() => Value;
    public bool Set(int percent) { Value = percent; return true; }
}

internal sealed class FakePower : IPowerCfg
{
    public string Active = "orig-guid";
    public List<string> Deleted { get; } = new();
    public List<(string sub, string setting)> Values { get; } = new();
    public Task<string?> GetActiveSchemeAsync() => Task.FromResult<string?>(Active);
    public Task<string?> DuplicateAsync(string src) => Task.FromResult<string?>("new-guid-" + (Values.Count + Deleted.Count));
    public Task<bool> RenameAsync(string g, string n, string d) => Task.FromResult(true);
    public Task<bool> SetActiveAsync(string g) { Active = g == "SCHEME_BALANCED" ? "381b4222-f694-41f0-9685-ff5bb260df2e" : g; return Task.FromResult(true); }
    public Task<bool> DeleteAsync(string g) { Deleted.Add(g); return Task.FromResult(true); }
    public Task<bool> SetValueAsync(string g, string sub, string setting, int? ac, int? dc) { Values.Add((sub, setting)); return Task.FromResult(true); }
}
