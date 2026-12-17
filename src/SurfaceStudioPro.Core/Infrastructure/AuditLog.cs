namespace SurfaceStudioPro.Core.Infrastructure;

/// <summary>Local, append-only audit log of every change the app makes. Never leaves the device.</summary>
public sealed class AuditLog
{
    private readonly string _file;
    private readonly object _gate = new();
    private const long MaxBytes = 1_000_000;

    public AuditLog(AppPaths paths) { _file = paths.AuditLogFile; Directory.CreateDirectory(paths.Root); }

    public void Write(string category, string message)
    {
        try
        {
            lock (_gate)
            {
                var fi = new FileInfo(_file);
                if (fi.Exists && fi.Length > MaxBytes)
                {
                    var old = _file + ".1";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(_file, old);
                }
                var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}\t{category}\t{message.Replace('\n', ' ').Replace('\r', ' ')}";
                File.AppendAllText(_file, line + Environment.NewLine);
            }
        }
        catch { /* logging must never break the app */ }
    }

    public IReadOnlyList<string> ReadTail(int max = 300)
    {
        try
        {
            lock (_gate)
            {
                if (!File.Exists(_file)) return Array.Empty<string>();
                var lines = File.ReadAllLines(_file);
                return lines.Length <= max ? lines : lines[^max..];
            }
        }
        catch { return Array.Empty<string>(); }
    }
}
