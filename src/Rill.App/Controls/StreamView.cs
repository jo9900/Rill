using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Rill.App.ViewModels;

namespace Rill.App.Controls;

/// <summary>
/// Draws one stream from every source card to the virtual microphone. A
/// stream swells with its source's level and is dashed while nothing flows.
/// </summary>
public sealed class StreamView : Control
{
    private const double Spacing = 9;

    private static readonly DashStyle Dry = new([2, 4], 0);

    /// <summary>The list whose cards the streams start from.</summary>
    public ItemsControl? Cards { get; set; }

    /// <summary>What the streams flow into.</summary>
    public Control? Mouth { get; set; }

    public override void Render(DrawingContext context)
    {
        if (Cards is null || Mouth is null || Mouth.TranslatePoint(new Point(0, Mouth.Bounds.Height / 2), this) is not { } mouth) return;

        using DrawingContext.PushedState clip = context.PushClip(new Rect(Bounds.Size));
        int count = Cards.ItemCount;
        for (int i = 0; i < count; i++)
        {
            if (Cards.ContainerFromIndex(i) is not { DataContext: SourceViewModel source } card) continue;
            if (card.TranslatePoint(new Point(card.Bounds.Width, card.Bounds.Height / 2), this) is not { } start) continue;

            double spread = Math.Min(Spacing, (Mouth.Bounds.Height - 16) / Math.Max(1, count));
            var end = new Point(Bounds.Width, mouth.Y + (i - (count - 1) / 2.0) * spread);
            Draw(context, source, new Point(0, start.Y), end);
        }
    }

    private static void Draw(DrawingContext context, SourceViewModel source, Point start, Point end)
    {
        var path = new StreamGeometry();
        using (StreamGeometryContext geometry = path.Open())
        {
            double middle = (start.X + end.X) / 2;
            geometry.BeginFigure(start, isFilled: false);
            geometry.CubicBezierTo(new Point(middle, start.Y), new Point(middle, end.Y), end);
            geometry.EndFigure(isClosed: false);
        }

        if (!source.IsLive || source.IsMuted)
        {
            context.DrawGeometry(null, new Pen(WithOpacity(source.Color, 0.45), 1.5, Dry), path);
            return;
        }
        context.DrawGeometry(null, Stroke(WithOpacity(source.Color, 0.22), 3 + source.Level * 11), path);
        context.DrawGeometry(null, Stroke(source.Brush, 2 + source.Level * 2.5), path);
    }

    private static Pen Stroke(IBrush brush, double width) => new(brush, width, lineCap: PenLineCap.Round);

    private static SolidColorBrush WithOpacity(Color color, double opacity) => new(color, opacity);
}
