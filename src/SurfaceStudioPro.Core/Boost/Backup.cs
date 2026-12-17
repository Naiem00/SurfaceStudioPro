using System.Text.Json;
using SurfaceStudioPro.Core.Infrastructure;

namespace SurfaceStudioPro.Core.Boost;

public sealed class ChangeRecord
{
    public string Kind { get; set; } = "";      // registry-dword | client-animation | min-animate | startup | power-scheme | brightness
    public string Target { get; set; } = "";
    public string? Previous { get; set; }
    public bool ExistedBefore { get; set; }
    public string? Extra { get; set; }
    public string Description { get; set; } = "";
}

public sealed class BackupSession
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "boost";   // boost | profile
    public string Label { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public bool Undone { get; set; }
    public List<ChangeRecord> Changes { get; set; } = new();
}

public sealed class BackupStore
{
    private readonly string _dir;
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    public BackupStore(AppPaths paths) { _dir = paths.BackupDir; Directory.CreateDirectory(_dir); }

    public BackupSession Begin(string kind, string label)
    {
        var s = new BackupSession { Id = $"{DateTime.Now:yyyyMMdd-HHmmssfff}-{Guid.NewGuid().ToString("N")[..6]}-{kind}", Kind = kind, Label = label };
        Save(s);
        return s;
    }

    public void Save(BackupSession s)
        => File.WriteAllText(Path.Combine(_dir, s.Id + ".json"), JsonSerializer.Serialize(s, Opts));

    public IReadOnlyList<BackupSession> List()
    {
        var list = new List<BackupSession>();
        foreach (var f in Directory.EnumerateFiles(_dir, "*.json"))
        {
            try { var s = JsonSerializer.Deserialize<BackupSession>(File.ReadAllText(f)); if (s != null) list.Add(s); } catch { }
        }
        return list.OrderBy(s => s.CreatedAt).ToList();
    }

    public IReadOnlyList<BackupSession> Active(string kind) => List().Where(s => !s.Undone && s.Kind == kind).ToList();
}
