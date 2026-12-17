using System.Collections.ObjectModel;
using System.Diagnostics;
using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Entertainment;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;
using SurfaceStudioPro.Core.Storage;

namespace SurfaceStudioPro.App.ViewModels;

public sealed class CategoryVm : ObservableObject
{
    public CleanupCategory Category { get; }
    public string Title => Loc.T(Category.TitleKey);
    public string Description => Loc.T(Category.DescKey);
    public string SizeText => Fmt.Bytes(Category.Bytes);
    public string CountText => Category.IsRecycleBin ? Loc.F("clean_items", Category.ItemCount) : Loc.F("clean_files", Category.Files.Count);
    public bool AdminNote => Category.RequiresAdmin && !Elevation.IsElevated();
    public bool IsSelected { get => Category.Selected; set { Category.Selected = value; OnPropertyChanged(); } }
    public CategoryVm(CleanupCategory c) { Category = c; }
    public void OnLanguage() => OnPropertyChanged(string.Empty);
}

public sealed record LargeFileVm(string Path, string Name, string Folder, string SizeText, string DateText, RelayCommand Reveal);
public sealed record UsageVm(string Name, string SizeText, double Fraction);
public sealed record PreviewVm(string Path, string SizeText);

public sealed class StorageViewModel : PageViewModel
{
    private CancellationTokenSource? _cts;
    private bool _busy;
    private string _status = "", _resultText = "", _progress = "";
    private bool _scanned;
    public override string Id => "storage";
    protected override string TitleKey => "nav_storage";
    public override string Glyph => "";

    public ObservableCollection<CategoryVm> Categories { get; } = new();
    public ObservableCollection<PreviewVm> Preview { get; } = new();
    public ObservableCollection<LargeFileVm> LargeFiles { get; } = new();
    public ObservableCollection<UsageVm> Usage { get; } = new();
    public ObservableCollection<ChoiceItem> SizeChoices { get; } = new();

    public AsyncCommand ScanCommand { get; }
    public AsyncCommand CleanCommand { get; }
    public AsyncCommand LargeFilesCommand { get; }
    public AsyncCommand BreakdownCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand ChooseSizeCommand { get; }
    public RelayCommand OpenToolCommand { get; }

    public bool IsBusy { get => _busy; private set => SetProperty(ref _busy, value); }
    public bool Scanned { get => _scanned; private set => SetProperty(ref _scanned, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string Progress { get => _progress; private set => SetProperty(ref _progress, value); }
    public string ResultText { get => _resultText; private set => SetProperty(ref _resultText, value); }
    public bool IncludeBrowserCache
    {
        get => Hub.Settings.Current.IncludeBrowserCache;
        set { Hub.Settings.Current.IncludeBrowserCache = value; Hub.Settings.Save(); OnPropertyChanged(); }
    }

    public long SelectedBytes => Categories.Where(c => c.IsSelected).Sum(c => c.Category.Bytes);
    public string EstimateText => Loc.F("clean_estimate", Fmt.Bytes(SelectedBytes));
    public bool HasSelection => Categories.Any(c => c.IsSelected && c.Category.Bytes > 0);

    private long _minLarge = 200L << 20;

    public StorageViewModel(ServiceHub hub) : base(hub)
    {
        ScanCommand = new AsyncCommand(ScanAsync);
        CleanCommand = new AsyncCommand(CleanAsync, () => HasSelection);
        LargeFilesCommand = new AsyncCommand(LargeAsync);
        BreakdownCommand = new AsyncCommand(BreakdownAsync);
        CancelCommand = new RelayCommand(() => _cts?.Cancel());
        OpenToolCommand = new RelayCommand(o => { if (o is string u) WindowsTools.Open(new WindowsTools.Tool("", u)); });
        foreach (var (id, mb) in new[] { ("100", 100), ("200", 200), ("500", 500), ("1024", 1024) })
            SizeChoices.Add(new ChoiceItem(id, () => mb >= 1024 ? "1 GB+" : $"{mb} MB+", mb == 200));
        ChooseSizeCommand = new RelayCommand(o =>
        {
            if (o is not ChoiceItem c) return;
            foreach (var s in SizeChoices) s.IsSelected = s == c;
            _minLarge = long.Parse(c.Id) << 20;
        });
        Status = Loc.T("clean_ready");
    }

    protected override void OnLanguageChanged() { base.OnLanguageChanged(); foreach (var c in Categories) c.OnLanguage(); }

    private async Task ScanAsync()
    {
        IsBusy = true; ResultText = ""; Status = Loc.T("clean_scanning");
        _cts = new CancellationTokenSource();
        try
        {
            var cats = await Hub.Storage.ScanAsync(IncludeBrowserCache, new Progress<string>(s => Progress = s), _cts.Token);
            foreach (var c in Categories) c.PropertyChanged -= OnCatChanged;
            Categories.Clear();
            foreach (var c in cats)
            {
                var vm = new CategoryVm(c);
                // Recycle bin and browser cache are opt-in; temp locations default to selected.
                c.Selected = !c.IsRecycleBin && !c.IsBrowserCache && !c.RequiresAdmin && c.Bytes > 0;
                vm.PropertyChanged += OnCatChanged;
                Categories.Add(vm);
            }
            Scanned = true;
            UpdatePreview();
            Status = Loc.F("clean_scan_done", Fmt.Bytes(cats.Sum(c => c.Bytes)));
        }
        finally { IsBusy = false; Progress = ""; }
    }

    private void OnCatChanged(object? s, System.ComponentModel.PropertyChangedEventArgs e)
    {
        UpdatePreview();
        OnPropertyChanged(nameof(EstimateText)); OnPropertyChanged(nameof(HasSelection));
    }

    private void UpdatePreview()
    {
        Preview.Clear();
        foreach (var f in Categories.Where(c => c.IsSelected).SelectMany(c => c.Category.Files).OrderByDescending(f => f.Size).Take(25))
            Preview.Add(new PreviewVm(f.Path, Fmt.Bytes(f.Size)));
    }

    private async Task CleanAsync()
    {
        var chosen = Categories.Where(c => c.IsSelected && c.Category.Bytes > 0).Select(c => c.Category).ToList();
        if (chosen.Count == 0) return;
        var lines = string.Join("\n", chosen.Select(c => $"• {Loc.T(c.TitleKey)} — {Fmt.Bytes(c.Bytes)}"));
        if (!Dialogs.Confirm(Loc.F("clean_confirm", Fmt.Bytes(chosen.Sum(c => c.Bytes)), lines))) return;

        IsBusy = true; Status = Loc.T("clean_cleaning");
        _cts = new CancellationTokenSource();
        try
        {
            var r = await Hub.Storage.CleanAsync(chosen, _cts.Token);
            ResultText = Loc.F("clean_result", Fmt.Bytes(r.FreedBytes), r.FilesDeleted, r.FilesSkipped, Fmt.Bytes(r.DriveFreeAfter - r.DriveFreeBefore));
            Status = Loc.T("clean_done");
        }
        finally { IsBusy = false; }
        await ScanAsync();
    }

    private async Task LargeAsync()
    {
        IsBusy = true; Status = Loc.T("clean_large_scanning");
        _cts = new CancellationTokenSource();
        try
        {
            var files = await Hub.Storage.FindLargeFilesAsync(_minLarge, 50, new Progress<string>(s => Progress = s), _cts.Token);
            LargeFiles.Clear();
            foreach (var f in files)
            {
                var path = f.Path;
                LargeFiles.Add(new LargeFileVm(path, System.IO.Path.GetFileName(path), System.IO.Path.GetDirectoryName(path) ?? "",
                    Fmt.Bytes(f.Size), f.Modified.ToString("yyyy-MM-dd"),
                    new RelayCommand(() => Process.Start("explorer.exe", $"/select,\"{path}\""))));
            }
            Status = Loc.F("clean_large_done", files.Count);
        }
        finally { IsBusy = false; Progress = ""; }
    }

    private async Task BreakdownAsync()
    {
        IsBusy = true; Status = Loc.T("clean_breakdown_running");
        _cts = new CancellationTokenSource();
        try
        {
            var items = await Hub.Storage.BreakdownAsync(new Progress<string>(s => Progress = s), _cts.Token);
            Usage.Clear();
            var max = items.Count == 0 ? 1 : Math.Max(1, items.Max(i => i.Bytes));
            foreach (var i in items) Usage.Add(new UsageVm(i.Name, Fmt.Bytes(i.Bytes), (double)i.Bytes / max));
            Status = Loc.T("clean_breakdown_done");
        }
        finally { IsBusy = false; Progress = ""; }
    }
}
