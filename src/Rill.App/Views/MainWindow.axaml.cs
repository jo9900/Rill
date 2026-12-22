using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Rill.App.Localization;
using Rill.App.ViewModels;

namespace Rill.App.Views;

public sealed partial class MainWindow : Window
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33);
    private static readonly TimeSpan CopiedTime = TimeSpan.FromSeconds(1.5);

    private readonly DispatcherTimer _frames;

    public MainWindow()
    {
        InitializeComponent();
        Streams.Cards = Cards;
        Streams.Mouth = Mouth;
        _frames = new DispatcherTimer(FrameTime, DispatcherPriority.Render, (_, _) => ShowFrame());
        _frames.Stop();
        Opened += (_, _) => _frames.Start();
        Closed += (_, _) => _frames.Stop();
    }

    /// <summary>Moves meters and streams once. Does nothing the user could see while minimized.</summary>
    internal void ShowFrame()
    {
        if (WindowState == WindowState.Minimized) return;
        (DataContext as MainViewModel)?.UpdateLevels();
        Streams.InvalidateVisual();
    }

    private async void OnPickerOpened(object? sender, EventArgs e)
    {
        SearchBox.Focus();
        if (DataContext is MainViewModel model) await model.Picker.RefreshAsync();
    }

    private async void OnCopyName(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel model || Clipboard is null) return;
        await Clipboard.SetTextAsync(model.MicrophoneName);
        ToolTip.SetTip(CopyButton, Text.Get("Copied"));
        ToolTip.SetIsOpen(CopyButton, true);
        await Task.Delay(CopiedTime);
        ToolTip.SetIsOpen(CopyButton, false);
        ToolTip.SetTip(CopyButton, Text.Get("Copy"));
    }
}
