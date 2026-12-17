using System.Collections.ObjectModel;
using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Diagnostics;
using SurfaceStudioPro.Core.Entertainment;
using SurfaceStudioPro.Core.Localization;

namespace SurfaceStudioPro.App.ViewModels;

public sealed class ToolItem : SurfaceStudioPro.Core.Infrastructure.ObservableObject
{
    public WindowsTools.Tool Tool { get; }
    public string Label => Loc.T(Tool.Key);
    public ToolItem(WindowsTools.Tool t)
    {
        Tool = t;
        Loc.Instance.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Loc.Language)) OnPropertyChanged(nameof(Label)); };
    }
}

public sealed class DiagnosticsViewModel : PageViewModel
{
    private List<DiagSection> _sections = new();
    private string _status = "";
    private bool _busy;
    private CancellationTokenSource? _cts;
    public override string Id => "diagnostics";
    protected override string TitleKey => "nav_diagnostics";
    public override string Glyph => "";

    public ObservableCollection<DiagSection> Sections { get; } = new();
    public IReadOnlyList<ToolItem> Tools { get; } = WindowsTools.Diagnostic.Select(t => new ToolItem(t)).ToList();
    public AsyncCommand RunCommand { get; }
    public AsyncCommand ExportCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand OpenToolCommand { get; }
    public bool IsBusy { get => _busy; private set => SetProperty(ref _busy, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public bool HasResults => Sections.Count > 0;

    public DiagnosticsViewModel(ServiceHub hub) : base(hub)
    {
        RunCommand = new AsyncCommand(RunAsync);
        ExportCommand = new AsyncCommand(ExportAsync, () => HasResults);
        CancelCommand = new RelayCommand(() => _cts?.Cancel());
        OpenToolCommand = new RelayCommand(o =>
        {
            if (o is ToolItem t && !WindowsTools.Open(t.Tool)) Dialogs.Error(Loc.T("tool_failed"));
        });
        Status = Loc.T("diag_ready");
    }

    private async Task RunAsync()
    {
        IsBusy = true; _cts = new CancellationTokenSource();
        try
        {
            _sections = await Hub.Diagnostics.RunAsync(new Progress<string>(s => Status = Loc.F("diag_running", s)), _cts.Token);
            Sections.Clear();
            foreach (var s in _sections) Sections.Add(s);
            Status = Loc.F("diag_done", DateTime.Now.ToString("HH:mm:ss"));
            OnPropertyChanged(nameof(HasResults));
        }
        finally { IsBusy = false; }
    }

    private Task ExportAsync()
    {
        var path = Dialogs.SaveFile("Text (*.txt)|*.txt|JSON (*.json)|*.json", $"surface-studio-diagnostics-{DateTime.Now:yyyyMMdd-HHmm}.txt");
        if (path == null) return Task.CompletedTask;
        DiagnosticsService.Export(_sections, path);
        Hub.Audit.Write("export", "diagnostic report " + path);
        Dialogs.Info(Loc.F("diag_exported", path));
        return Task.CompletedTask;
    }
}
