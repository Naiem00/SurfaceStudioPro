using System.Windows.Data;
using System.Windows.Markup;
using SurfaceStudioPro.Core.Localization;

namespace SurfaceStudioPro.App.Markup;

/// <summary>XAML localisation: Text="{m:T nav_dashboard}" binds to Loc.Instance["nav_dashboard"] and updates live.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension : MarkupExtension
{
    public string Key { get; set; } = "";
    public TExtension() { }
    public TExtension(string key) { Key = key; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new Binding($"[{Key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay };
        return binding.ProvideValue(serviceProvider);
    }
}
