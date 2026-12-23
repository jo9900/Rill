using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;

namespace Rill.App.Controls;

/// <summary>
/// A volume slider drawn by hand, so that its thumb sits exactly on its
/// track at every size and scale. A notch marks 100 when the range goes
/// beyond it.
/// </summary>
public sealed class VolumeSlider : RangeBase
{
    private const double TrackHeight = 4;
    private const double ThumbRadius = 7;
    private const double Unity = 100;

    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<VolumeSlider, IBrush?>(nameof(Track));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<VolumeSlider, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<IBrush?> ThumbProperty = AvaloniaProperty.Register<VolumeSlider, IBrush?>(nameof(Thumb));
    public static readonly StyledProperty<IBrush?> RimProperty = AvaloniaProperty.Register<VolumeSlider, IBrush?>(nameof(Rim));

    static VolumeSlider()
    {
        AffectsRender<VolumeSlider>(
            ValueProperty, MinimumProperty, MaximumProperty, TrackProperty, FillProperty, ThumbProperty, RimProperty,
            IsFocusedProperty, IsPointerOverProperty);
        FocusableProperty.OverrideDefaultValue<VolumeSlider>(true);
        MinHeightProperty.OverrideDefaultValue<VolumeSlider>(ThumbRadius * 2 + 4);
        CursorProperty.OverrideDefaultValue<VolumeSlider>(new Cursor(StandardCursorType.Hand));
    }

    public IBrush? Track
    {
        get => GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    /// <summary>The part of the track up to the thumb.</summary>
    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public IBrush? Thumb
    {
        get => GetValue(ThumbProperty);
        set => SetValue(ThumbProperty, value);
    }

    /// <summary>The outline of the thumb, which keeps it visible on a track of its own color.</summary>
    public IBrush? Rim
    {
        get => GetValue(RimProperty);
        set => SetValue(RimProperty, value);
    }

    private double Span => Math.Max(1, Bounds.Width - ThumbRadius * 2);

    private double XOf(double value) =>
        ThumbRadius + Span * (Maximum > Minimum ? (Math.Clamp(value, Minimum, Maximum) - Minimum) / (Maximum - Minimum) : 0);

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 120 : availableSize.Width, MinHeight);

    public override void Render(DrawingContext context)
    {
        double middle = Bounds.Height / 2;
        double thumb = XOf(Value);
        // Without a fill behind it the control would only take clicks on what it draws.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        var track = new Rect(ThumbRadius, middle - TrackHeight / 2, Span, TrackHeight);
        context.DrawRectangle(Track, null, track, TrackHeight / 2, TrackHeight / 2);
        context.DrawRectangle(Fill, null, track.WithWidth(thumb - ThumbRadius), TrackHeight / 2, TrackHeight / 2);
        if (Maximum > Unity && Minimum < Unity)
        {
            double notch = XOf(Unity);
            context.DrawRectangle(Rim, null, new Rect(notch - 0.75, middle - 5, 1.5, 10));
        }

        double radius = IsPointerOver || IsFocused ? ThumbRadius : ThumbRadius - 1;
        context.DrawEllipse(Thumb, new Pen(Rim, 1), new Point(thumb, middle), radius, radius);
        if (IsFocused && IsKeyboardFocusWithin)
        {
            context.DrawEllipse(null, new Pen(Fill, 1.5), new Point(thumb, middle), ThumbRadius + 2.5, ThumbRadius + 2.5);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Pointer.Capture(this);
        Focus(NavigationMethod.Pointer);
        MoveTo(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (ReferenceEquals(e.Pointer.Captured, this)) MoveTo(e.GetPosition(this).X);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (ReferenceEquals(e.Pointer.Captured, this)) e.Pointer.Capture(null);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        // Only a slider the user has picked may eat the wheel; the list around it scrolls otherwise.
        if (!IsFocused) return;
        Step(Math.Sign(e.Delta.Y) * SmallChange * 5);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        double? change = e.Key switch
        {
            Key.Left or Key.Down => -SmallChange,
            Key.Right or Key.Up => SmallChange,
            Key.PageDown => -LargeChange,
            Key.PageUp => LargeChange,
            Key.Home => Minimum - Value,
            Key.End => Maximum - Value,
            _ => null,
        };
        if (change is null) return;
        Step(change.Value);
        e.Handled = true;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private void Step(double change) => SetCurrentValue(ValueProperty, Math.Clamp(Value + change, Minimum, Maximum));

    private void MoveTo(double x)
    {
        double value = Minimum + (Maximum - Minimum) * Math.Clamp((x - ThumbRadius) / Span, 0, 1);
        // A thumb near the notch snaps to it, since 100 is where most people want to be.
        if (Maximum > Unity && Math.Abs(XOf(value) - XOf(Unity)) < 4) value = Unity;
        SetCurrentValue(ValueProperty, Math.Round(value));
    }

    private sealed class Peer(VolumeSlider owner) : RangeBaseAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
    }
}
