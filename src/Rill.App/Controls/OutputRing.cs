using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Rill.App.Controls;

/// <summary>
/// The round end of the streams: a ring that fills with the level of the
/// mix. Whatever is put inside sits in its middle.
/// </summary>
public sealed class OutputRing : Decorator
{
    private const double Thickness = 10;
    private const double StartAngle = 225;
    private const double Sweep = 270;

    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<OutputRing, double>(nameof(Value));
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<OutputRing, IBrush?>(nameof(Track));
    public static readonly StyledProperty<IBrush?> WellProperty = AvaloniaProperty.Register<OutputRing, IBrush?>(nameof(Well));
    public static readonly StyledProperty<Color> FromProperty = AvaloniaProperty.Register<OutputRing, Color>(nameof(From));
    public static readonly StyledProperty<Color> ViaProperty = AvaloniaProperty.Register<OutputRing, Color>(nameof(Via));
    public static readonly StyledProperty<Color> ToProperty = AvaloniaProperty.Register<OutputRing, Color>(nameof(To));

    static OutputRing() =>
        AffectsRender<OutputRing>(ValueProperty, TrackProperty, WellProperty, FromProperty, ViaProperty, ToProperty);

    /// <summary>From 0 to 1.</summary>
    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public IBrush? Track
    {
        get => GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    /// <summary>The fill of the middle.</summary>
    public IBrush? Well
    {
        get => GetValue(WellProperty);
        set => SetValue(WellProperty, value);
    }

    public Color From
    {
        get => GetValue(FromProperty);
        set => SetValue(FromProperty, value);
    }

    public Color Via
    {
        get => GetValue(ViaProperty);
        set => SetValue(ViaProperty, value);
    }

    public Color To
    {
        get => GetValue(ToProperty);
        set => SetValue(ToProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        double size = Math.Min(Bounds.Width, Bounds.Height);
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        double radius = (size - Thickness) / 2;
        if (radius <= 0) return;

        context.DrawEllipse(Well, null, center, radius, radius);
        context.DrawGeometry(null, new Pen(Track, Thickness, lineCap: PenLineCap.Round), Arc(center, radius, Sweep));

        double value = Math.Clamp(Value, 0, 1);
        if (value <= 0.005) return;
        var colors = new ConicGradientBrush
        {
            Center = new RelativePoint(center, RelativeUnit.Absolute),
            Angle = StartAngle,
            GradientStops =
            {
                new GradientStop(From, 0),
                new GradientStop(Via, Sweep / 360 * 0.6),
                new GradientStop(To, Sweep / 360),
                new GradientStop(From, 1),
            },
        };
        context.DrawGeometry(null, new Pen(colors, Thickness, lineCap: PenLineCap.Round), Arc(center, radius, Sweep * value));
    }

    private static StreamGeometry Arc(Point center, double radius, double sweep)
    {
        var arc = new StreamGeometry();
        using StreamGeometryContext geometry = arc.Open();
        geometry.BeginFigure(On(center, radius, StartAngle), isFilled: false);
        geometry.ArcTo(On(center, radius, StartAngle + sweep), new Size(radius, radius), 0, sweep > 180, SweepDirection.Clockwise);
        geometry.EndFigure(isClosed: false);
        return arc;
    }

    /// <summary>A point on the circle; the angle runs clockwise from the top.</summary>
    private static Point On(Point center, double radius, double degrees)
    {
        double angle = degrees * Math.PI / 180;
        return new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
    }
}
