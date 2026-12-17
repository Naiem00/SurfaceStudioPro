using System.Collections.ObjectModel;
using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Entertainment;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;

namespace SurfaceStudioPro.App.ViewModels;

public sealed class ShortcutCardVm : ObservableObject
{
    private readonly ServiceHub _hub;
    private bool _editing;
    private string _url = "", _appPath = "";
    private bool _preferApp;
    public ShortcutSetting Setting { get; }

    public string Title => Setting.Title;
    public string Initial => Setting.Title.Length > 0 ? Setting.Title[..1] : "?";
    public string Subtitle
    {
        get
        {
            if (Setting.IsLocal) return string.IsNullOrWhiteSpace(Setting.AppPath) ? Loc.T("ent_local_hint") : System.IO.Path.GetFileName(Setting.AppPath);
            if (Setting.PreferApp && !string.IsNullOrWhiteSpace(Setting.AppPath)) return Loc.T("ent_opens_app");
            if (Setting.PreferApp && EntertainmentService.ProtocolRegistered(Setting.Protocol)) return Loc.T("ent_app_detected");
            return Loc.F("ent_opens_in", BrowserLocator.Resolve(_hub.Settings.Current.PreferredBrowser).Name);
        }
    }
    public bool Editing { get => _editing; set => SetProperty(ref _editing, value); }
    public string EditUrl { get => _url; set => SetProperty(ref _url, value); }
    public string EditAppPath { get => _appPath; set => SetProperty(ref _appPath, value); }
    public bool EditPreferApp { get => _preferApp; set => SetProperty(ref _preferApp, value); }
    public bool ShowUrl => !Setting.IsLocal;

    public RelayCommand LaunchCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand ResetCommand { get; }
    public RelayCommand BrowseCommand { get; }

    public ShortcutCardVm(ServiceHub hub, ShortcutSetting s)
    {
        _hub = hub; Setting = s;
        LaunchCommand = new RelayCommand(Launch);
        EditCommand = new RelayCommand(() =>
        {
            EditUrl = Setting.Url; EditAppPath = Setting.AppPath ?? ""; EditPreferApp = Setting.PreferApp; Editing = !Editing;
        });
        SaveCommand = new RelayCommand(() =>
        {
            var url = EditUrl.Trim();
            if (url.Length > 0 && !(url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
            { Dialogs.Error(Loc.T("ent_bad_url")); return; }
            Setting.Url = url;
            Setting.AppPath = string.IsNullOrWhiteSpace(EditAppPath) ? null : EditAppPath.Trim();
            Setting.PreferApp = EditPreferApp;
            _hub.Settings.Save(); Editing = false; OnPropertyChanged(string.Empty);
        });
        ResetCommand = new RelayCommand(() =>
        {
            _hub.Entertainment.ResetShortcut(Setting.Id);
            var d = EntertainmentService.Defaults().First(x => x.Id == Setting.Id);
            Setting.Url = d.Url; Setting.AppPath = d.AppPath; Setting.PreferApp = d.PreferApp;
            Editing = false; OnPropertyChanged(string.Empty);
        });
        BrowseCommand = new RelayCommand(() =>
        {
            var f = Dialogs.OpenFile("Programs (*.exe)|*.exe|All files (*.*)|*.*");
            if (f != null) EditAppPath = f;
        });
    }

    private void Launch()
    {
        if (Setting.IsLocal && string.IsNullOrWhiteSpace(Setting.AppPath))
        {
            var f = Dialogs.OpenFile(Loc.T("ent_media_filter") + "|*.mp4;*.mkv;*.avi;*.mov;*.mp3;*.flac;*.wav;*.m4a;*.webm|All files (*.*)|*.*");
            if (f != null) try { _hub.Entertainment.OpenMediaFile(f); } catch { Dialogs.Error(Loc.T("ent_launch_failed")); }
            return;
        }
        if (!_hub.Entertainment.Launch(Setting)) Dialogs.Error(Loc.T("ent_launch_failed"));
    }

    public void Refresh() => OnPropertyChanged(string.Empty);
}

public sealed class EntertainmentViewModel : PageViewModel
{
    public override string Id => "entertainment";
    protected override string TitleKey => "nav_entertainment";
    public override string Glyph => "";
    public ObservableCollection<ShortcutCardVm> Cards { get; } = new();
    public string BrowserText => Loc.F("ent_browser", BrowserLocator.Resolve(Hub.Settings.Current.PreferredBrowser).Name);

    public EntertainmentViewModel(ServiceHub hub) : base(hub)
    {
        foreach (var s in hub.Entertainment.Shortcuts) Cards.Add(new ShortcutCardVm(hub, s));
    }

    public override void OnActivated() { foreach (var c in Cards) c.Refresh(); OnPropertyChanged(nameof(BrowserText)); }
    protected override void OnLanguageChanged() { base.OnLanguageChanged(); foreach (var c in Cards) c.Refresh(); }
}
