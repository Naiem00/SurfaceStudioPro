using System.Collections.ObjectModel;
using SurfaceStudioPro.App.Services;
using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Advisor;
using SurfaceStudioPro.Core.Localization;
using SurfaceStudioPro.Core.Monitoring;

namespace SurfaceStudioPro.App.ViewModels;

public sealed class AdviceItemVm
{
    public Recommendation Rec { get; }
    public string Title => Rec.Title;
    public string Detail => Rec.Detail;
    public string Severity => Rec.Severity.ToString().ToLowerInvariant();
    public string? ActionLabel => Rec.ActionLabel;
    public bool HasAction => Rec.ActionId != null;
    public RelayCommand ActionCommand { get; }
    public AdviceItemVm(Recommendation r, Action<string> act)
    {
        Rec = r;
        ActionCommand = new RelayCommand(() => { if (r.ActionId != null) act(r.ActionId); });
    }
}

public sealed class AdvisorViewModel : PageViewModel
{
    private readonly LiveData _live;
    private readonly Action<string> _handle;
    public override string Id => "advisor";
    protected override string TitleKey => "nav_advisor";
    public override string Glyph => "";
    public ObservableCollection<AdviceItemVm> Items { get; } = new();
    public AsyncCommand RefreshCommand { get; }

    public AdvisorViewModel(ServiceHub hub, LiveData live, Action<string> handle) : base(hub)
    {
        _live = live; _handle = handle;
        RefreshCommand = new AsyncCommand(RefreshAsync);
    }

    public override void OnActivated() => _ = RefreshAsync();
    protected override void OnLanguageChanged() { base.OnLanguageChanged(); _ = RefreshAsync(); }

    private async Task RefreshAsync()
    {
        await _live.TickAsync(true);
        var s = _live.Last;
        if (s == null) return;
        var (heavy, browser, tempBytes, startupCount) = await Task.Run(async () =>
        {
            var top = ProcessAnalyzer.Aggregated(6).Where(p => !p.IsProtected).Select(p => (p.Name, p.WorkingSetBytes)).ToList();
            var br = ProcessAnalyzer.BrowserMemory().Sum(b => b.Bytes);
            var cats = await Hub.Storage.ScanAsync(false, null, CancellationToken.None);
            var temp = cats.Where(c => !c.IsRecycleBin).Sum(c => c.Bytes);
            var su = Hub.Startup.GetEntries().Count(e => e.Enabled && !e.IsProtected);
            return (top, br, temp, su);
        });
        var b = _live.Battery;
        var input = new AdvisorInput(
            _live.CpuAverage(), s.RamPercent, s.RamTotal,
            s.DiskTotal > 0 ? s.DiskFree * 100.0 / s.DiskTotal : 100, s.DiskFree,
            b?.Present == true, b?.HealthPercent, b?.ChargePercent, b?.OnAc ?? true,
            heavy, browser, startupCount, tempBytes, Hub.Profiles.ActiveProfileId());
        Items.Clear();
        foreach (var r in AdvisorEngine.Evaluate(input)) Items.Add(new AdviceItemVm(r, _handle));
    }
}
