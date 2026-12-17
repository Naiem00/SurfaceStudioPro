using System.Collections.ObjectModel;
using System.Windows.Threading;
using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Infrastructure;

namespace SurfaceStudioPro.App.ViewModels;

public sealed class NavItem : ObservableObject
{
    private bool _selected;
    public PageViewModel Page { get; }
    public bool IsSelected { get => _selected; set => SetProperty(ref _selected, value); }
    public NavItem(PageViewModel page) { Page = page; }
}

public sealed class MainViewModel : ObservableObject
{
    private readonly ServiceHub _hub;
    private readonly DispatcherTimer _timer;
    private PageViewModel _current;
    private bool _compact;
    private bool _active = true;

    public LiveData Live { get; }
    public ObservableCollection<NavItem> NavItems { get; } = new();
    public NavItem SettingsItem { get; }
    public RelayCommand NavigateCommand { get; }

    public DashboardViewModel Dashboard { get; }
    public BoostViewModel Boost { get; }
    public ProfilesViewModel ProfilesPage { get; }
    public StartupViewModel Startup { get; }
    public StorageViewModel Storage { get; }
    public BatteryViewModel Battery { get; }
    public EntertainmentViewModel Entertainment { get; }
    public DiagnosticsViewModel Diagnostics { get; }
    public AdvisorViewModel Advisor { get; }
    public SettingsViewModel Settings { get; }

    public PageViewModel CurrentPage { get => _current; private set => SetProperty(ref _current, value); }
    public bool IsCompact { get => _compact; set => SetProperty(ref _compact, value); }

    public MainViewModel(ServiceHub hub)
    {
        _hub = hub;
        Live = new LiveData(hub);
        Dashboard = new DashboardViewModel(hub, Live);
        Boost = new BoostViewModel(hub);
        ProfilesPage = new ProfilesViewModel(hub, Live);
        Startup = new StartupViewModel(hub);
        Storage = new StorageViewModel(hub);
        Battery = new BatteryViewModel(hub, Live);
        Entertainment = new EntertainmentViewModel(hub);
        Diagnostics = new DiagnosticsViewModel(hub);
        Advisor = new AdvisorViewModel(hub, Live, HandleAction);
        Settings = new SettingsViewModel(hub);

        foreach (PageViewModel p in new PageViewModel[] { Dashboard, Boost, ProfilesPage, Startup, Storage, Battery, Entertainment, Diagnostics, Advisor })
            NavItems.Add(new NavItem(p));
        SettingsItem = new NavItem(Settings);

        NavigateCommand = new RelayCommand(o => { if (o is NavItem n) Navigate(n.Page.Id); });
        _current = Dashboard;
        NavItems[0].IsSelected = true;

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += async (_, _) => await Live.TickAsync();
        _timer.Start();
    }

    /// <summary>Monitoring is paused while the window is minimized to keep idle CPU near zero.</summary>
    public bool IsActive
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            if (value) { _timer.Start(); _ = Live.TickAsync(); }
            else { _timer.Stop(); Live.Flush(); }
        }
    }

    public async Task StartAsync() => await Live.TickAsync(true);

    public void Navigate(string id)
    {
        NavItem? target = id == Settings.Id ? SettingsItem : NavItems.FirstOrDefault(n => n.Page.Id == id);
        if (target == null) return;
        foreach (var n in NavItems) n.IsSelected = false;
        SettingsItem.IsSelected = false;
        target.IsSelected = true;
        CurrentPage = target.Page;
        target.Page.OnActivated();
    }

    /// <summary>Handles Advisor action ids: "page:xyz" navigates, "profile:xyz" opens Profiles and applies after confirmation.</summary>
    public void HandleAction(string actionId)
    {
        var parts = actionId.Split(':', 2);
        if (parts.Length < 2) return;
        if (parts[0] == "page") Navigate(parts[1]);
        else if (parts[0] == "profile")
        {
            Navigate(ProfilesPage.Id);
            ProfilesPage.ApplyCommand.Execute(parts[1]);
        }
    }

    public void Shutdown() { _timer.Stop(); Live.Flush(); _hub.Monitor.Dispose(); }
}
