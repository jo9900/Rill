using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Rill.App.ViewModels;

namespace Rill.App.Controls;

/// <summary>
/// Draws one stream from every source to the ring of the virtual microphone.
/// A stream swells with its source's level and is dashed while nothing flows.
/// </summary>
public sealed class StreamView : Control
{
    private const double Spacing = 9;

    private static readonly DashStyle Dry = new([2, 4], 0);

    /// <summary>The list whose cards the streams start from.</summary>
    public ItemsControl? Cards { get; set; }

    /// <summary>What the streams flow into.</summary>
    public Control? Mouth { get; set; }

    public static readonly StyledProperty<Color> AccentProperty = AvaloniaProperty.Register<StreamView, Color>(nameof(Accent));
    public static readonly StyledProperty<Color> PinkProperty = AvaloniaProperty.Register<StreamView, Color>(nameof(Pink));

    static StreamView() => AffectsRender<StreamView>(AccentProperty, PinkProperty);

    /// <summary>The colors that the streams turn into on their way; they take turns.</summary>
    public Color Accent
    {
        get => GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    public Color Pink
    {
        get => GetValue(PinkProperty);
        set => SetValue(PinkProperty, value);
    }

    private int _drawn;

    /// <summary>Draws again only when a stream would look different, so a quiet window costs nothing.</summary>
    public void Refresh()
    {
        int look = Look();
        if (look == _drawn) return;
        _drawn = look;
        InvalidateVisual();
    }

    private int Look()
    {
        var look = new HashCode();
        if (Cards is null || Mouth is null) return 0;
        look.Add(Mouth.TranslatePoint(default, this));
        look.Add(Mouth.Bounds.Size);
        look.Add(Bounds.Size);
        for (int i = 0; i < Cards.ItemCount; i++)
        {
            if (Cards.ContainerFromIndex(i) is not { DataContext: SourceViewModel source } card) continue;
            look.Add(card.TranslatePoint(default, this));
            look.Add(card.Bounds.Size);
            look.Add(source.IsLive);
            look.Add(source.IsMuted);
            look.Add(source.Level);
        }
        return look.ToHashCode();
    }

    public override void Render(DrawingContext context)
    {
        if (Cards is null || Mouth is null) return;
        if (Mouth.TranslatePoint(new Point(Mouth.Bounds.Width / 2, Mouth.Bounds.Height / 2), this) is not { } mouth) return;

        using DrawingContext.PushedState clip = context.PushClip(new Rect(Bounds.Size));
        double radius = Math.Min(Mouth.Bounds.Width, Mouth.Bounds.Height) / 2 - 5;
        int count = Cards.ItemCount;
        for (int i = 0; i < count; i++)
        {
            if (Cards.ContainerFromIndex(i) is not { DataContext: SourceViewModel source } card) continue;
            if (card.TranslatePoint(new Point(card.Bounds.Width, card.Bounds.Height / 2), this) is not { } start) continue;

            // The streams meet the ring side by side, each on the circle itself.
            double spread = Math.Min(Spacing, radius / Math.Max(1, count));
            double offset = (i - (count - 1) / 2.0) * spread;
            var end = new Point(mouth.X - Math.Sqrt(radius * radius - offset * offset), mouth.Y + offset);
            Draw(context, source, new Point(Math.Max(0, start.X), start.Y), end, i % 2 == 0 ? Accent : Pink);
        }
    }

    private static void Draw(DrawingContext context, SourceViewModel source, Point start, Point end, Color target)
    {
        var path = new StreamGeometry();
        using (StreamGeometryContext geometry = path.Open())
        {
            double middle = (start.X + end.X) / 2;
            geometry.BeginFigure(start, isFilled: false);
            geometry.CubicBezierTo(new Point(middle, start.Y), new Point(middle, end.Y), end);
            geometry.EndFigure(isClosed: false);
        }

        bool flows = source.IsLive && !source.IsMuted;
        if (!flows)
        {
            context.DrawGeometry(null, new Pen(WithOpacity(source.Color, 0.45), 1.5, Dry), path);
        }
        else
        {
            context.DrawGeometry(null, Stroke(Blend(source.Color, target, start, end, 0.16), 6 + source.Level * 10), path);
            context.DrawGeometry(null, Stroke(Blend(source.Color, target, start, end, 1), 2 + source.Level * 2), path);
        }
        // The port the stream leaves from.
        context.DrawEllipse(flows ? source.Brush : WithOpacity(source.Color, 0.45), null, start, 4.5, 4.5);
    }

    private static LinearGradientBrush Blend(Color from, Color to, Point start, Point end, double opacity) => new()
    {
        StartPoint = new RelativePoint(start, RelativeUnit.Absolute),
        EndPoint = new RelativePoint(end, RelativeUnit.Absolute),
        Opacity = opacity,
        GradientStops = { new GradientStop(from, 0), new GradientStop(to, 1) },
    };

    private static Pen Stroke(IBrush brush, double width) => new(brush, width, lineCap: PenLineCap.Round);

    private static SolidColorBrush WithOpacity(Color color, double opacity) => new(color, opacity);
}
