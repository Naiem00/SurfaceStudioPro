using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using SurfaceStudioPro.Core.Advisor;

namespace SurfaceStudioPro.App.Markup;

public sealed class InverseBoolToVisibility : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class NullToCollapsed : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
        => value == null || (value is string s && s.Length == 0) ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class InverseBool : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is not true;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => value is not true;
}

/// <summary>Maps a severity (enum or text) to a theme brush: Good / Info(accent) / Warning / Critical.</summary>
public sealed class SeverityToBrush : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        var key = value?.ToString()?.ToLowerInvariant() switch
        {
            "good" => "GoodBrush", "warning" => "WarnBrush", "critical" => "BadBrush", _ => "AccentBrush",
        };
        return Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
    }
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Chooses a gauge colour from a 0-100 percentage: green below 70, amber below 88, red above.</summary>
public sealed class LoadToBrush : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        var v = value is double d ? d : 0;
        var key = v >= 88 ? "BadBrush" : v >= 70 ? "WarnBrush" : "AccentBrush";
        return Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
    }
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
