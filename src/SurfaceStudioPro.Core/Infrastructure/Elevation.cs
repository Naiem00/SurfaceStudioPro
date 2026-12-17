using System.Diagnostics;
using System.Security.Principal;

namespace SurfaceStudioPro.Core.Infrastructure;

public static class Elevation
{
    public static bool IsElevated()
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    /// <summary>Starts a new elevated instance (UAC prompt). Returns false if the user declined.</summary>
    public static bool RelaunchElevated()
    {
        try
        {
            var psi = new ProcessStartInfo(Environment.ProcessPath ?? "SurfaceStudioPro.exe") { UseShellExecute = true, Verb = "runas" };
            Process.Start(psi);
            return true;
        }
        catch { return false; }
    }
}
