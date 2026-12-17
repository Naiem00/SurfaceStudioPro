using Microsoft.Win32;

namespace SurfaceStudioPro.Core.Monitoring;

public static class WindowsInfo
{
    public static int Build { get; private set; }
    public static string Edition { get; private set; } = "Windows";
    public static string DisplayVersion { get; private set; } = "";
    public static bool IsWindows11 => Build >= 22000;
    public static bool SupportsMica => Build >= 22621;

    static WindowsInfo()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var product = k?.GetValue("ProductName") as string ?? "Windows";
            int.TryParse(k?.GetValue("CurrentBuild") as string ?? k?.GetValue("CurrentBuildNumber") as string, out var b);
            Build = b;
            DisplayVersion = k?.GetValue("DisplayVersion") as string ?? k?.GetValue("ReleaseId") as string ?? "";
            // Windows 11 still reports "Windows 10 ..." in ProductName on many builds.
            Edition = IsWindows11 ? product.Replace("Windows 10", "Windows 11") : product;
        }
        catch { }
    }

    public static string Describe()
    {
        var ubr = 0;
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (k?.GetValue("UBR") is int u) ubr = u;
        }
        catch { }
        var ver = string.IsNullOrEmpty(DisplayVersion) ? "" : $" {DisplayVersion}";
        return $"{Edition}{ver} (build {Build}.{ubr})";
    }
}
