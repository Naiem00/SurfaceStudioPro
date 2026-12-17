using SurfaceStudioPro.Core;
using SurfaceStudioPro.Core.Infrastructure;
using SurfaceStudioPro.Core.Localization;

namespace SurfaceStudioPro.App.ViewModels;

public abstract class PageViewModel : ObservableObject
{
    protected readonly ServiceHub Hub;
    public abstract string Id { get; }
    protected abstract string TitleKey { get; }
    public abstract string Glyph { get; }
    public string Title => Loc.T(TitleKey);

    protected PageViewModel(ServiceHub hub)
    {
        Hub = hub;
        Loc.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Loc.Language)) OnLanguageChanged();
        };
    }

    /// <summary>Refreshes every binding so computed (localised) text is re-evaluated.</summary>
    protected virtual void OnLanguageChanged() => OnPropertyChanged(string.Empty);

    /// <summary>Called when the page becomes visible.</summary>
    public virtual void OnActivated() { }
}

public sealed class ChoiceItem : ObservableObject
{
    private bool _selected;
    private readonly Func<string> _label;
    public string Id { get; }
    public string Label => _label();
    public bool IsSelected { get => _selected; set => SetProperty(ref _selected, value); }
    public ChoiceItem(string id, Func<string> label, bool selected = false) { Id = id; _label = label; _selected = selected; }
    public void Refresh() => OnPropertyChanged(nameof(Label));
}
