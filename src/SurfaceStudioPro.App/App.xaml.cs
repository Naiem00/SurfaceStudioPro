using System.Windows;
using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Localization;

namespace SurfaceStudioPro.App;

public partial class App : Application
{
    private Mutex? _singleInstance;
    public static ServiceHub Hub { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;

        // Headless smoke test (read-only): SurfaceStudioPro.exe --selftest result.json
        if (args.Length >= 2 && args[0] == "--selftest")
        {
            var file = args[1];
            var code = Task.Run(() => SelfTest.RunAsync(file)).GetAwaiter().GetResult();
            Environment.Exit(code);
            return;
        }

        // Used by the uninstaller (after asking the user): undo every change this app made, headless.
        if (args.Length >= 1 && args[0] == "--restore-all")
        {
            var code = Task.Run(async () =>
            {
                var hub = new ServiceHub();
                var (_, e1) = await hub.Boost.UndoAsync("profile");
                var (_, e2) = await hub.Boost.UndoAsync("boost");
                hub.Audit.Write("restore", $"restore-all from uninstaller; errors={e1.Count + e2.Count}");
                return e1.Count + e2.Count == 0 ? 0 : 1;
            }).GetAwaiter().GetResult();
            Environment.Exit(code);
            return;
        }

        _singleInstance = new Mutex(true, "SurfaceStudioPro.SingleInstance", out var created);
        if (!created) { Shutdown(); return; } // already running (also matches the installer's AppMutex)

        DispatcherUnhandledException += (_, ex) =>
        {
            try { Hub?.Audit.Write("error", ex.Exception.ToString()); } catch { }
            MessageBox.Show(Loc.F("err_generic", ex.Exception.Message), "Surface Studio Pro", MessageBoxButton.OK, MessageBoxImage.Warning);
            ex.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, ex) =>
        {
            try { Hub?.Audit.Write("error", ex.Exception.ToString()); } catch { }
            ex.SetObserved();
        };

        Hub = new ServiceHub();
        Loc.Instance.SetLanguage(Hub.Settings.Current.Language);

        var window = new MainWindow(Hub);
        MainWindow = window;
        if (args.Length >= 3 && args[0] == "--selfmeter" && int.TryParse(args[1], out var secs))
            SelfMeter.Attach(window, secs, args[2]);
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _singleInstance?.ReleaseMutex(); } catch { }
        base.OnExit(e);
    }
}
