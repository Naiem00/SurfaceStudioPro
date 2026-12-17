using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using SurfaceStudioPro.Core.Monitoring;

namespace SurfaceStudioPro.App.Services;

public static class WindowEffects
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int Left, Right, Top, Bottom; }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);

    /// <summary>Applies the dark title bar and, on Windows 11 22H2+, the Mica backdrop. Returns true when Mica is active.</summary>
    public static bool Apply(Window w, bool dark)
    {
        // Use standard opaque WPF chrome to avoid native window-hook reentrancy.
        return false;
    }
}

public static class ThemeService
{
    public static bool MicaActive { get; private set; }

    public static bool SystemIsDark()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return true; }
    }

    public static void Apply(string theme, Window? window)
    {
        bool dark = theme == "dark" || (theme == "system" && SystemIsDark());
        var app = Application.Current;
        var uri = new Uri($"pack://application:,,,/Themes/{(dark ? "Dark" : "Light")}.xaml");
        app.Resources.MergedDictionaries[0] = new ResourceDictionary { Source = uri };

        MicaActive = window != null && WindowEffects.Apply(window, dark);
        if (MicaActive)
        {
            app.Resources["WindowBg"] = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
            app.Resources["SidebarBg"] = new SolidColorBrush(dark ? Color.FromArgb(0x66, 0x10, 0x18, 0x2B) : Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF));
        }
        else
        {
            app.Resources.Remove("WindowBg");
            app.Resources.Remove("SidebarBg");
        }
    }
}
