using System.ComponentModel;
using System.Globalization;

namespace SurfaceStudioPro.Core.Localization;

/// <summary>Runtime English/Japanese string lookup. Bind in XAML through an indexer: [key].</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;
    private string _lang = "en";

    public string Language => _lang;

    public static string ResolveAuto()
        => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ja", StringComparison.OrdinalIgnoreCase) ? "ja" : "en";

    public void SetLanguage(string code)
    {
        var l = code == "auto" ? ResolveAuto() : (code == "ja" ? "ja" : "en");
        _lang = l;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
    }

    public string this[string key] => Get(key);

    public string Get(string key)
    {
        var primary = _lang == "ja" ? Strings.Ja : Strings.En;
        if (primary.TryGetValue(key, out var v)) return v;
        if (Strings.En.TryGetValue(key, out var e)) return e;
        return key;
    }

    public static string T(string key) => Instance.Get(key);
    public static string F(string key, params object[] args)
    {
        try { return string.Format(CultureInfo.CurrentCulture, Instance.Get(key), args); }
        catch (FormatException) { return Instance.Get(key); }
    }
}
