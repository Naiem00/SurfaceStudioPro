namespace SurfaceStudioPro.Core.Storage;

/// <summary>Last line of defence before any deletion: only files strictly inside an approved cache/temp root,
/// never in personal folders, and never browser credential/profile data.</summary>
public static class PathGuard
{
    private static readonly string[] ForbiddenSegments =
    {
        "Documents", "Downloads", "Desktop", "Pictures", "Videos", "Music", "OneDrive",
        "Login Data", "Cookies", "Web Data", "Local State", "Preferences", "Bookmarks", "History",
        "Network", "Extensions", "Local Storage", "IndexedDB", "Sync Data", "key4.db", "logins.json",
        "cert9.db", "places.sqlite", "cookies.sqlite", "storage", "Windows", "System32",
    };

    private static string Norm(string p)
        => Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    public static bool IsUnderRoot(string path, string root)
    {
        var p = Norm(path); var r = Norm(root);
        return p.Length > r.Length
            && p.StartsWith(r, StringComparison.OrdinalIgnoreCase)
            && (p[r.Length] == Path.DirectorySeparatorChar || p[r.Length] == Path.AltDirectorySeparatorChar);
    }

    public static IEnumerable<string> PersonalFolders()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var f in new[]
        {
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyPictures,
            Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic,
        })
        {
            var p = Environment.GetFolderPath(f);
            if (!string.IsNullOrEmpty(p)) yield return p;
        }
        if (!string.IsNullOrEmpty(profile)) yield return Path.Combine(profile, "Downloads");
    }

    public static bool IsSafeToDelete(string path, IEnumerable<string> allowedRoots, out string reason)
    {
        reason = "";
        string full;
        try { full = Path.GetFullPath(path); } catch { reason = "invalid path"; return false; }

        foreach (var pf in PersonalFolders())
        {
            if (IsUnderRoot(full, pf)) { reason = "personal folder"; return false; }
        }

        foreach (var root in allowedRoots)
        {
            if (string.IsNullOrWhiteSpace(root) || !IsUnderRoot(full, root)) continue;
            var rel = full[(Norm(root).Length + 1)..];
            var segments = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            foreach (var seg in segments)
                foreach (var bad in ForbiddenSegments)
                    if (seg.Equals(bad, StringComparison.OrdinalIgnoreCase)) { reason = "protected item: " + bad; return false; }
            return true;
        }
        reason = "outside approved locations";
        return false;
    }
}
