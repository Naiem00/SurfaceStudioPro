using System.ComponentModel;
using System.Windows;
using System.Windows.Media.Animation;
using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.App.ViewModels;
using SurfaceStudioPro.Core;

namespace SurfaceStudioPro.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly ServiceHub _hub;

    public MainWindow(ServiceHub hub)
    {
        InitializeComponent();
        _hub = hub;
        _vm = new MainViewModel(hub);
        DataContext = _vm;

        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MainViewModel.CurrentPage)) return;
            PageScroll.ScrollToTop();
            // Short, GPU-cheap fade between pages.
            PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(140)));
        };

        SourceInitialized += (_, _) => ThemeService.Apply(hub.Settings.Current.Theme, this);
        StateChanged += (_, _) => _vm.IsActive = WindowState != WindowState.Minimized;
        SizeChanged += (_, e) =>
        {
            var compact = e.NewSize.Width < 1000;
            if (compact == _vm.IsCompact) return;
            _vm.IsCompact = compact;
            SidebarColumn.Width = new GridLength(compact ? 76 : 252);
        };
        Loaded += async (_, _) => await _vm.StartAsync();
        Closing += OnClosing;
    }

    public MainViewModel ViewModel => _vm;

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _vm.Shutdown();
        _hub.Settings.Save();
    }
}
