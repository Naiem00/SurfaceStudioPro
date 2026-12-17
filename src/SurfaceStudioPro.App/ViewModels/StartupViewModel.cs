using System.Collections.ObjectModel;
using System.Windows;
using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Entertainment;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;
using SurfaceStudioPro.Core.Startup;

namespace SurfaceStudioPro.App.ViewModels;

public sealed class StartupItemVm : ObservableObject
{
    private readonly ServiceHub _hub;
    private StartupEntry _entry;
    public StartupItemVm(ServiceHub hub, StartupEntry e) { _hub = hub; _entry = e; }

    public string Name => _entry.Name;
    public string Publisher => string.IsNullOrEmpty(_entry.Publisher) ? Loc.T("startup_unknown_pub") : _entry.Publisher;
    public string Path => _entry.ExePath ?? _entry.Command;
    public string Location => _entry.Location;
    public bool IsProtected => _entry.IsProtected;
    public bool CanToggle => !_entry.IsProtected;
    public bool RequiresAdmin => _entry.RequiresAdmin;
    public string StatusText => _entry.Enabled ? Loc.T("startup_enabled") : Loc.T("startup_disabled");

    public bool IsEnabled
    {
        get => _entry.Enabled;
        set
        {
            if (value == _entry.Enabled) return;
            var (ok, err) = _hub.Startup.SetEnabled(_entry, value);
            if (ok)
            {
                _entry = _entry with { Enabled = value };
                _hub.Audit.Write("startup", $"{(value ? "enabled" : "disabled")}: {_entry.Name} [{_entry.Location}]");
            }
            else
            {
                Dialogs.Error(err == "admin" ? Loc.T("startup_need_admin") : Loc.F("startup_failed", err ?? "?"));
            }
            // Re-sync the toggle with the real state (also reverts the switch on failure).
            Application.Current.Dispatcher.BeginInvoke(new Action(() => OnPropertyChanged(string.Empty)));
        }
    }
}

public sealed class StartupViewModel : PageViewModel
{
    public override string Id => "startup";
    protected override string TitleKey => "nav_startup";
    public override string Glyph => "";

    public ObservableCollection<StartupItemVm> Items { get; } = new();
    public AsyncCommand RefreshCommand { get; }
    public RelayCommand OpenSettingsCommand { get; }
    public RelayCommand RestartAdminCommand { get; }
    public string SummaryText => Loc.F("startup_summary", Items.Count, Items.Count(i => i.IsEnabled), Items.Count(i => i.IsProtected));
    public bool IsElevated => Elevation.IsElevated();

    public StartupViewModel(ServiceHub hub) : base(hub)
    {
        RefreshCommand = new AsyncCommand(LoadAsync);
        OpenSettingsCommand = new RelayCommand(() => WindowsTools.Open(new WindowsTools.Tool("", "ms-settings:startupapps")));
        RestartAdminCommand = new RelayCommand(() =>
        {
            if (Dialogs.Confirm(Loc.T("admin_restart_confirm")) && Elevation.RelaunchElevated()) Application.Current.Shutdown();
        });
    }

    public override void OnActivated() => _ = LoadAsync();

    private async Task LoadAsync()
    {
        var entries = await Task.Run(() => Hub.Startup.GetEntries());
        Items.Clear();
        foreach (var e in entries) Items.Add(new StartupItemVm(Hub, e));
        OnPropertyChanged(nameof(SummaryText));
    }
}
