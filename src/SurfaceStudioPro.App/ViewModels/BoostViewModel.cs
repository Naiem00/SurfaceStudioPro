using System.Collections.ObjectModel;
using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Boost;
using SurfaceStudioPro.Core.Entertainment;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;
using SurfaceStudioPro.Core.Monitoring;

namespace SurfaceStudioPro.App.ViewModels;

public sealed class ChangeItemVm : ObservableObject
{
    private bool _selected;
    public ProposedChange Change { get; }
    public string Title => Change.Title;
    public string What => Change.What;
    public string Benefit => Change.Benefit;
    public string SideEffects => Change.SideEffects;
    public bool RequiresAdmin => Change.RequiresAdmin;
    public bool Irreversible => !Change.Reversible;
    public bool IsSelected { get => _selected; set => SetProperty(ref _selected, value); }
    public ChangeItemVm(ProposedChange c) { Change = c; _selected = c.SelectedByDefault; }
}

public sealed class FindingVm
{
    public Finding Finding { get; }
    public string Title => Finding.Title;
    public string Detail => Finding.Detail;
    public string Severity => Finding.Severity;
    public bool CanClose => Finding.ProcessName != null && !ProcessAnalyzer.IsProtected(Finding.ProcessName);
    public RelayCommand CloseCommand { get; }
    public RelayCommand ForceCommand { get; }

    public FindingVm(Finding f, ServiceHub hub)
    {
        Finding = f;
        CloseCommand = new RelayCommand(() =>
        {
            var name = f.ProcessName!;
            if (!Dialogs.Confirm(Loc.F("boost_close_confirm", name))) return;
            var n = ProcessAnalyzer.CloseGracefully(name);
            hub.Audit.Write("process", $"close requested: {name} ({n} processes signalled)");
            Dialogs.Info(Loc.F("boost_close_done", n, name));
        }, () => CanClose);
        ForceCommand = new RelayCommand(() =>
        {
            var name = f.ProcessName!;
            if (!Dialogs.Confirm(Loc.F("boost_force_confirm", name))) return;
            var n = ProcessAnalyzer.ForceClose(name);
            hub.Audit.Write("process", $"force closed: {name} ({n})");
            Dialogs.Info(Loc.F("boost_close_done", n, name));
        }, () => CanClose);
    }
}

public sealed class BoostViewModel : PageViewModel
{
    private bool _busy, _analyzed;
    private string _status = "";
    private string _undoInfo = "";
    public override string Id => "boost";
    protected override string TitleKey => "nav_boost";
    public override string Glyph => "";

    public ObservableCollection<ChangeItemVm> Changes { get; } = new();
    public ObservableCollection<FindingVm> Findings { get; } = new();
    public IReadOnlyList<ToolItem> SettingsLinks { get; } = WindowsTools.Settings.Select(t => new ToolItem(t)).ToList();
    public AsyncCommand AnalyzeCommand { get; }
    public AsyncCommand ApplyCommand { get; }
    public AsyncCommand UndoCommand { get; }
    public RelayCommand RestartAdminCommand { get; }
    public RelayCommand OpenToolCommand { get; }

    public bool IsBusy { get => _busy; private set => SetProperty(ref _busy, value); }
    public bool Analyzed { get => _analyzed; private set => SetProperty(ref _analyzed, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string UndoInfo { get => _undoInfo; private set { SetProperty(ref _undoInfo, value); OnPropertyChanged(nameof(CanUndo)); } }
    public bool CanUndo => Hub.Boost.ActiveSessions("boost").Count > 0;
    public bool IsElevated => Elevation.IsElevated();
    public bool NeedsAdmin => !IsElevated && Changes.Any(c => c.IsSelected && c.RequiresAdmin);
    public bool NothingToDo => Analyzed && Changes.Count == 0;

    public BoostViewModel(ServiceHub hub) : base(hub)
    {
        AnalyzeCommand = new AsyncCommand(AnalyzeAsync);
        ApplyCommand = new AsyncCommand(ApplyAsync, () => Changes.Any(c => c.IsSelected));
        UndoCommand = new AsyncCommand(UndoAsync, () => CanUndo);
        RestartAdminCommand = new RelayCommand(() =>
        {
            if (!Dialogs.Confirm(Loc.T("admin_restart_confirm"))) return;
            if (Elevation.RelaunchElevated()) System.Windows.Application.Current.Shutdown();
        });
        OpenToolCommand = new RelayCommand(o => { if (o is ToolItem t) WindowsTools.Open(t.Tool); });
        RefreshUndo();
        Status = Loc.T("boost_ready");
    }

    protected override void OnLanguageChanged() { base.OnLanguageChanged(); if (!Analyzed) Status = Loc.T("boost_ready"); RefreshUndo(); }

    private void RefreshUndo()
    {
        var s = Hub.Boost.ActiveSessions("boost");
        UndoInfo = s.Count == 0 ? Loc.T("boost_no_undo")
            : Loc.F("boost_undo_info", s.Sum(x => x.Changes.Count), s.Last().CreatedAt.ToString("yyyy-MM-dd HH:mm"));
    }

    private async Task AnalyzeAsync()
    {
        IsBusy = true; Status = Loc.T("boost_analyzing");
        try
        {
            var plan = await Hub.Boost.AnalyzeAsync();
            foreach (var c in Changes) c.PropertyChanged -= OnItemChanged;
            Changes.Clear(); Findings.Clear();
            foreach (var c in plan.Changes) { var vm = new ChangeItemVm(c); vm.PropertyChanged += OnItemChanged; Changes.Add(vm); }
            foreach (var f in plan.Findings) Findings.Add(new FindingVm(f, Hub));
            Analyzed = true;
            Status = Loc.F("boost_found", Changes.Count, Findings.Count);
            OnPropertyChanged(nameof(NeedsAdmin)); OnPropertyChanged(nameof(NothingToDo));
        }
        finally { IsBusy = false; }
    }

    private void OnItemChanged(object? s, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChangeItemVm.IsSelected)) OnPropertyChanged(nameof(NeedsAdmin));
    }

    private async Task ApplyAsync()
    {
        var chosen = Changes.Where(c => c.IsSelected).ToList();
        if (chosen.Count == 0) return;
        var summary = string.Join("\n", chosen.Select(c => "• " + c.Title + (c.Irreversible ? " (" + Loc.T("boost_irreversible") + ")" : "")));
        if (!Dialogs.Confirm(Loc.F("boost_confirm", chosen.Count, summary))) return;

        IsBusy = true; Status = Loc.T("boost_applying");
        try
        {
            var r = await Hub.Boost.ApplyAsync(chosen.Select(c => c.Change).ToList());
            Status = Loc.F("boost_done", r.Applied.Count, r.Failed.Count);
            if (r.Failed.Count > 0) Dialogs.Error(Loc.T("boost_failed_hdr") + "\n" + string.Join("\n", r.Failed));
            RefreshUndo();
            await AnalyzeAsync();
        }
        finally { IsBusy = false; }
    }

    private async Task UndoAsync()
    {
        if (!Dialogs.Confirm(Loc.T("boost_undo_confirm"))) return;
        IsBusy = true;
        try
        {
            var (n, errors) = await Hub.Boost.UndoAsync("boost");
            Status = Loc.F("boost_undone", n);
            if (errors.Count > 0) Dialogs.Error(string.Join("\n", errors));
            RefreshUndo();
            await AnalyzeAsync();
        }
        finally { IsBusy = false; }
    }
}
