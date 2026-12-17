using SurfaceStudioPro.Core.Infrastructure;

namespace SurfaceStudioPro.Core.Storage;

public sealed record FileCandidate(string Path, long Size);

public sealed class CleanupCategory : ObservableObject
{
    public string Id { get; init; } = "";
    public string TitleKey { get; init; } = "";
    public string DescKey { get; init; } = "";
    public bool IsBrowserCache { get; init; }
    public bool IsRecycleBin { get; init; }
    public bool RequiresAdmin { get; init; }
    public List<string> Roots { get; init; } = new();
    public List<FileCandidate> Files { get; } = new();
    public long Bytes { get; set; }
    public int Count => IsRecycleBin ? (int)ItemCount : Files.Count;
    public long ItemCount { get; set; }
    private bool _selected;
    public bool Selected { get => _selected; set => SetProperty(ref _selected, value); }
}

public sealed record CleanupResult(long FreedBytes, int FilesDeleted, int FilesSkipped, long DriveFreeBefore, long DriveFreeAfter);
public sealed record LargeFile(string Path, long Size, DateTime Modified);
public sealed record FolderUsage(string Name, string Path, long Bytes);

public sealed class StorageService
{
    private readonly AuditLog _audit;
    private static readonly TimeSpan MinAge = TimeSpan.FromHours(24);

    public StorageService(AuditLog audit) { _audit = audit; }

    private static EnumerationOptions Walk => new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
        ReturnSpecialDirectories = false,
    };

    private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public static List<CleanupCategory> Definitions(bool includeBrowser)
    {
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var list = new List<CleanupCategory>
        {
            new() { Id = "user_temp", TitleKey = "clean_user_temp", DescKey = "clean_user_temp_d", Roots = { Path.GetTempPath() } },
            new() { Id = "win_temp", TitleKey = "clean_win_temp", DescKey = "clean_win_temp_d", RequiresAdmin = true,
                    Roots = { Path.Combine(win, "Temp") } },
            new() { Id = "crash", TitleKey = "clean_crash", DescKey = "clean_crash_d",
                    Roots = { Path.Combine(Local, "CrashDumps"),
                              Path.Combine(Local, @"Microsoft\Windows\WER\ReportArchive"),
                              Path.Combine(Local, @"Microsoft\Windows\WER\ReportQueue") } },
            new() { Id = "recycle", TitleKey = "clean_recycle", DescKey = "clean_recycle_d", IsRecycleBin = true },
        };
        if (includeBrowser)
            list.Add(new CleanupCategory
            {
                Id = "browser", TitleKey = "clean_browser", DescKey = "clean_browser_d", IsBrowserCache = true,
                Roots = BrowserCacheRoots(),
            });
        return list;
    }

    /// <summary>Only the HTTP/code/GPU cache folders — never cookies, passwords, history or profiles.</summary>
    public static List<string> BrowserCacheRoots()
    {
        var roots = new List<string>();
        var chromium = new[]
        {
            Path.Combine(Local, @"Microsoft\Edge\User Data"),
            Path.Combine(Local, @"Google\Chrome\User Data"),
            Path.Combine(Local, @"BraveSoftware\Brave-Browser\User Data"),
        };
        foreach (var ud in chromium)
        {
            if (!Directory.Exists(ud)) continue;
            try
            {
                foreach (var prof in Directory.EnumerateDirectories(ud))
                {
                    var n = Path.GetFileName(prof);
                    if (n != "Default" && !n.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (var sub in new[] { "Cache", "Code Cache", "GPUCache" })
                    {
                        var p = Path.Combine(prof, sub);
                        if (Directory.Exists(p)) roots.Add(p);
                    }
                }
            }
            catch { }
        }
        var ff = Path.Combine(Local, @"Mozilla\Firefox\Profiles");
        if (Directory.Exists(ff))
        {
            try
            {
                foreach (var prof in Directory.EnumerateDirectories(ff))
                {
                    var c = Path.Combine(prof, "cache2");
                    if (Directory.Exists(c)) roots.Add(c);
                }
            }
            catch { }
        }
        return roots;
    }

    public (long bytes, long items) QueryRecycleBin()
    {
        try
        {
            var info = new Native.SHQUERYRBINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.SHQUERYRBINFO>() };
            return Native.SHQueryRecycleBin(null, ref info) == 0 ? (info.i64Size, info.i64NumItems) : (0, 0);
        }
        catch { return (0, 0); }
    }

    public Task<List<CleanupCategory>> ScanAsync(bool includeBrowser, IProgress<string>? progress, CancellationToken ct)
        => Task.Run(() =>
        {
            var cats = Definitions(includeBrowser);
            var cutoff = DateTime.UtcNow - MinAge;
            foreach (var cat in cats)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report(cat.Id);
                if (cat.IsRecycleBin)
                {
                    var (b, n) = QueryRecycleBin();
                    cat.Bytes = b; cat.ItemCount = n;
                    continue;
                }
                foreach (var root in cat.Roots)
                {
                    if (!Directory.Exists(root)) continue;
                    IEnumerable<FileInfo> files;
                    try { files = new DirectoryInfo(root).EnumerateFiles("*", Walk); } catch { continue; }
                    foreach (var fi in files)
                    {
                        ct.ThrowIfCancellationRequested();
                        try
                        {
                            if (fi.LastWriteTimeUtc > cutoff) continue; // recently used: leave alone
                            if (!PathGuard.IsSafeToDelete(fi.FullName, cat.Roots, out _)) continue;
                            cat.Files.Add(new FileCandidate(fi.FullName, fi.Length));
                            cat.Bytes += fi.Length;
                        }
                        catch { }
                    }
                }
            }
            return cats;
        }, ct);

    private static long FreeSpace()
    {
        try { return new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").AvailableFreeSpace; }
        catch { return 0; }
    }

    public Task<CleanupResult> CleanAsync(IEnumerable<CleanupCategory> selected, CancellationToken ct)
        => Task.Run(() =>
        {
            long before = FreeSpace(), freed = 0; int deleted = 0, skipped = 0;
            foreach (var cat in selected)
            {
                ct.ThrowIfCancellationRequested();
                if (cat.IsRecycleBin)
                {
                    var (b0, _) = QueryRecycleBin();
                    int hr = Native.SHEmptyRecycleBin(IntPtr.Zero, null, 1 | 2 | 4);
                    var (b1, _) = QueryRecycleBin();
                    if (hr == 0) { freed += Math.Max(0, b0 - b1); deleted += (int)cat.ItemCount; }
                    else skipped++;
                    _audit.Write("cleanup", $"recycle bin emptied hr={hr}");
                    continue;
                }
                int catDel = 0; long catFreed = 0;
                foreach (var f in cat.Files)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        if (!PathGuard.IsSafeToDelete(f.Path, cat.Roots, out _)) { skipped++; continue; }
                        var fi = new FileInfo(f.Path);
                        if (!fi.Exists || (fi.Attributes & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                        var len = fi.Length;
                        fi.Delete();
                        if (!File.Exists(f.Path)) { catFreed += len; catDel++; } else skipped++;
                    }
                    catch { skipped++; } // locked / in use / access denied: leave it
                }
                RemoveEmptyDirs(cat);
                freed += catFreed; deleted += catDel;
                _audit.Write("cleanup", $"{cat.Id}: deleted {catDel} files, {Fmt.Bytes(catFreed)}");
            }
            return new CleanupResult(freed, deleted, skipped, before, FreeSpace());
        }, ct);

    private static void RemoveEmptyDirs(CleanupCategory cat)
    {
        foreach (var root in cat.Roots)
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                var dirs = Directory.EnumerateDirectories(root, "*", Walk).OrderByDescending(d => d.Length).ToList();
                foreach (var d in dirs)
                {
                    try
                    {
                        if (PathGuard.IsSafeToDelete(d, cat.Roots, out _) && !Directory.EnumerateFileSystemEntries(d).Any())
                            Directory.Delete(d, false);
                    }
                    catch { }
                }
            }
            catch { }
        }
    }

    public Task<List<LargeFile>> FindLargeFilesAsync(long minBytes, int top, IProgress<string>? progress, CancellationToken ct)
        => Task.Run(() =>
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var found = new List<LargeFile>();
            try
            {
                int n = 0;
                foreach (var fi in new DirectoryInfo(root).EnumerateFiles("*", Walk))
                {
                    ct.ThrowIfCancellationRequested();
                    if (++n % 2000 == 0) progress?.Report(fi.DirectoryName ?? "");
                    try { if (fi.Length >= minBytes) found.Add(new LargeFile(fi.FullName, fi.Length, fi.LastWriteTime)); } catch { }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
            return found.OrderByDescending(f => f.Size).Take(top).ToList();
        }, ct);

    public Task<List<FolderUsage>> BreakdownAsync(IProgress<string>? progress, CancellationToken ct)
        => Task.Run(() =>
        {
            var result = new List<FolderUsage>();
            var root = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(root))
                {
                    ct.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(dir);
                    if (name.StartsWith('.')) continue;
                    progress?.Report(name);
                    try
                    {
                        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) continue;
                        long size = 0;
                        foreach (var fi in new DirectoryInfo(dir).EnumerateFiles("*", Walk))
                        {
                            ct.ThrowIfCancellationRequested();
                            try { size += fi.Length; } catch { }
                        }
                        result.Add(new FolderUsage(name, dir, size));
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
            var sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            foreach (var f in new[] { "hiberfil.sys", "pagefile.sys", "swapfile.sys" })
            {
                try
                {
                    var fi = new FileInfo(Path.Combine(sysRoot, f));
                    if (fi.Exists) result.Add(new FolderUsage(f, fi.FullName, fi.Length));
                }
                catch { }
            }
            return result.OrderByDescending(r => r.Bytes).ToList();
        }, ct);
}
