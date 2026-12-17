using System.Collections.ObjectModel;
using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Battery;
using SurfaceStudioPro.Core.Entertainment;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;
using SurfaceStudioPro.Core.Profiles;

namespace SurfaceStudioPro.App.ViewModels;

public sealed class ProfileItemVm : ObservableObject
{
    private bool _active;
    public ProfileDefinition Def { get; }
    public string Title => Loc.T(Def.TitleKey);
    public string Description => Loc.T(Def.DescKey);
    public string Glyph => Def.Glyph;
    public bool IsActive { get => _active; set { if (SetProperty(ref _active, value)) OnPropertyChanged(nameof(ActionLabel)); } }
    public string ActionLabel => IsActive ? Loc.T("prof_active") : Loc.T("prof_apply");
    public bool PluggedInTag => Def.PluggedInRecommended;
    public ProfileItemVm(ProfileDefinition d) { Def = d; }
    public void Refresh() => OnPropertyChanged(string.Empty);
}

public sealed class ProfilesViewModel : PageViewModel
{
    private readonly LiveData _live;
    private string _status = "";
    public override string Id => "profiles";
    protected override string TitleKey => "nav_profiles";
    public override string Glyph => "";

    public ObservableCollection<ProfileItemVm> Items { get; } = new();
    public AsyncCommand ApplyCommand { get; }
    public AsyncCommand RestoreCommand { get; }
    public RelayCommand LaunchCommand { get; }
    public RelayCommand MediaCommand { get; }
    public RelayCommand AccelerationCommand { get; }
    public RelayCommand OpenToolCommand { get; }

    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public bool AdjustBrightness
    {
        get => Hub.Settings.Current.AdjustBrightnessInBatterySaver;
        set { Hub.Settings.Current.AdjustBrightnessInBatterySaver = value; Hub.Settings.Save(); OnPropertyChanged(); }
    }
    public string BrowserName => BrowserLocator.Resolve(Hub.Settings.Current.PreferredBrowser).Name;
    public string RuntimeText
    {
        get
        {
            var b = _live.Battery;
            if (b == null || !b.Present) return Loc.T("batt_none");
            var t = Hub.Runtime.Remaining(b.RemainingCapacityMWh) ?? b.WindowsEstimate;
            return b.State == ChargeState.Discharging && t.HasValue ? Fmt.Duration(t.Value) : StateWord(b);
        }
    }
    private static string StateWord(BatteryInfo b) => b.State switch
    {
        ChargeState.Charging => Loc.T("batt_charging"), ChargeState.PluggedIn => Loc.T("batt_pluggedin"), _ => Loc.T("batt_calculating"),
    };
    public bool CanRestore => Hub.Boost.ActiveSessions("profile").Count > 0;

    public ProfilesViewModel(ServiceHub hub, LiveData live) : base(hub)
    {
        _live = live;
        foreach (var d in ProfileCatalog.All) Items.Add(new ProfileItemVm(d));
        ApplyCommand = new AsyncCommand(o => ApplyAsync(o as string ?? ""));
        RestoreCommand = new AsyncCommand(RestoreAsync, () => CanRestore);
        LaunchCommand = new RelayCommand(o =>
        {
            var s = Hub.Entertainment.Shortcuts.FirstOrDefault(x => x.Id == (o as string));
            if (s != null && !Hub.Entertainment.Launch(s)) Dialogs.Error(Loc.T("ent_launch_failed"));
        });
        MediaCommand = new RelayCommand(o =>
        {
            switch (o as string)
            {
                case "play": MediaControl.PlayPause(); break;
                case "next": MediaControl.Next(); break;
                case "prev": MediaControl.Previous(); break;
                case "volup": MediaControl.VolumeUp(); break;
                case "voldown": MediaControl.VolumeDown(); break;
                case "mute": MediaControl.Mute(); break;
                case "full": MediaControl.ToggleFullscreen(); break;
            }
        });
        AccelerationCommand = new RelayCommand(() =>
        {
            if (!Hub.Entertainment.OpenBrowserAccelerationSettings()) Dialogs.Error(Loc.T("cinema_no_browser"));
        });
        OpenToolCommand = new RelayCommand(o => { if (o is string uri) WindowsTools.Open(new WindowsTools.Tool("", uri)); });
        live.Updated += () => OnPropertyChanged(nameof(RuntimeText));
        RefreshActive();
    }

    public override void OnActivated() { RefreshActive(); OnPropertyChanged(nameof(BrowserName)); }

    protected override void OnLanguageChanged()
    {
        base.OnLanguageChanged();
        foreach (var i in Items) i.Refresh();
    }

    private void RefreshActive()
    {
        var active = Hub.Profiles.ActiveProfileId();
        foreach (var i in Items) i.IsActive = i.Def.Id == active;
        Status = active == null ? Loc.T("prof_status_original")
            : Loc.F("prof_status_active", Loc.T(ProfileCatalog.Get(active).TitleKey));
        OnPropertyChanged(nameof(CanRestore));
    }

    private async Task ApplyAsync(string id)
    {
        if (id.Length == 0) return;
        var def = ProfileCatalog.Get(id);
        if (def.PluggedInRecommended && _live.Battery is { Present: true, OnAc: false } && !Dialogs.Confirm(Loc.T("prof_turbo_battery_warn"))) return;
        if (!Dialogs.Confirm(Loc.F("prof_confirm", Loc.T(def.TitleKey)))) return;

        Status = Loc.T("prof_applying");
        var r = await Hub.Profiles.ApplyAsync(id, AdjustBrightness ? Hub.Settings.Current.BatterySaverBrightness : null);
        RefreshActive();
        if (!r.Success) { Dialogs.Error(Loc.F("prof_failed", r.Error ?? "?")); return; }
        Status = Loc.F("prof_status_active", Loc.T(def.TitleKey));
        if (r.Warnings.Count > 0) Dialogs.Info(Loc.T("prof_warnings") + "\n" + string.Join("\n", r.Warnings.Distinct()));
    }

    private async Task RestoreAsync()
    {
        if (!Dialogs.Confirm(Loc.T("prof_restore_confirm"))) return;
        var (n, errors) = await Hub.Profiles.RestoreOriginalAsync();
        RefreshActive();
        if (errors.Count > 0) Dialogs.Error(string.Join("\n", errors)); else Status = Loc.F("prof_restored", n);
    }
}
