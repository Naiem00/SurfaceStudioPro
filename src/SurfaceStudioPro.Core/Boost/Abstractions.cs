using Microsoft.Win32;
using SurfaceStudioPro.Core.Infrastructure;
using System.Management;
using System.Text.RegularExpressions;

namespace SurfaceStudioPro.Core.Boost;

public interface IVisualEffects
{
    bool GetClientAreaAnimation();
    void SetClientAreaAnimation(bool on);
    bool GetMinAnimate();
    void SetMinAnimate(bool on);
}

/// <summary>Uses the documented SystemParametersInfo API (same settings as Settings > Accessibility > Visual effects).</summary>
public sealed class WindowsVisualEffects : IVisualEffects
{
    public bool GetClientAreaAnimation()
    {
        int v = 1;
        Native.SystemParametersInfo(Native.SPI_GETCLIENTAREAANIMATION, 0, ref v, 0);
        return v != 0;
    }
    public void SetClientAreaAnimation(bool on)
        => Native.SystemParametersInfoSet(Native.SPI_SETCLIENTAREAANIMATION, 0, (IntPtr)(on ? 1 : 0),
            Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE);

    public bool GetMinAnimate()
    {
        var ai = new Native.ANIMATIONINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.ANIMATIONINFO>() };
        Native.SystemParametersInfoAnim(Native.SPI_GETANIMATION, ai.cbSize, ref ai, 0);
        return ai.iMinAnimate != 0;
    }
    public void SetMinAnimate(bool on)
    {
        var ai = new Native.ANIMATIONINFO
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.ANIMATIONINFO>(),
            iMinAnimate = on ? 1 : 0,
        };
        Native.SystemParametersInfoAnim(Native.SPI_SETANIMATION, ai.cbSize, ref ai,
            Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE);
    }
}

public interface IBrightnessService
{
    int? Get();
    bool Set(int percent);
}

public sealed class WmiBrightnessService : IBrightnessService
{
    public int? Get()
    {
        try
        {
            var rows = Wmi.Query(Wmi.RootWmi, "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            return rows.Count > 0 ? (int?)Wmi.Long(rows[0], "CurrentBrightness") : null;
        }
        catch { return null; }
    }

    public bool Set(int percent)
    {
        try
        {
            percent = Math.Clamp(percent, 0, 100);
            using var s = new ManagementObjectSearcher(Wmi.RootWmi, "SELECT * FROM WmiMonitorBrightnessMethods");
            foreach (var o in s.Get())
            {
                using var mo = (ManagementObject)o;
                mo.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)percent });
                return true;
            }
        }
        catch { }
        return false;
    }
}

public interface IPowerCfg
{
    Task<string?> GetActiveSchemeAsync();
    Task<string?> DuplicateAsync(string sourceSchemeOrAlias);
    Task<bool> RenameAsync(string guid, string name, string description);
    Task<bool> SetActiveAsync(string guidOrAlias);
    Task<bool> DeleteAsync(string guid);
    Task<bool> SetValueAsync(string guid, string subgroup, string setting, int? ac, int? dc);
}

/// <summary>Thin wrapper over the documented powercfg.exe command-line tool. Only ever touches power schemes this app created.</summary>
public sealed class PowerCfg : IPowerCfg
{
    private static readonly Regex GuidRx = new(@"[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}", RegexOptions.Compiled);

    private static string? FindGuid(string s) { var m = GuidRx.Match(s); return m.Success ? m.Value.ToLowerInvariant() : null; }

    public async Task<string?> GetActiveSchemeAsync()
    {
        var r = await ProcessRunner.RunAsync("powercfg.exe", "/getactivescheme");
        return r.Success ? FindGuid(r.StdOut) : null;
    }

    public async Task<string?> DuplicateAsync(string src)
    {
        var r = await ProcessRunner.RunAsync("powercfg.exe", $"/duplicatescheme {src}");
        return r.Success ? FindGuid(r.StdOut) : null;
    }

    public async Task<bool> RenameAsync(string guid, string name, string description)
        => (await ProcessRunner.RunAsync("powercfg.exe", $"/changename {guid} \"{name}\" \"{description}\"")).Success;

    public async Task<bool> SetActiveAsync(string guidOrAlias)
        => (await ProcessRunner.RunAsync("powercfg.exe", $"/setactive {guidOrAlias}")).Success;

    public async Task<bool> DeleteAsync(string guid)
        => (await ProcessRunner.RunAsync("powercfg.exe", $"/delete {guid}")).Success;

    public async Task<bool> SetValueAsync(string guid, string sub, string setting, int? ac, int? dc)
    {
        bool ok = true;
        if (ac.HasValue) ok &= (await ProcessRunner.RunAsync("powercfg.exe", $"/setacvalueindex {guid} {sub} {setting} {ac.Value}")).Success;
        if (dc.HasValue) ok &= (await ProcessRunner.RunAsync("powercfg.exe", $"/setdcvalueindex {guid} {sub} {setting} {dc.Value}")).Success;
        return ok;
    }
}
