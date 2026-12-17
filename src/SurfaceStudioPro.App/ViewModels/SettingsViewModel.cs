using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Entertainment;
using SurfaceStudioPro.Core.Localization;

namespace SurfaceStudioPro.App.ViewModels;

public sealed class SettingsViewModel : PageViewModel
{
    public override string Id => "settings";
    protected override string TitleKey => "nav_settings";
    public override string Glyph => "";

    public ObservableCollection<ChoiceItem> Languages { get; } = new();
    public ObservableCollection<ChoiceItem> Themes { get; } = new();
    public ObservableCollection<ChoiceItem> Browsers { get; } = new();
    public ObservableCollection<ChoiceItem> Brightness { get; } = new();
    public ObservableCollection<string> AuditLines { get; } = new();
    public RelayCommand ChooseCommand { get; }
    public RelayCommand RefreshLogCommand { get; }
    public RelayCommand OpenFolderCommand { get; }
    public RelayCommand RefreshMetricsCommand { get; }

    public string VersionText => $"Surface Studio Pro {typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3)}";
    public string DataFolder => Hub.Paths.Root;
    public string MetricsText
    {
        get
        {
            using var p = Process.GetCurrentProcess();
            return Loc.F("set_metrics", $"{p.WorkingSet64 / 1048576.0:0.#}", $"{p.PrivateMemorySize64 / 1048576.0:0.#}",
                $"{p.TotalProcessorTime.TotalSeconds:0.0}", $"{(DateTime.Now - p.StartTime).TotalMinutes:0.#}");
        }
    }

    public SettingsViewModel(ServiceHub hub) : base(hub)
    {
        var s = hub.Settings.Current;
        Languages.Add(new ChoiceItem("auto", () => Loc.T("set_auto"), s.Language == "auto"));
        Languages.Add(new ChoiceItem("en", () => "English", s.Language == "en"));
        Languages.Add(new ChoiceItem("ja", () => "日本語", s.Language == "ja"));
        Themes.Add(new ChoiceItem("dark", () => Loc.T("set_dark"), s.Theme == "dark"));
        Themes.Add(new ChoiceItem("light", () => Loc.T("set_light"), s.Theme == "light"));
        Themes.Add(new ChoiceItem("system", () => Loc.T("set_system"), s.Theme == "system"));
        foreach (var b in BrowserLocator.Detect())
        {
            var info = b;
            Browsers.Add(new ChoiceItem(b.Id, () => info.Id == "default" ? Loc.T("set_default_browser") : info.Name, s.PreferredBrowser == b.Id));
        }
        foreach (var pct in new[] { 30, 40, 50 })
            Brightness.Add(new ChoiceItem(pct.ToString(), () => pct + "%", s.BatterySaverBrightness == pct));

        ChooseCommand = new RelayCommand(Choose);
        RefreshLogCommand = new RelayCommand(LoadLog);
        OpenFolderCommand = new RelayCommand(() => Process.Start("explorer.exe", $"\"{Hub.Paths.Root}\""));
        RefreshMetricsCommand = new RelayCommand(() => OnPropertyChanged(nameof(MetricsText)));
        LoadLog();
    }

    public override void OnActivated() { LoadLog(); OnPropertyChanged(nameof(MetricsText)); }

    protected override void OnLanguageChanged()
    {
        base.OnLanguageChanged();
        foreach (var c in Languages.Concat(Themes).Concat(Browsers).Concat(Brightness)) c.Refresh();
    }

    private void LoadLog()
    {
        AuditLines.Clear();
        foreach (var l in Hub.Audit.ReadTail(200).Reverse()) AuditLines.Add(l);
    }

    private void Choose(object? o)
    {
        if (o is not ChoiceItem c) return;
        var s = Hub.Settings.Current;
        foreach (var group in new[] { Languages, Themes, Browsers, Brightness })
        {
            if (!group.Contains(c)) continue;
            foreach (var i in group) i.IsSelected = i == c;
            if (group == Languages) { s.Language = c.Id; Loc.Instance.SetLanguage(c.Id); }
            else if (group == Themes) { s.Theme = c.Id; ThemeService.Apply(c.Id, Application.Current.MainWindow); }
            else if (group == Browsers) s.PreferredBrowser = c.Id;
            else s.BatterySaverBrightness = int.Parse(c.Id);
        }
        Hub.Settings.Save();
    }
}
