using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Rill.App.Controls;

/// <summary>A thin level meter.</summary>
public sealed class LevelBar : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<LevelBar, double>(nameof(Value));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<LevelBar, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<LevelBar, IBrush?>(nameof(Track));

    static LevelBar() => AffectsRender<LevelBar>(ValueProperty, FillProperty, TrackProperty);

    /// <summary>From 0 to 1.</summary>
    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public IBrush? Track
    {
        get => GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        double radius = Bounds.Height / 2;
        context.DrawRectangle(Track, null, new Rect(Bounds.Size), radius, radius);
        double width = Bounds.Width * Math.Clamp(Value, 0, 1);
        if (width >= Bounds.Height)
        {
            context.DrawRectangle(Fill, null, new Rect(0, 0, width, Bounds.Height), radius, radius);
        }
    }
}
