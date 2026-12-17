using System.Windows;
using Microsoft.Win32;

namespace SurfaceStudioPro.App.Services;

public static class Dialogs
{
    private static Window? Owner => Application.Current?.MainWindow;
    private const string Title = "Surface Studio Pro";

    public static bool Confirm(string message)
        => MessageBox.Show(Owner!, message, Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public static void Info(string message) => MessageBox.Show(Owner!, message, Title, MessageBoxButton.OK, MessageBoxImage.Information);
    public static void Error(string message) => MessageBox.Show(Owner!, message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);

    public static string? SaveFile(string filter, string defaultName)
    {
        var d = new SaveFileDialog { Filter = filter, FileName = defaultName, OverwritePrompt = true };
        return d.ShowDialog(Owner) == true ? d.FileName : null;
    }

    public static string? OpenFile(string filter)
    {
        var d = new OpenFileDialog { Filter = filter, CheckFileExists = true };
        return d.ShowDialog(Owner) == true ? d.FileName : null;
    }
}
