using System.Windows;
using System.Windows.Media;

namespace SurfaceStudioPro.App.Controls;

/// <summary>Very light live chart: one polyline + translucent area, drawn in a single OnRender pass (no dependencies).</summary>
public sealed class Sparkline : FrameworkElement
{
    private static FrameworkPropertyMetadata Render(object? def = null)
        => new(def, FrameworkPropertyMetadataOptions.AffectsRender);

    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(nameof(Values), typeof(IReadOnlyList<double>), typeof(Sparkline), Render());
    public static readonly DependencyProperty CapacityProperty = DependencyProperty.Register(nameof(Capacity), typeof(int), typeof(Sparkline), Render(60));
    public static readonly DependencyProperty MaxValueProperty = DependencyProperty.Register(nameof(MaxValue), typeof(double), typeof(Sparkline), Render(100.0));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(Sparkline), Render());
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(Sparkline), Render());

    public IReadOnlyList<double>? Values { get => (IReadOnlyList<double>?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public int Capacity { get => (int)GetValue(CapacityProperty); set => SetValue(CapacityProperty, value); }
    /// <summary>Upper bound of the Y axis. Use 0 for auto-scale.</summary>
    public double MaxValue { get => (double)GetValue(MaxValueProperty); set => SetValue(MaxValueProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var vals = Values;
        double w = ActualWidth, h = ActualHeight;
        if (vals == null || vals.Count < 2 || w < 4 || h < 4) return;

        double max = MaxValue > 0 ? MaxValue : Math.Max(1e-9, vals.Max() * 1.1);
        int cap = Math.Max(2, Capacity);
        double step = w / (cap - 1);
        int n = vals.Count;
        const double pad = 2;

        Point P(int i) => new(w - (n - 1 - i) * step, pad + (h - 2 * pad) * (1 - Math.Clamp(vals[i] / max, 0, 1)));

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(P(0), false, false);
            for (int i = 1; i < n; i++) ctx.LineTo(P(i), true, true);
        }
        geo.Freeze();

        if (Fill != null)
        {
            var area = new StreamGeometry();
            using (var ctx = area.Open())
            {
                ctx.BeginFigure(new Point(P(0).X, h), true, true);
                for (int i = 0; i < n; i++) ctx.LineTo(P(i), false, false);
                ctx.LineTo(new Point(w, h), false, false);
            }
            area.Freeze();
            dc.DrawGeometry(Fill, null, area);
        }
        if (Stroke != null)
        {
            var pen = new Pen(Stroke, 1.8) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawGeometry(null, pen, geo);
        }
    }
}
